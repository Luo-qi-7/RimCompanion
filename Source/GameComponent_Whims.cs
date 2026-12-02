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
            "要是下雨的话，我想坐在屋檐下听一会儿。",
            "你说，天上的云走得那么快，它们要去哪啊？",
            "我数了数我们囤的药，好像还能再撑一阵。",
            "刚才有只虫爬过我的手，痒痒的，吓我一跳。",
            "要是能养只猫就好了，毛茸茸的那种。",
            "我在想，等我手艺练好了，给你做件像样的衣服。",
            "今天看到远处的山，突然很想爬上去看看。",
            "有点想听歌，可惜我不会唱。",
            "我给自己编了个小名，就叫……算了，有点害羞。",
            "话说回来，你喜欢什么颜色的花？",
            "我把石头堆成了个小塔，风一吹就倒了，气死。",
            "要是晚上有萤火虫就好了，一闪一闪的。",
            "我刚刚好像把两只袜子穿反了，怪不得怪怪的。",
            "你说人为什么要睡觉啊，睡着了就什么都错过了。",
            "我在偷偷练习怎么夸人，免得哪天嘴笨说不出好听的。",
            "有时候觉得，能在这儿待着，就挺好的。",
            "要是明天出太阳，我们把被子拿出去晒晒吧。",
            "我刚想到一个笑话，可是讲到一半自己先笑了。",
            "你累的时候会想什么？我大概会想晚饭吃什么。"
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
                // 有心愿进行中时，偶尔把心愿念叨一句（轻量台词），其余仍走原台词。
                string wishLine = CurrentWishLine();
                if (wishLine != null && Rand.Range(0, 100) < 50)
                    DeliverWhim(companion, wishLine);
                else
                    DeliverWhim(companion, PickContextWhim(companion));
            }
        }

        // 先按天气/时间试着说一句应景的，说得不重复就用；否则退回本地台词池。
        private string PickContextWhim(Pawn companion)
        {
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastContextWhimTick > 6000)
            {
                string key = null;
                Map map = companion == null ? null : companion.Map;
                if (map != null && map.weatherManager != null)
                {
                    string w = map.weatherManager.curWeather == null ? "" : map.weatherManager.curWeather.defName;
                    if (w != null && (w.Contains("Rain") || w.Contains("Rainy"))) key = "rain";
                    else if (w != null && (w.Contains("Snow") || w.Contains("Fog"))) key = "cold";
                    else if (w != null && (w.Contains("Heat") || w.Contains("Dry"))) key = "hot";
                }
                if (key == null && map != null)
                {
                    float hour = GenLocalDate.HourFloat(map);
                    if (hour < 6f || hour >= 22f) key = Rand.Range(0, 100) < 50 ? "night" : null;
                    else if (hour >= 6f && hour < 8f) key = "dawn";
                }
                if (key != null && CompanionLines.Has(key))
                {
                    lastContextWhimTick = tick;
                    return CompanionLines.Pick(key);
                }
            }
            return PickLocalWhim();
        }

        private int lastContextWhimTick = 0;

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
            }, false, true, false);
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
