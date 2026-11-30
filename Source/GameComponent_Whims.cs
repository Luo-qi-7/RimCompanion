using System;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private static readonly string[] LocalWhims = new string[]
        {
            "刚才风把树叶吹得沙沙响，我差点以为树后面藏着什么人。",
            "我在数仓库里还有多少块砖，数到一半忘了……算了，重来。",
            "突然有点想吃甜的。不是饿，就是嘴馋。",
            "要是今晚有流星就好了，我想许个愿。",
            "你说，我要是学会做饭，会不会把厨房点着？",
            "刚才看见一只小动物从田边跑过去，跑得可快了。",
            "我有点想把床挪到窗边，早上能看见光。",
            "今天要不要在门边摆一盆花？看起来会开心一点。",
            "我刚刚发呆了一会儿，脑子里在编一个只有我知道的小故事。",
            "要是下雨的话，我想坐在屋檐下听一会儿。"
        };

        private readonly object whimLock = new object();
        private string whimPendingText;
        private bool whimReady;

        private void AutoWhimCheck()
        {
            if (RimCompanionMod.Settings == null || !RimCompanionMod.Settings.autoMode ||
                !RimCompanionMod.Settings.enableWhims) return;
            if (Find.TickManager == null || Find.CurrentMap == null) return;

            lock (whimLock)
            {
                if (whimReady)
                {
                    string text = whimPendingText;
                    whimPendingText = null;
                    whimReady = false;
                    Pawn readyPawn = GetCompanion();
                    if (readyPawn != null && !string.IsNullOrEmpty(text)) DeliverWhim(readyPawn, text);
                }
                if (!string.IsNullOrEmpty(whimError))
                {
                    Log.Warning("[RimCompanion] whim: " + whimError);
                    whimError = null;
                }
            }

            int tick = Find.TickManager.TicksGame;
            if (nextWhimTick == 0)
            {
                nextWhimTick = tick + Rand.Range(6000, 12000);
                return;
            }
            if (whimBusy || tick < nextWhimTick) return;

            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Dead || companion.Downed ||
                companion.InMentalState || !IsAIControlled(companion) || !IsIdleJob(companion.CurJobDef))
            {
                nextWhimTick = tick + 600;
                return;
            }

            int danger = Find.CurrentMap.dangerWatcher == null ? 0 : (int)Find.CurrentMap.dangerWatcher.DangerRating;
            if (danger >= 3)
            {
                nextWhimTick = tick + 1800;
                return;
            }

            int baseInterval = RimCompanionMod.Settings.whimFrequency <= 0 ? 24000 :
                (RimCompanionMod.Settings.whimFrequency >= 2 ? 6000 : 12000);
            nextWhimTick = tick + baseInterval + Rand.Range(-baseInterval / 5, baseInterval / 5);

            if (Rand.Range(0, 100) < 45 && !string.IsNullOrEmpty(RimCompanionMod.Settings.apiBaseUrl) &&
                !string.IsNullOrEmpty(RimCompanionMod.Settings.apiModel))
            {
                StartModelWhim();
            }
            else
            {
                DeliverWhim(companion, PickLocalWhim());
            }
        }

        // 从本地台词里挑一句，避开最近说过的，减少重复。
        private string PickLocalWhim()
        {
            System.Collections.Generic.List<string> available = new System.Collections.Generic.List<string>();
            for (int i = 0; i < LocalWhims.Length; i++)
            {
                string line = LocalWhims[i];
                bool recent = false;
                if (whimHistory != null)
                {
                    for (int j = 0; j < whimHistory.Count; j++)
                    {
                        if (whimHistory[j] == line) { recent = true; break; }
                    }
                }
                if (!recent) available.Add(line);
            }
            if (available.Count == 0)
            {
                // 全部都说过了，退回全体，但仍避免与上一条相同。
                string last = whimHistory != null && whimHistory.Count > 0 ? whimHistory[whimHistory.Count - 1] : null;
                available.Clear();
                for (int i = 0; i < LocalWhims.Length; i++)
                    if (LocalWhims[i] != last) available.Add(LocalWhims[i]);
                if (available.Count == 0) return LocalWhims[Rand.Range(0, LocalWhims.Length)];
            }
            return available[Rand.Range(0, available.Count)];
        }

        private void StartModelWhim()
        {
            lock (whimLock) { whimBusy = true; }
            string prompt = "现在没有战斗和紧急任务。请即兴想一个小念头、小剧场或一句自言自语，1-2 句，符合你的性格和当前状态；不要提‘奇思妙想’，不要列动作，不要重复以前说过的内容。只返回 JSON：{\"reply\":\"你的小念头\",\"actions\":[]}。";
            CompanionBrain.AskAsync(prompt, delegate(string content)
            {
                string text = null;
                BrainReply reply = CompanionBrain.ParseReply(content);
                if (reply != null && !string.IsNullOrEmpty(reply.reply)) text = reply.reply;
                else if (!string.IsNullOrEmpty(content)) text = content.Trim();
                if (!string.IsNullOrEmpty(text) && text.Length > 160) text = text.Substring(0, 160);
                lock (whimLock)
                {
                    whimPendingText = text;
                    whimReady = !string.IsNullOrEmpty(text);
                    whimBusy = false;
                }
            }, delegate(string error)
            {
                lock (whimLock)
                {
                    whimError = error;
                    whimBusy = false;
                }
            }, false, true);
        }

        private void DeliverWhim(Pawn companion, string text)
        {
            if (companion == null || string.IsNullOrEmpty(text)) return;
            text = text.Trim();
            if (text.Length == 0) return;
            if (whimHistory == null) whimHistory = new System.Collections.Generic.List<string>();
            whimHistory.Add(text);
            if (whimHistory.Count > 12) whimHistory.RemoveAt(0);
            AddChat(companion.LabelShort + "：" + text);
            ShowBubble(companion, text);
            if (memories != null)
            {
                memories.Add("小念头：" + text);
                if (memories.Count > 40) memories.RemoveAt(0);
            }
        }
    }
}
