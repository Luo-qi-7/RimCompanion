using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;

namespace RimCompanion
{
    // 讲述人 / 八卦者：她主动留意殖民地的社交与大事，用自己的口吻讲给你听。
    // 全部作为 GameComponent_Companion 的 partial 扩展。
    // 事件来源（真实 API）：
    //   1) 社交：遍历地图上殖民者两两 Opinion 快照，与上次快照对比，好感大涨/大跌即八卦。
    //      另叠加 Pawn.interactions.lastInteractionDef 的最近互动（告白/吵架那类 InteractionDef 的名称）。
    //   2) 大事：读 TaleManager.AllTalesListForReading 里近期（2天内）的 Tale，
    //      经 TaleDef.defName 判定类别（死亡/袭击/婚礼/迁徙）。
    // 线程：模型生成走 CompanionBrain.AskAsync(automatic:true)，异步回调只入 storyLock 队列，
    //       主线程 Tick 里 FlushStorytellerQueues() 落地 ShowBubble + AddChat。无 API 用本地台词池。
    public partial class GameComponent_Companion
    {
        // ===================== 数据结构 =====================

        // 一条待落地的讲述（后台线程写入，主线程消费）。
        private class PendingTale
        {
            public string text;
            public string key;
            public PendingTale(string text, string key) { this.text = text; this.key = key; }
        }

        // 最近一次某个「二人对」的好感基线，用于边沿检测（好感变化量）。
        // pairKey 用 a*397^b 生成唯一键，aId/bId 存原始 id 便于反查，opinion 存上次观测值。
        public class OpinionSnapshot : IExposable
        {
            public int aId;
            public int bId;
            public int opinion;   // a 对 b 的 Opinion

            public void ExposeData()
            {
                Scribe_Values.Look(ref aId, "aId", 0);
                Scribe_Values.Look(ref bId, "bId", 0);
                Scribe_Values.Look(ref opinion, "opinion", 0);
            }
        }

        // 持久化：已讲述事件的 key（去重）与最近讲述的 tick/day。
        public List<string> storyToldKeys = new List<string>();
        public List<OpinionSnapshot> storyOpinionBaseline = new List<OpinionSnapshot>();
        public int storyLastTellTick = -99999;
        public int storyLastTellDay = -1;
        public int storyLastScanTick = -1;

        private const int StoryToldKeysCap = 80;
        private const int StoryOpinionBaselineCap = 256;
        private const int StoryOpinionBigDelta = 12;      // 好感一次变化超过这个值才算“明显变化”
        private const int StoryMaxPerDay = 2;             // 一天最多主动说 2 次

        private readonly object storyLock = new object();
        private readonly List<PendingTale> pendingTales = new List<PendingTale>();
        // 标记：本轮是否已有正在排队的模型请求（避免同一 tick 重复触发多路 AskAsync）。
        private bool storyRequestInFlight;

        private void ExposeStoryteller()
        {
            Scribe_Collections.Look(ref storyToldKeys, "storyToldKeys", LookMode.Value);
            Scribe_Collections.Look(ref storyOpinionBaseline, "storyOpinionBaseline", LookMode.Deep);
            Scribe_Values.Look(ref storyLastTellTick, "storyLastTellTick", -99999);
            Scribe_Values.Look(ref storyLastTellDay, "storyLastTellDay", -1);
            Scribe_Values.Look(ref storyLastScanTick, "storyLastScanTick", -1);
            if (storyToldKeys == null) storyToldKeys = new List<string>();
            if (storyOpinionBaseline == null) storyOpinionBaseline = new List<OpinionSnapshot>();
        }

        // OpinionSnapshot 已实现 IExposable（见上），LookMode.Deep 可直接序列化。

        // ===================== 主调度（每 %2000 tick 由主类调用）=====================

        private void StorytellerTick()
        {
            if (Current.Game == null || Find.TickManager == null) return;
            if (RimCompanionMod.Settings != null && !RimCompanionMod.Settings.autoMode) return;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Dead) return;
            Map map = companion.Map;
            if (map == null) return;

            storyLastScanTick = Find.TickManager.TicksGame;

            // 今日额度：一天最多主动说 1~2 次。
            int today = GenDate.DaysPassed;
            if (today != storyLastTellDay) { storyLastTellDay = today; }

