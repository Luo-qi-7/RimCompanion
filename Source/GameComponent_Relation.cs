using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    // 关系弧线：吃醋（Jealousy）与 闹别扭/和好（Sulk）。
    // 独立 partial 文件，避免与 GameComponent_Bond / CompanionSettings 等他人改动冲突。
    public partial class GameComponent_Companion
    {
        // ---- 吃醋 ----
        public int lastJealousyTick = -999999;
        public int lastJealousyEventKey = 0; // 记录已触发过的“恋人事件”签名，避免同一事件重复吃醋

        // ---- 闹别扭 ----
        public bool isSulking = false;
        public int sulkStartTick = 0;
        public float sulkDisappoint = 0f;       // 失望值 0-5
        public int lastSulkJudgeTick = -999999; // 上次哄好判定 tick（每小时最多一次）

        // ---- 线程安全：异步回调（子线程）只入队，主线程 Tick 落地 ----
        private readonly object sulkLock = new object();
        private bool sulkJudgePending = false;      // 子线程判定结果待落地
        private bool sulkJudgeForgiven = false;
        private string sulkJudgeReply = "";
        private bool sulkJudgeError = false;

        private const int JealousyCooldownTicks = 60000; // 1 游戏日
        private const int SulkMaxDurationTicks = 120000; // 2 游戏日
        private const int SulkJudgeCooldownTicks = 2500; // 1 游戏小时
        private const float SulkTriggerDisappoint = 3f;

        private bool JealousyEnabled
        {
            get { return RimCompanionMod.Settings == null || RimCompanionMod.Settings.enableJealousy; }
        }

        private bool SulkEnabled
        {
            get { return RimCompanionMod.Settings == null || RimCompanionMod.Settings.enableSulk; }
        }

        private void ExposeRelation()
        {
            Scribe_Values.Look(ref lastJealousyTick, "lastJealousyTick", -999999);
            Scribe_Values.Look(ref lastJealousyEventKey, "lastJealousyEventKey", 0);
            Scribe_Values.Look(ref isSulking, "isSulking", false);
            Scribe_Values.Look(ref sulkStartTick, "sulkStartTick", 0);
            Scribe_Values.Look(ref sulkDisappoint, "sulkDisappoint", 0f);
            Scribe_Values.Look(ref lastSulkJudgeTick, "lastSulkJudgeTick", -999999);
        }

        // ========================================================
        // 吃醋
        // ========================================================

        // 每 300 tick 调用一次。
        private void AutoJealousyCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null || RimCompanionMod.Settings == null) return;
            if (!JealousyEnabled) return;
            if (!RimCompanionMod.Settings.autoMode) return;
            if (IsGrieving) return; // 心碎/守丧期间暂停吃醋

            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null || companion.Dead || protagonist.Dead) return;
            if (!companion.Spawned || companion.Map != protagonist.Map) return;
            if (bondLevel <= 0) return;                          // 需已绑定（羁绊>0）
            if (companion.Downed || companion.InMentalState) return;
            if (companion.CurJob != null && companion.CurJobDef == JobDefOf.AttackMelee) return;
            Map map = Find.CurrentMap;
            if (map.dangerWatcher != null && (int)map.dangerWatcher.DangerRating >= 2) return; // 非战斗
            if (GetAffection(companion) < 40f) return;

            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastJealousyTick < JealousyCooldownTicks) return;

            int eventKey = CountProtagonistLovers(protagonist);
            if (eventKey < 2) return;                            // 恋人数量 > 1 才算“和别人走近”
            if (eventKey <= lastJealousyEventKey) return;        // 同一事件只吃一次醋

            lastJealousyTick = tick;
            lastJealousyEventKey = eventKey;

            string line = CompanionLines.Has("jealous") ? CompanionLines.Pick("jealous") : P(JealousyFallbackLines);
            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);
            AddMoodMemory(companion, -3f, 0, "看到你和别人走近");
            // 挂上 Defs 里定义的吃醋心情（之前定义了却没人用）
            TryGainCompanionThought(companion, "RimCompanion_Jealous");
            AddEvent("（吃醋）看到你和别人走近", 3);
        }

        private static readonly string[] JealousyFallbackLines = new string[]
        {
            "……那个人是谁啊？你笑得那么开心。",
            "我不是小气，我就是……有点不舒服。",
            "你跟她说话的语气，和对我不一样呢。",
            "算了，你去忙吧，我自己待会儿。",
            "哼，我才不是吃醋。才不是。"
        };

        // 统计主角的恋人数量（用于判断“新恋人 / 与别人走近”）。
        private static int CountProtagonistLovers(Pawn protagonist)
        {
            if (protagonist == null || protagonist.relations == null) return 0;
            int count = 0;
            List<DirectPawnRelation> direct = protagonist.relations.DirectRelations;
            if (direct != null)
            {
                foreach (DirectPawnRelation rel in direct)
                {
                    if (rel == null || rel.def == null) continue;
                    if (rel.def == PawnRelationDefOf.Lover || rel.def == PawnRelationDefOf.Spouse ||
                        (rel.def.defName != null && rel.def.defName.IndexOf("Fiance", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        // ========================================================
        // 闹别扭 / 和好
        // ========================================================

        // 公开方法：供“心愿过期”等未来逻辑累加失望值。
        public void AddDisappointment(float amount)
        {
            if (amount <= 0f) return;
            sulkDisappoint = Mathf.Clamp(sulkDisappoint + amount, 0f, 5f);
        }

        // 每 600 tick 调用一次：检查是否要进入闹别扭 / 是否该超时解除。
        private void AutoSulkCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null || RimCompanionMod.Settings == null) return;
            if (!SulkEnabled) return;
            if (IsGrieving) return; // 心碎/守丧期间暂停闹别扭

            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null || companion.Dead || protagonist.Dead) return;
            if (!companion.Spawned) return;

            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;

            if (!isSulking)
            {
                if (sulkDisappoint >= SulkTriggerDisappoint)
                {
                    BeginSulk(companion, tick);
                }
                return;
            }

            // 已闹别扭：超时自动解除。
            if (tick - sulkStartTick >= SulkMaxDurationTicks)
            {
                EndSulk(companion, "算了，这次原谅你。", writeMemory: true);
            }
        }

        private void BeginSulk(Pawn companion, int tick)
        {
            isSulking = true;
            sulkStartTick = tick;
            string line = CompanionLines.Has("sulk") ? CompanionLines.Pick("sulk") : P(SulkStartFallbackLines);
            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);
            AddEvent("（闹别扭）" + companion.LabelShort + "不太高兴，话变少了。", 2);
            sulkDisappoint = 0f; // 进入闹别扭后清零失望值，避免立刻重复触发
        }

        private void EndSulk(Pawn companion, string line, bool writeMemory)
        {
            if (!isSulking) return;
            isSulking = false;
            sulkStartTick = 0;
            sulkDisappoint = 0f;
            if (companion != null && !string.IsNullOrEmpty(line))
            {
                ShowBubble(companion, line);
                AddChat(companion.LabelShort + "：" + line);
            }
            if (writeMemory)
            {
                AddEvent("（和好）" + (companion == null ? "她" : companion.LabelShort) + "消气了。", 3);
                // 和好写进中期记忆，并留一条「日后可能被提起」的记挂。
                AddChat((companion == null ? "她" : companion.LabelShort) + "：（小声）上次那事……我可记着呢。");
                if (memories != null)
                {
                    memories.Add("（记着）上次闹别扭被哄好了，但心里还惦记着。");
                    if (memories.Count > 40) memories.RemoveAt(0);
                }
            }
            // 挂上和好心情（Defs 里定义了 RimCompanion_SulkCured 却没人用）
            TryGainCompanionThought(companion, "RimCompanion_SulkCured");
        }

        // 安全地给伴偶挂一个已定义的 ThoughtDef（找不到就跳过）。
        private static void TryGainCompanionThought(Pawn companion, string defName)
        {
            if (companion == null || companion.needs == null || companion.needs.mood == null) return;
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(defName);
            if (def == null) return;
            try { companion.needs.mood.thoughts.memories.TryGainMemory(def); } catch { }
        }

        private static readonly string[] SulkStartFallbackLines = new string[]
        {
            "……我有点累了，先不说话了。",
            "你说的那些，我都记着呢。",
            "哼。",
            "算了，我自己待一会儿。"
        };

        // 推脱台词（闹别扭期间执行非必要指令时使用）。
        private static readonly string[] SulkRefuseLines = new string[]
        {
            "……我现在不想动。",
            "你自己弄嘛，我懒得管。",
            "哼，凭什么听你的。",
            "等我想做了再说吧。"
        };

        // 闹别扭期间：对非救援/非战斗/非治疗类的指令，有一定概率推脱。
        // 返回 true 表示“已推脱并消耗了这条指令”。
        // 重要：此函数绝不能被用于拦截救援/战斗/治疗，调用方须先判定动作类别。
        private bool TrySulkRefuse(Pawn companion)
        {
            if (!isSulking || companion == null) return false;
            // ~55% 概率推脱
            if (Rand.Value > 0.55f) return false;
            string line = P(SulkRefuseLines);
            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);
            return true;
        }

        // 判断一个 tool 名是否属于“闹别扭也不能拦”的动作（救援/战斗/治疗）。
        private static bool IsCriticalProtectedTool(string tool)
        {
            if (string.IsNullOrEmpty(tool)) return false;
            switch (tool)
            {
                case "rescue_player":
                case "treat_player":
                case "self_tend":
                case "medical_care":
                case "draft":
                case "attack_all":
                case "hostility_response":
                    return true;
                default:
                    return false;
            }
        }

        // 关键词判定：玩家是否在哄她（仅在 isSulking 时走模型）。
        private static bool IsCourtingCheerup(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return ContainsAny(text, "哄", "对不起", "抱歉", "别生气", "别气了", "原谅我", "我错了",
                "消消气", "不气了", "对不起嘛", "是我不好", "别不开心");
        }

        // 哄好判定：把玩家原话 + 状态发模型，返回 {forgiven, reply}。
        // 每小时最多判定一次（lastSulkJudgeTick 防刷）。
        // 返回值：若已处理（无论哄好与否）返回 true，否则 false。
        private bool TrySulkJudge(string text)
        {
            if (!isSulking) return false;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null) return false;

            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastSulkJudgeTick < SulkJudgeCooldownTicks)
            {
                // 冷却中：给个轻提示，不花模型。
                ShowBubble(companion, "……我现在还不想听这些。");
                return true;
            }
            lastSulkJudgeTick = tick;

            string who = protagonist == null ? "主角" : protagonist.LabelShort;
            string prompt =
                "你是游戏《环世界》里的陪伴型助手「" + companion.LabelShort + "」，此刻正在对主角「" + who + "」闹别扭、" +
                "心里有气还没消。主角现在来哄你了，原话是：\n\"" + text + "\"\n\n" +
                "请判断这句哄话是否足以让你消气。只返回一个 JSON，不要其它文字：\n" +
                "{\"forgiven\": true 或 false, \"reply\": \"你回的一句话（1-2句，符合闹别扭中又心软的语气）\"}";

            CompanionBrain.AskAsync(prompt, delegate (string content)
            {
                // 【线程安全】子线程只解析、入队，绝不直接碰游戏对象。
                bool forgiven = false;
                string reply = "";
                try
                {
                    string t = content == null ? "" : content.Trim();
                    if (t.StartsWith("```"))
                    {
                        int f = t.IndexOf('\n');
                        int l = t.LastIndexOf("```", StringComparison.Ordinal);
                        if (f >= 0 && l > f) t = t.Substring(f + 1, l - f - 1).Trim();
                    }
                    int bi = t.IndexOf("{", StringComparison.Ordinal);
                    int ei = t.LastIndexOf("}", StringComparison.Ordinal);
                    if (bi >= 0 && ei > bi) t = t.Substring(bi, ei - bi + 1);
                    // 容错：去掉 "forgiven": 和 true 之间的所有空白再匹配
                    string compact = System.Text.RegularExpressions.Regex.Replace(t, "\\s+", "");
                    forgiven = compact.IndexOf("\"forgiven\":true", StringComparison.OrdinalIgnoreCase) >= 0;
                    reply = ExtractRelationString(t, "reply");
                }
                catch { }

                lock (sulkLock)
                {
                    sulkJudgePending = true;
                    sulkJudgeForgiven = forgiven;
                    sulkJudgeReply = reply;
                    sulkJudgeError = false;
                }
            }, delegate (string error)
            {
                // 【线程安全】失败也只入队，主线程落地兜底台词。
                lock (sulkLock)
                {
                    sulkJudgePending = true;
                    sulkJudgeForgiven = false;
                    sulkJudgeReply = "";
                    sulkJudgeError = true;
                }
            }, true, false);

            return true;
        }

        // 主线程落地异步哄好判定结果。由主类 Tick 调用（建议 %3）。
        private void FlushSulkJudge()
        {
            bool pending, forgiven, isErr;
            string reply;
            lock (sulkLock)
            {
                if (!sulkJudgePending) return;
                pending = true;
                forgiven = sulkJudgeForgiven;
                reply = sulkJudgeReply;
                isErr = sulkJudgeError;
                sulkJudgePending = false;
                sulkJudgeForgiven = false;
                sulkJudgeReply = "";
                sulkJudgeError = false;
            }
            if (!pending) return;

            Pawn companion = GetCompanion();
            if (companion == null) return;

            if (isErr || !isSulking)
            {
                // 失败或已不在闹别扭：给一句兜底/跳过
                if (isErr && isSulking)
                {
                    string line = "……我暂时还不想说话。";
                    ShowBubble(companion, line);
                    AddChat(companion.LabelShort + "：" + line);
                }
                return;
            }

            if (string.IsNullOrEmpty(reply))
                reply = forgiven ? "……好啦好啦，这次就原谅你。下不为例。" : "……我还没消气呢，再想想。";

            if (forgiven)
            {
                EndSulk(companion, reply, writeMemory: true);
                AddMoodMemoryForHours(companion, 4f, 2f, "被玩家哄好了");
                AddAffection(companion, 1f);
            }
            else
            {
                ShowBubble(companion, reply);
                AddChat(companion.LabelShort + "：" + reply);
            }
        }

        // 从 JSON 片段里抽一个字符串字段（极简实现，处理 \" 转义）。
        private static string ExtractRelationString(string json, string field)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(field)) return "";
            string key = "\"" + field + "\"";
            int k = json.IndexOf(key, StringComparison.Ordinal);
            if (k < 0) return "";
            int colon = json.IndexOf(':', k + key.Length);
            if (colon < 0) return "";
            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = q1 + 1; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '\\' && i + 1 < json.Length)
                {
                    char n = json[i + 1];
                    if (n == 'n') sb.Append('\n');
                    else if (n == '"') sb.Append('"');
                    else if (n == '\\') sb.Append('\\');
                    else sb.Append(n);
                    i++;
                }
                else if (ch == '"')
                {
                    break;
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }
}
