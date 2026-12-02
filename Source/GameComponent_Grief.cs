using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    // 遗言与葬礼：companion/主角死亡时的告别文字与仪式感。
    // 死亡检测用 tick 轮询（记住绑定 pawn 的 Dead 标志，false->true 触发），简单可靠。
    public partial class GameComponent_Companion
    {
        // ---- 持久化字段 ----
        // companion 预存的遗言（好感>=60 平时预生成，对玩家不可见）
        public string lastWords = "";
        // 遗言是否已预生成（避免重复请求模型）
        public bool lastWordsReady;
        // companion 死亡是否已处理
        private bool companionDeathHandled;
        // 线程安全：异步生成的遗言只入队，主线程 Tick 落地
        private readonly object lastWordsLock = new object();
        private bool lastWordsPending = false;
        private string lastWordsPendingText = null;
        // 上一 tick companion / protagonist 的 Dead 标志（用于 false->true 边沿检测）
        private bool companionWasDead;
        private bool protagonistWasDead;
        // 守寡/消沉状态：到这一 tick 前 IsGrieving 为 true，期间心愿/吃醋应暂停
        public int griefUntilTick = -1;
        // 守寡开始的 tick（用于计算“淡忘进度”）
        public int griefStartTick = -1;
        // 守寡默认持续天数
        private const int GriefDays = 8;

        private void ExposeGrief()
        {
            Scribe_Values.Look(ref lastWords, "lastWords", "");
            Scribe_Values.Look(ref lastWordsReady, "lastWordsReady", false);
            Scribe_Values.Look(ref companionDeathHandled, "companionDeathHandled", false);
            Scribe_Values.Look(ref companionWasDead, "companionWasDead", false);
            Scribe_Values.Look(ref protagonistWasDead, "protagonistWasDead", false);
            Scribe_Values.Look(ref griefUntilTick, "griefUntilTick", -1);
            Scribe_Values.Look(ref griefStartTick, "griefStartTick", -1);
            if (lastWords == null) lastWords = "";
        }

        // 供心愿/吃醋等子系统将来读：是否处于守寡/消沉期。
        public bool IsGrieving
        {
            get
            {
                if (griefUntilTick < 0) return false;
                int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
                return tick < griefUntilTick;
            }
        }

        // 每 120 tick 调用：边沿检测两端死亡。
        private void AutoGriefCheck()
        {
            if (Current.Game == null || Find.Maps == null) return;

            // --- companion 端 ---
            Pawn companion = GetCompanion();
            bool compDeadNow = companion == null ? companionWasDead : companion.Dead;
            if (compDeadNow && !companionWasDead && !companionDeathHandled)
            {
                Pawn dc = GetDeadCompanion();
                if (dc != null)
                {
                    OnCompanionDied(dc);
                }
            }
            companionWasDead = compDeadNow;

            // --- 主角端：仍以既有 AutoProtagonistDeathCheck 为主，这里补死亡标志跟踪 + 守寡状态 ---
            Pawn protagonist = GetProtagonist();
            bool protDeadNow = protagonist == null ? protagonistWasDead : protagonist.Dead;
            if (protDeadNow && !protagonistWasDead && !protagonistDeathHandled)
            {
                // AutoProtagonistDeathCheck 会负责主要反应链；这里只在它之前标记守寡，避免顺序问题。
                MarkGrief();
            }
            protagonistWasDead = protDeadNow;
        }

        // 预生成遗言：好感>=60 且未预存时，静默让模型写一句，不展示给玩家。
        private void TryPreGenerateLastWords()
        {
            if (lastWordsReady || !string.IsNullOrEmpty(lastWords)) return;
            Pawn companion = GetCompanion();
            if (companion == null || companion.Dead) return;
            if (GetAffection(companion) < 60f) return;

            lastWordsReady = true; // 先置位，防并发重复请求；失败时回落模板
            string prompt = "假设有一天你不在了（离开这个世界），你想对你最在乎的人说的最后一句话是什么？只写这一句遗言，1-2 句，真挚、具体、符合你的性格；不要提'遗言'这个词，不要列动作，不要解释。只返回 JSON：{\"reply\":\"你的遗言\",\"actions\":[]}。";
            CompanionBrain.AskAsync(prompt, delegate (string content)
            {
                string text = null;
                BrainReply reply = CompanionBrain.ParseReply(content);
                if (reply != null && !string.IsNullOrEmpty(reply.reply)) text = reply.reply;
                else if (!string.IsNullOrEmpty(content)) text = content.Trim();
                // 【线程安全】子线程只入队，主线程落地写 lastWords。
                if (!string.IsNullOrEmpty(text))
                {
                    if (text.Length > 160) text = text.Substring(0, 160);
                    lock (lastWordsLock)
                    {
                        lastWordsPending = true;
                        lastWordsPendingText = text;
                    }
                }
            }, delegate (string error)
            {
                // 失败下次再试：该标志由主线程写回更稳妥，这里只入队一个“清位”标记。
                lock (lastWordsLock)
                {
                    lastWordsPending = true;
                    lastWordsPendingText = null; // null 表示失败，落地时清 ready 标志
                }
            }, false, true, false);
        }

        // 主线程落地异步生成的遗言。由主类 Tick 调用（建议 %3）。
        private void FlushLastWords()
        {
            string text;
            bool has;
            lock (lastWordsLock)
            {
                if (!lastWordsPending) return;
                has = true;
                text = lastWordsPendingText;
                lastWordsPending = false;
                lastWordsPendingText = null;
            }
            if (!has) return;
            if (string.IsNullOrEmpty(text))
            {
                lastWordsReady = false; // 生成失败，允许下次重试
                return;
            }
            lastWords = text;
        }

        // 找已死亡的 companion（GetCompanion 只返回活的）。
        private Pawn GetDeadCompanion()
        {
            if (companionDeathHandled || boundCompanionId < 0 || Find.Maps == null) return null;
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p != null && p.thingIDNumber == boundCompanionId && p.Dead) return p;
                }
            }
            try
            {
                foreach (Pawn p in Find.WorldPawns.AllPawnsAliveOrDead)
                {
                    if (p != null && p.thingIDNumber == boundCompanionId && p.Dead) return p;
                }
            }
            catch { }
            return null;
        }

        // companion 死亡：呈现遗言（预存优先，模板兜底）+ 悼词 + 长期记忆。
        private void OnCompanionDied(Pawn companion)
        {
            companionDeathHandled = true;
            string who = companion == null ? "她" : companion.LabelShort;

            string words = string.IsNullOrEmpty(lastWords) ? GetFallbackLastWords() : lastWords;
            // 用信件呈现"她的最后一句话"，比聊天更醒目、更有仪式感。
            try
            {
                Find.LetterStack.ReceiveLetter(
                    "她的最后一句话",
                    who + "留下的最后的话：\n\n「" + words + "」",
                    LetterDefOf.NeutralEvent,
                    companion);
            }
            catch { }
            // 聊天窗也留一条
            AddChat("系统：" + who + " 走了。只留下一句：「" + words + "」");
            // 悼词（本地）
            string epitaph = GetEpitaph();
            AddChat("系统：（悼念）" + epitaph);
            // 长期记忆
            AddEvent("（永别）" + who + " 离开了，最后一句话是：" + words, 5);
            AddLongTerm("（永别）" + who + " 的遗言：" + words, 5);
        }

        // 主角死亡：companion 若活着，挂 Heartbroken thought + 悲伤独白 + 长期记忆 + 进入守寡。
        // 由主类 OnProtagonistDied 调用（此处只做"遗言与葬礼"新增部分，不重复原有逻辑）。
        private void OnProtagonistDiedGrief(Pawn protagonist, Pawn companion)
        {
            string who = protagonist == null ? "主角" : protagonist.LabelShort;
            MarkGrief();
            if (companion != null && !companion.Dead)
            {
                ThoughtDef heartbroken = DefDatabase<ThoughtDef>.GetNamedSilentFail("RimCompanion_Heartbroken");
                if (heartbroken != null)
                {
                    try { companion.needs.mood.thoughts.memories.TryGainMemory(heartbroken); } catch { }
                }
                // 悲伤独白（本地模板，保证一定说）
                string monologue = GetWidowMonologue(who);
                ShowBubble(companion, monologue);
                AddChat(companion.LabelShort + "：" + monologue);
            }
            AddEvent("（失去你）" + who + " 离开了，我整个人空了。", 5);
            AddLongTerm("（失去你）我失去了" + who + "，这段日子我会一直记得。", 5);
        }

        private void MarkGrief()
        {
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            int until = tick + GriefDays * 60000;
            if (griefUntilTick < until) griefUntilTick = until;
            if (griefStartTick < 0 || griefStartTick > tick) griefStartTick = tick;
        }

        // 淡忘进度 0..1：0=刚死（完全不认），1=冷却结束（准备放下）。供 prompt 分阶段用。
        public float GriefProgress
        {
            get
            {
                if (griefUntilTick < 0 || griefStartTick < 0) return 0f;
                int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
                int span = griefUntilTick - griefStartTick;
                if (span <= 0) return 1f;
                float p = (float)(tick - griefStartTick) / span;
                return p < 0f ? 0f : (p > 1f ? 1f : p);
            }
        }

        // 悼词：根据是否主角存活返回不同口吻。
        public string GetEpitaph()
        {
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            bool protagonistAlive = protagonist != null && !protagonist.Dead;
            string who = companion == null ? "她" : companion.LabelShort;
            string pw = protagonist == null ? "主角" : protagonist.LabelShort;

            if (!protagonistAlive)
            {
                // 主角已死：companion 对主角的悼词
                string[] arr = new string[]
                {
                    "你走了以后，这屋子安静得让我害怕。我会好好活着，替你看着这一切。",
                    "谢谢你把我从孤单里捞出来。" + pw + "，下辈子还找你。",
                    "我会记得你笑起来的样子，记得你熬夜、忘记吃饭、嘴硬心软的样子。",
                    "睡吧，不用再撑着这个家了。剩下的路，我自己走。"
                };
                return arr[Rand.Range(0, arr.Length)];
            }
            // companion 自己死了：旁白式悼词
            string[] arr2 = new string[]
            {
                who + "走了。她到最后也没说后悔遇见你。",
                "墓碑上没刻多少字，只有" + who + "留下的那句话，风一吹像还在耳边。",
                "她一辈子没学会说狠话，连离开都轻轻的。",
                "送走" + who + "那天，天是晴的，像是她怕你难过。"
            };
            return arr2[Rand.Range(0, arr2.Length)];
        }

        private string GetFallbackLastWords()
        {
            string pw = GetProtagonist() == null ? "你" : GetProtagonist().LabelShort;
            string[] arr = new string[]
            {
                "别难过，" + pw + "，我只是先睡一会儿。",
                "这辈子能陪着你，已经够本了。",
                "我不在了，也要记得按时吃饭啊。",
                pw + "，你笑起来最好看了，多笑一笑。"
            };
            return arr[Rand.Range(0, arr.Length)];
        }

        private string GetWidowMonologue(string who)
        {
            string[] arr = new string[]
            {
                "……" + who + "？你起来啊，别吓我。",
                "我以后给谁倒水、催谁睡觉啊……",
                "你要是敢就这么走了，我可饶不了你——" + who + "，你听见没有。",
                "空了一块，怎么都填不满。"
            };
            return arr[Rand.Range(0, arr.Length)];
        }
    }
}