            // 正在排队生成中就不再触发新一轮，避免堆叠。
            if (storyRequestInFlight) return;
            if (CountTodayTold() >= StoryMaxPerDay) return;

            // 冷却：距上次讲述至少 1/3 天（~20000 tick），防止连续刷。
            if (Find.TickManager.TicksGame - storyLastTellTick < 20000) return;

            // 1) 先找社交大事（好感边沿）
            StoryEvent ev = DetectSocialEvent(map, companion);
            // 2) 没有社交事件，就看游戏 tale 里的大事
            if (ev == null) ev = DetectTaleEvent(map, companion);
            // 3) 都没有就安静
            if (ev == null) return;

            if (IsTold(ev.key)) return;
            MarkTold(ev.key);            // 先占位去重，防止同一事件重复触发
            RequestTell(ev, companion, map);
        }

        // ===================== 事件检测：社交 =====================

        // 返回一条需要讲述的事件；同时刷新好感基线。
        private StoryEvent DetectSocialEvent(Map map, Pawn companion)
        {
            List<Pawn> colonists = new List<Pawn>();
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            {
                if (p != null && !p.Dead && p.RaceProps.Humanlike) colonists.Add(p);
            }
            if (colonists.Count < 2) { storyOpinionBaseline.Clear(); return null; }

            StoryEvent result = null;
            int biggestDelta = 0;
            Pawn bigA = null, bigB = null;

            // 两两比较（殖民者数量一般很小，O(n^2) 可接受）。
            for (int i = 0; i < colonists.Count; i++)
            {
                for (int j = 0; j < colonists.Count; j++)
                {
                    if (i == j) continue;
                    Pawn a = colonists[i];
                    Pawn b = colonists[j];
                    int opA = a.relations == null ? 0 : a.relations.OpinionOf(b);

                    int key = PairKey(a.thingIDNumber, b.thingIDNumber);
                    int prev = GetBaseline(key, opA);   // 首次出现没有基线，返回当前值（delta=0）
                    int delta = opA - prev;
                    SetBaseline(key, a.thingIDNumber, b.thingIDNumber, opA);

                    if (Math.Abs(delta) >= StoryOpinionBigDelta && Math.Abs(delta) > biggestDelta)
                    {
                        biggestDelta = Math.Abs(delta);
                        bigA = a; bigB = b;
                        result = BuildSocialEvent(a, b, delta);
                    }
                }
            }

            // 额外：扫近期社交互动（告白/吵架通过 InteractionDef 名称体现）。只在没有更强的好感事件时使用。
            if (result == null)
            {
                StoryEvent interEv = DetectRecentInteraction(colonists);
                if (interEv != null) result = interEv;
            }
            return result;
        }

        private StoryEvent BuildSocialEvent(Pawn a, Pawn b, int delta)
        {
            string kind = delta > 0 ? "友" : "怨";
            // key 用 双方 id + 方向 + 量级档，避免同一次变化反复触发；不发 tick 保留一点去重弹性。
            string key = "soc:" + a.thingIDNumber + ":" + b.thingIDNumber + ":" + kind + ":" + (delta > 0 ? "up" : "dn");
            StoryEvent ev = new StoryEvent();
            ev.key = key;
            ev.kind = delta > 0 ? StoryKind.FriendUp : StoryKind.FriendDown;
            ev.pawnA = a;
            ev.pawnB = b;
            ev.delta = delta;
            return ev;
        }

        // 扫殖民者最近一次互动，若 InteractionDef 名称像“告白/亲密/吵架”就八卦。
        private StoryEvent DetectRecentInteraction(List<Pawn> colonists)
        {
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn p = colonists[i];
                if (p.interactions == null) continue;
                InteractionDef def = p.interactions.LastInteractionDef;
                if (def == null) continue;
                string dn = def.defName == null ? "" : def.defName.ToLowerInvariant();
                StoryKind kind;
                if (dn.Contains("romance") || dn.Contains("lovin") || dn.Contains("flirt") || dn.Contains("kiss") || dn.Contains("marriage"))
                    kind = StoryKind.Romance;
                else if (dn.Contains("insult") || dn.Contains("socialfight") || dn.Contains("fight"))
                    kind = StoryKind.Quarrel;
                else continue;

                Pawn other = LastInteractionPartner(p);
                if (other == null) continue;
                StoryEvent ev = new StoryEvent();
                ev.key = "int:" + p.thingIDNumber + ":" + other.thingIDNumber + ":" + kind;
                ev.kind = kind;
                ev.pawnA = p;
                ev.pawnB = other;
                ev.delta = 0;
                return ev;
            }
            return null;
        }

        // pawn 对最近互动对象：从互动记录里取，取不到就返回 null（降级为不八卦）。
        private Pawn LastInteractionPartner(Pawn p)
        {
            // Pawn_InteractionsTracker 只暴露 LastInteractionDef，不直接暴露“和谁”。
            // 降级：在殖民者集合里找与 p 社交好感最高的那个做近似（最近互动通常发生在关系近的人之间）。
            Map map = p.Map;
            if (map == null) return null;
            Pawn best = null; int bestOp = int.MinValue;
            foreach (Pawn q in map.mapPawns.FreeColonistsSpawned)
            {
                if (q == null || q == p || q.Dead) continue;
                int op = p.relations != null ? p.relations.OpinionOf(q) : 0;
                if (op > bestOp) { bestOp = op; best = q; }
            }
            return best;
        }

        // ===================== 事件检测：大事（Tale）=====================

        private StoryEvent DetectTaleEvent(Map map, Pawn companion)
        {
            TaleManager tm = Find.TaleManager;
            if (tm == null) return null;
            List<Tale> tales = tm.AllTalesListForReading;
            if (tales == null) return null;

            int now = Find.TickManager.TicksGame;
            // 只看近期（2 天内）的 tale，避免翻旧账。
            const int recentTicks = 120000;
            for (int i = tales.Count - 1; i >= 0; i--)
            {
                Tale t = tales[i];
                if (t == null || t.def == null) continue;
                if (t.AgeTicks > recentTicks) continue;
                if (t.hidden) continue;

                string dn = t.def.defName == null ? "" : t.def.defName.ToLowerInvariant();
                StoryKind kind;
                if (dn.Contains("killed") || dn.Contains("died") || dn.Contains("death"))
                    kind = StoryKind.Death;
                else if (dn.Contains("raid") || dn.Contains("attacked") || dn.Contains("battle"))
                    kind = StoryKind.Raid;
                else if (dn.Contains("married") || dn.Contains("marriage") || dn.Contains("wedding"))
                    kind = StoryKind.Marriage;
                else if (dn.Contains("leave") || dn.Contains("depart") || dn.Contains("travel") || dn.Contains("caravan"))
                    kind = StoryKind.Depart;
                else continue;

                // key 用 tale 自身 id，天然唯一，天然去重。
                string key = "tale:" + t.id + ":" + kind;
                StoryEvent ev = new StoryEvent();
                ev.key = key;
                ev.kind = kind;
                ev.pawnA = t.DominantPawn;
                ev.delta = 0;
                ev.summary = SafeShortSummary(t);
                return ev;
            }
            return null;
        }

        private static string SafeShortSummary(Tale t)
        {
            try { return t.ShortSummary == null ? "" : t.ShortSummary.ToString(); }
            catch { return ""; }
        }

        // ===================== 生成讲述（异步 + 本地兜底）=====================

        private void RequestTell(StoryEvent ev, Pawn companion, Map map)
        {
            int tick = Find.TickManager.TicksGame;
            string localLine = LocalStoryLine(ev);

            bool autoMode = RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode;
            if (!autoMode)
            {
                EnqueueTale(localLine, ev.key, tick);
                return;
            }

            string prompt = BuildStoryPrompt(ev, companion, map);
            storyRequestInFlight = true;
            try
            {
                CompanionBrain.AskAsync(prompt, delegate (string content)
                {
                    storyRequestInFlight = false;
                    string body = CleanModelText(content);
                    if (string.IsNullOrEmpty(body)) body = localLine;
                    EnqueueTale(body, ev.key, tick);
                },
                delegate (string err)
                {
                    storyRequestInFlight = false;
                    EnqueueTale(localLine, ev.key, tick);
                }, false, true, false);
            }
            catch
            {
                storyRequestInFlight = false;
                EnqueueTale(localLine, ev.key, tick);
            }
        }

        private string BuildStoryPrompt(StoryEvent ev, Pawn companion, Map map)
        {
            string who = companion.LabelShort;
            string proto = GetProtagonist() == null ? "主人" : GetProtagonist().LabelShort;
            StringBuilder sb = new StringBuilder();
            sb.Append("[殖民地讲述] 你是殖民地里的她（").Append(who).Append("），平时爱八卦、爱点评。");
            sb.Append("现在你留意到一件事，请用你自己的口吻跟 ").Append(proto).Append(" 讲一两句：\n");
            switch (ev.kind)
            {
                case StoryKind.FriendUp:
                    sb.Append("事件：").Append(ev.pawnA.LabelShort).Append(" 和 ").Append(ev.pawnB.LabelShort)
                      .Append(" 的关系最近明显变好了（好感 +").Append(ev.delta).Append("）。");
                    break;
                case StoryKind.FriendDown:
                    sb.Append("事件：").Append(ev.pawnA.LabelShort).Append(" 和 ").Append(ev.pawnB.LabelShort)
                      .Append(" 好像闹别扭了（好感 ").Append(ev.delta).Append("）。");
                    break;
                case StoryKind.Romance:
                    sb.Append("事件：").Append(ev.pawnA.LabelShort).Append(" 和 ").Append(ev.pawnB.LabelShort)
                      .Append(" 之间有点暧昧/亲密的互动。");
                    break;
                case StoryKind.Quarrel:
                    sb.Append("事件：").Append(ev.pawnA.LabelShort).Append(" 和 ").Append(ev.pawnB.LabelShort)
                      .Append(" 吵起来了。");
                    break;
                case StoryKind.Death:
                    sb.Append("事件：殖民地有人去世了。").Append(string.IsNullOrEmpty(ev.summary) ? "" : "（" + ev.summary + "）");
                    break;
                case StoryKind.Raid:
                    sb.Append("事件：殖民地刚遭遇袭击/战斗。").Append(string.IsNullOrEmpty(ev.summary) ? "" : "（" + ev.summary + "）");
                    break;
                case StoryKind.Marriage:
                    sb.Append("事件：有人结婚了/办了婚礼。").Append(string.IsNullOrEmpty(ev.summary) ? "" : "（" + ev.summary + "）");
                    break;
                case StoryKind.Depart:
                    sb.Append("事件：有人离开了殖民地/出远门了。").Append(string.IsNullOrEmpty(ev.summary) ? "" : "（" + ev.summary + "）");
                    break;
                default:
                    sb.Append("事件：").Append(ev.summary);
                    break;
            }
            string recent = BuildRecentMemorySnippet(2);
            if (!string.IsNullOrEmpty(recent)) sb.Append("\n最近还发生的：\n").Append(recent);
            sb.Append("\n要求：80 字以内，口语、带点你自己的态度（八卦或感慨），只输出你要说的话，不要引号、不要解释、不要旁白。");
            return sb.ToString();
        }

        // 后台线程：只入队。
        private void EnqueueTale(string text, string key, int tick)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (storyLock) { pendingTales.Add(new PendingTale(text, key)); }
        }

        // 主线程（Tick 每 3 tick）落地：冒泡 + 进聊天流 + 记事件。
        private void FlushStorytellerQueues()
        {
            PendingTale pick = null;
            lock (storyLock)
            {
                if (pendingTales.Count > 0)
                {
                    pick = pendingTales[pendingTales.Count - 1]; // 只要最新一条，丢弃过期积压
                    pendingTales.Clear();
                }
            }
            if (pick == null) return;

            Pawn companion = GetCompanion();
            if (companion == null) return;

            ShowBubble(companion, pick.text);
            AddChat(companion.LabelShort + "：" + pick.text);
            AddEvent("（讲述）" + pick.text, 2);
            storyLastTellTick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            storyLastTellDay = GenDate.DaysPassed;
            todayToldCount = CountTodayTold() + 1;
        }

        // 今日已讲述次数（按 storyLastTellDay 变化清零；这里用估算：从 key 里无法反推，故用简单计数）。
        private int todayToldCount;

        private int CountTodayTold()
        {
            if (storyLastTellDay != GenDate.DaysPassed) return 0;
            return todayToldCount;
        }

        // ===================== 去重 key =====================

        private bool IsTold(string key)
        {
            if (storyToldKeys == null || string.IsNullOrEmpty(key)) return false;
            return storyToldKeys.Contains(key);
        }

        private void MarkTold(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (storyToldKeys == null) storyToldKeys = new List<string>();
            if (storyToldKeys.Contains(key)) return;
            storyToldKeys.Add(key);
            while (storyToldKeys.Count > StoryToldKeysCap) storyToldKeys.RemoveAt(0);
        }

        // ===================== 好感基线 =====================

        private static int PairKey(int a, int b) { return a * 397 ^ b; }

        private int GetBaseline(int pairKey, int fallback)
        {
            if (storyOpinionBaseline == null) return fallback;
            for (int i = 0; i < storyOpinionBaseline.Count; i++)
            {
                OpinionSnapshot s = storyOpinionBaseline[i];
                if (s != null && PairKey(s.aId, s.bId) == pairKey) return s.opinion;
            }
            return fallback;
        }

        private void SetBaseline(int pairKey, int aId, int bId, int opinion)
        {
            if (storyOpinionBaseline == null) storyOpinionBaseline = new List<OpinionSnapshot>();
            for (int i = 0; i < storyOpinionBaseline.Count; i++)
            {
                OpinionSnapshot s = storyOpinionBaseline[i];
                if (s != null && PairKey(s.aId, s.bId) == pairKey) { s.opinion = opinion; return; }
            }
            OpinionSnapshot ns = new OpinionSnapshot();
            ns.aId = aId; ns.bId = bId; ns.opinion = opinion;
            storyOpinionBaseline.Add(ns);
            while (storyOpinionBaseline.Count > StoryOpinionBaselineCap) storyOpinionBaseline.RemoveAt(0);
        }

        // ===================== 本地台词池（无 API 兜底，每类 ≥2 句，覆盖 10+ 场景）=====================

        private string LocalStoryLine(StoryEvent ev)
        {
            string a = ev.pawnA == null ? "有人" : ev.pawnA.LabelShort;
            string b = ev.pawnB == null ? "有人" : ev.pawnB.LabelShort;
            switch (ev.kind)
            {
                case StoryKind.FriendUp:
                    return Pick(a + " 和 " + b + " 最近走得可近了，是不是有什么事瞒着我们呀？",
                                "哎你发现没有，" + a + " 和 " + b + " 好得跟一个人似的。");
                case StoryKind.FriendDown:
                    return Pick(a + " 和 " + b + " 今天怪怪的，气氛不太对哦。",
                                "我刚看见 " + a + " 和 " + b + " 脸都拉下来了，吵架了？");
                case StoryKind.Romance:
                    return Pick(a + " 和 " + b + " 那眼神……啧啧，我什么都没说。",
                                "喂，" + a + " 和 " + b + " 之间有点意思，你信不信？");
                case StoryKind.Quarrel:
                    return Pick("刚 " + a + " 和 " + b + " 吵起来了，我都不敢出声。",
                                a + " 和 " + b + " 又拌嘴了，真是的。");
                case StoryKind.Death:
                    return Pick("……有人走了。" + (string.IsNullOrEmpty(ev.summary) ? "" : ev.summary + "。") + "大家都还好吗。",
                                "这种时候，我特别不想说话。" + (string.IsNullOrEmpty(ev.summary) ? "" : ev.summary + "。"));
                case StoryKind.Raid:
                    return Pick("打起来了！都小心点，我在呢。",
                                "又是袭击……你们撑住，我给你们盯着。");
                case StoryKind.Marriage:
                    return Pick("有人结婚了欸，真好。我也想有一天……算了。",
                                "婚礼真好看，我偷偷羡慕了一下。");
                case StoryKind.Depart:
                    return Pick("有人出远门了，家里一下空了。" + (string.IsNullOrEmpty(ev.summary) ? "" : ev.summary + "。"),
                                "又送走一个人，路上平安吧。");
                default:
                    return Pick("殖民地今天有点动静。" + ev.summary,
                                "我好像错过了什么，你说说看？");
            }
        }

        private static string Pick(string s1, string s2)
        {
            return Rand.Value < 0.5f ? s1 : s2;
        }

        // ===================== 事件结构 =====================

        private enum StoryKind { FriendUp, FriendDown, Romance, Quarrel, Death, Raid, Marriage, Depart }

        private class StoryEvent
        {
            public string key;
            public StoryKind kind;
            public Pawn pawnA;
            public Pawn pawnB;
            public int delta;
            public string summary = "";
        }
    }
}
