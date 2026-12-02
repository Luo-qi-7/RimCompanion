using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    // 时间沉淀：远征时写信 + 季度日记。全部作为 GameComponent_Companion 的 partial 扩展。
    public partial class GameComponent_Companion
    {
        // ===================== 数据结构 =====================
        public class Letter : IExposable
        {
            public string text;
            public int tick;
            public bool read;
            public Letter() { }
            public Letter(string text, int tick) { this.text = text; this.tick = tick; this.read = false; }
            public void ExposeData()
            {
                Scribe_Values.Look(ref text, "text", "");
                Scribe_Values.Look(ref tick, "tick", 0);
                Scribe_Values.Look(ref read, "read", false);
            }
        }

        public class DiaryEntry : IExposable
        {
            public string text;
            public int tick;
            public int quadrum;
            public DiaryEntry() { }
            public DiaryEntry(string text, int tick, int quadrum) { this.text = text; this.tick = tick; this.quadrum = quadrum; }
            public void ExposeData()
            {
                Scribe_Values.Look(ref text, "text", "");
                Scribe_Values.Look(ref tick, "tick", 0);
                Scribe_Values.Look(ref quadrum, "quadrum", 0);
            }
        }

        public List<Letter> letters = new List<Letter>();
        public List<DiaryEntry> diaries = new List<DiaryEntry>();

        // 状态追踪
        private int lastLetterDay = -1;       // 上次检查/写信的 GenDate.DaysPassed
        private int lastDiaryQuadrum = -1;    // 上次写日记的季度序号（DaysPassed/15）
        private const int DiariesCap = 40;
        private const int LettersCap = 60;

        private void ExposeCorrespondence()
        {
            Scribe_Collections.Look(ref letters, "letters", LookMode.Deep);
            Scribe_Collections.Look(ref diaries, "diaries", LookMode.Deep);
            Scribe_Values.Look(ref lastLetterDay, "lastLetterDay", -1);
            Scribe_Values.Look(ref lastDiaryQuadrum, "lastDiaryQuadrum", -1);
            if (letters == null) letters = new List<Letter>();
            if (diaries == null) diaries = new List<DiaryEntry>();
        }

        // ===================== 功能1：远征时写信 =====================

        // %6000 调度：每天检查一次。主角在商队且不在 colony 地图时，companion 留营写信。
        private void AutoWriteLetterCheck()
        {
            if (Current.Game == null || Find.TickManager == null) return;
            Pawn protagonist = GetProtagonist();
            Pawn companion = GetCompanion();
            if (protagonist == null || companion == null) return;

            int today = GenDate.DaysPassed;
            if (today == lastLetterDay) return;   // 一天只写一封
            lastLetterDay = today;

            // 主角在商队且地图外
            bool protagonistOnCaravan = protagonist.IsCaravanMember() || protagonist.GetCaravan() != null;
            if (!protagonistOnCaravan) return;

            // companion 不在同一 caravan（留在殖民地）
            Caravan pc = protagonist.GetCaravan();
            bool companionWithProtagonist = companion.IsCaravanMember()
                && companion.GetCaravan() != null && pc != null && companion.GetCaravan() == pc;
            if (companionWithProtagonist) return;

            GenerateLetter(companion, protagonist);
        }

        private void GenerateLetter(Pawn companion, Pawn protagonist)
        {
            int tick = Find.TickManager.TicksGame;
            string weather = CurrentWeatherText();
            float aff = GetAffection(companion);
            string recent = BuildRecentMemorySnippet(3);

            string prompt = "[写信任务] 现在主角（" + protagonist.LabelShort +
                "）带着商队离开了殖民地，你（" + companion.LabelShort + "）留守在营地。\n" +
                "请以你的口吻写一封 80~150 字的信给他：\n" +
                "- 表达一点思念（不要肉麻过头）\n" +
                "- 说说 colony 的近况（天气：" + weather + "）\n" +
                "- 末尾一句叮嘱\n" +
                "要求：只输出信件正文，不要标题、不要解释、不要引号。当前好感：" + Mathf.RoundToInt(aff) + "/100。\n" +
                (string.IsNullOrEmpty(recent) ? "" : "最近发生的事：\n" + recent);

            try
            {
                CompanionBrain.AskAsync(prompt, delegate (string content)
                {
                    string body = CleanModelText(content);
                    if (string.IsNullOrEmpty(body)) body = LocalLetterTemplate();
                    EnqueueLetter(body, tick);
                },
                delegate (string err)
                {
                    EnqueueLetter(LocalLetterTemplate(), tick);
                }, false, true, false);
            }
            catch
            {
                EnqueueLetter(LocalLetterTemplate(), tick);
            }
        }

        // 后台线程回调里只入队，主线程 Tick 落地，避免 Scribe/集合跨线程问题。
        private readonly object corrLock = new object();
        private readonly List<Letter> pendingLetters = new List<Letter>();
        private readonly List<DiaryEntry> pendingDiaries = new List<DiaryEntry>();
        // 是否有新日记需要落地成地图上的书物品（只由主线程 Flush 消费）。
        private bool pendingDiaryBookRefresh = false;

        private void EnqueueLetter(string text, int tick)
        {
            lock (corrLock) { pendingLetters.Add(new Letter(text, tick)); }
        }

        private void EnqueueDiary(string text, int tick, int quadrum)
        {
            lock (corrLock)
            {
                pendingDiaries.Add(new DiaryEntry(text, tick, quadrum));
                pendingDiaryBookRefresh = true;   // 标记：主线程 Flush 时同步日记书物品
            }
        }

        // 每 tick 由主类调用，落地异步生成的结果。
        private void FlushCorrespondenceQueues()
        {
            lock (corrLock)
            {
                if (pendingLetters.Count > 0)
                {
                    letters.AddRange(pendingLetters);
                    pendingLetters.Clear();
                    while (letters.Count > LettersCap) letters.RemoveAt(0);
                    AddEvent("我写了一封信，收进了营地日志。", 2);
                }
                if (pendingDiaries.Count > 0)
                {
                    diaries.AddRange(pendingDiaries);
                    pendingDiaries.Clear();
                    while (diaries.Count > DiariesCap) diaries.RemoveAt(0);
                }
            }
            // 书物品的生成/更新必须在主线程（此处即主线程 Tick 调用）。
            if (pendingDiaryBookRefresh)
            {
                pendingDiaryBookRefresh = false;
                SyncDiaryBookItem();
            }
        }

        // 把当前全部日记文本同步到地图上的一本日记书物品：
        //  - 已存在（她持有或地图上）就原地更新正文；
        //  - 不存在就新建一本，塞进她的背包（ThingOwner），失败则掉在她脚下。
        // 全程主线程执行，保证 Thing 操作安全。
        private void SyncDiaryBookItem()
        {
            if (Current.Game == null) return;
            Pawn companion = GetCompanion();
            if (companion == null || companion.Map == null || !companion.Spawned) return;

            string body = GetDiaryText(DiariesCap);
            if (string.IsNullOrEmpty(body)) return;
            string authorName = companion.LabelShort;

            DiaryBook book = FindDiaryBookOnPawn(companion) ?? FindDiaryBookInMap(companion.Map);
            bool created = false;
            if (book == null)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RimCompanion_Diary");
                if (def == null) return;
                book = ThingMaker.MakeThing(def) as DiaryBook;
                if (book == null) return;
                created = true;
            }

            CompDiaryBook comp = book.TryGetComp<CompDiaryBook>();
            if (comp != null)
            {
                comp.diaryText = body;
                comp.authorName = authorName;
                comp.quadrum = lastDiaryQuadrum;
                comp.hasText = true;
            }
            book.SetDiaryContent(authorName + "的日记", body);

            if (created)
            {
                if (!TryGiveToCompanion(companion, book))
                {
                    // 背包塞不进就在她身边地上生成。
                    GenSpawn.Spawn(book, companion.Position, companion.Map);
                }
            }
        }

        private DiaryBook FindDiaryBookOnPawn(Pawn pawn)
        {
            if (pawn.inventory != null && pawn.inventory.innerContainer != null)
            {
                foreach (Thing t in pawn.inventory.innerContainer)
                {
                    if (t is DiaryBook db) return db;
                }
            }
            return null;
        }

        private DiaryBook FindDiaryBookInMap(Map map)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RimCompanion_Diary");
            if (def == null || map == null) return null;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            if (things != null)
            {
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is DiaryBook db) return db;
                }
            }
            return null;
        }

        private bool TryGiveToCompanion(Pawn pawn, Thing thing)
        {
            if (pawn.inventory == null || pawn.inventory.innerContainer == null) return false;
            try
            {
                if (pawn.inventory.innerContainer.TryAdd(thing))
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        // 主角归来检测：主角从 caravan 回到地图，且有未读信 → 提示并标记已读。
        private void AutoReadLettersOnReturn()
        {
            Pawn protagonist = GetProtagonist();
            if (protagonist == null) return;
            bool backOnMap = protagonist.Spawned && protagonist.Map != null && !protagonist.IsCaravanMember() && protagonist.GetCaravan() == null;
            if (!backOnMap) return;

            int unread = 0;
            for (int i = 0; i < letters.Count; i++) if (letters[i] != null && !letters[i].read) unread++;
            if (unread <= 0) return;

            Pawn companion = GetCompanion();
            string who = companion != null ? companion.LabelShort : "我";
            string msg = who + "我写了几封信给你，都收在营地日志里了，回来记得看。";

            try
            {
                Find.LetterStack.ReceiveLetter(
                    "信件",
                    msg + "\n\n" + GetLettersText(),
                    LetterDefOf.NeutralEvent, null, null, null, null, null);
            }
            catch
            {
                AddChat(msg);
            }
            for (int i = 0; i < letters.Count; i++) if (letters[i] != null) letters[i].read = true;
            AddEvent("主角归来，读了 " + unread + " 封信。", 2);
        }

        public string GetLettersText()
        {
            StringBuilder sb = new StringBuilder();
            if (letters == null || letters.Count == 0) return "（还没有收到信件）";
            for (int i = 0; i < letters.Count; i++)
            {
                Letter l = letters[i];
                if (l == null) continue;
                sb.Append("—— 第 ").Append(i + 1).Append(" 封");
                if (!l.read) sb.Append("（未读）");
                sb.AppendLine(" ——");
                sb.AppendLine(l.text);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // 兜底模板池
        private static readonly string[] LocalLetterTemplates = new string[]
        {
            "你走了以后，营地安静得有点不习惯。天{天气}，我把该忙的都忙完了，就坐在门口发呆。你在外面别逞强，吃饭按时，遇到不对劲就早点回来。",
            "今天又是{天气}。殖民地这边一切照旧，我按你说的把活儿都盯着呢。就是……有点想你。路上当心，别让我一个人守着空营地太久。",
            "写信的时候外头{天气}，忽然就想起你临走前那句“很快就回”。我不催你，就是提醒一声：水壶别忘带，夜里冷，多添件衣服。",
            "商队走这么些天，我把营地的账都理了一遍，没出岔子。你在外头见识多，回来讲给我听。就一句，平安比什么都强。",
        };

        private string LocalLetterTemplate()
        {
            string t = LocalLetterTemplates[Rand.Range(0, LocalLetterTemplates.Length)];
            return t.Replace("{天气}", CurrentWeatherText());
        }

        private string CurrentWeatherText()
        {
            try
            {
                Map map = Find.CurrentMap;
                if (map != null && map.weatherManager != null && map.weatherManager.curWeather != null)
                    return map.weatherManager.curWeather.label;
            }
            catch { }
            return "晴";
        }

        // ===================== 功能2：季度日记 =====================

        // 每天检查一次：GenDate.DaysPassed/15 满一个新季度就写一篇。
        private void AutoDiaryCheck()
        {
            if (Current.Game == null || Find.TickManager == null) return;
            int today = GenDate.DaysPassed;
            int quadrumIndex = today / 15;         // 第几个 15 天块
            if (quadrumIndex == lastDiaryQuadrum) return;
            if (today < 15) { lastDiaryQuadrum = quadrumIndex; return; }  // 第一个季度满 15 天才写
            lastDiaryQuadrum = quadrumIndex;
            GenerateDiary();
        }

        private void GenerateDiary()
        {
            int tick = Find.TickManager.TicksGame;
            int quadrum = GenDate.DaysPassed / 15;
            float aff = 0f;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion != null) aff = GetAffection(companion);

            // 关系等级：好感→bond 映射（与 Bond.cs AffectionToBond 一致）
            int bond = AffectionToBond(aff);

            StringBuilder sb = new StringBuilder();
            sb.Append("【第 ").Append(quadrum + 1).Append(" 季度】");
            sb.AppendLine();
            sb.Append("关系：好感 ").Append(Mathf.RoundToInt(aff)).Append("/100，羁绊 ").Append(bond).Append("/5。");
            sb.AppendLine();

            string events = BuildRecentMemorySnippet(4);
            if (!string.IsNullOrEmpty(events))
            {
                sb.AppendLine("这段日子发生的事：");
                sb.Append(events);
                sb.AppendLine();
            }

            sb.Append("心声：").AppendLine(PickHeartLine(bond));

            string localText = sb.ToString().TrimEnd();

            // 纯本地拼装保稳定；模型润色可选，失败则用本地。
            bool tryPolish = RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode;
            if (!tryPolish)
            {
                EnqueueDiary(localText, tick, quadrum);
                return;
            }
            string prompt = "[季度日记整理] 把下面这篇季度记录润色得更像一句情感真挚的日记，保持事实与数字不变，" +
                "总长不超过 200 字，只输出正文：\n" + localText;
            try
            {
                CompanionBrain.AskAsync(prompt, delegate (string content)
                {
                    string polished = CleanModelText(content);
                    EnqueueDiary(string.IsNullOrEmpty(polished) ? localText : polished, tick, quadrum);
                },
                delegate (string err) { EnqueueDiary(localText, tick, quadrum); }, false, true, false);
            }
            catch
            {
                EnqueueDiary(localText, tick, quadrum);
            }
        }

        private static string PickHeartLine(int bond)
        {
            if (bond >= 5) return "有你在的日子，连破殖民地都像家。";
            if (bond >= 3) return "日子一天天过，我大概比想象中更离不开你了。";
            if (bond >= 1) return "希望下一个季度，也还能这样待在你身边。";
            return "搬来还没多久，慢慢来吧，我陪你。";
        }

        public string GetDiaryText(int count)
        {
            StringBuilder sb = new StringBuilder();
            if (diaries == null || diaries.Count == 0) return "（还没有日记）";
            int start = diaries.Count - count;
            if (start < 0) start = 0;
            for (int i = start; i < diaries.Count; i++)
            {
                if (diaries[i] == null) continue;
                sb.AppendLine(diaries[i].text);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // ===================== 公共辅助 =====================

        // 从近期记忆提取 3~5 条，拼成「- 文本」行。
        private string BuildRecentMemorySnippet(int n)
        {
            if (memMid == null || memMid.Count == 0) return "";
            List<MemEntry> sorted = new List<MemEntry>();
            for (int i = 0; i < memMid.Count; i++) if (memMid[i] != null) sorted.Add(memMid[i]);
            sorted.Sort(delegate (MemEntry a, MemEntry b) { return b.tick.CompareTo(a.tick); });
            StringBuilder sb = new StringBuilder();
            int c = 0;
            for (int i = 0; i < sorted.Count && c < n; i++)
            {
                sb.Append("- ").AppendLine(sorted[i].text);
                c++;
            }
            return sb.ToString().TrimEnd();
        }

        private static string CleanModelText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            if (s.StartsWith("```"))
            {
                int nl = s.IndexOf('\n');
                if (nl >= 0) s = s.Substring(nl + 1);
                if (s.EndsWith("```")) s = s.Substring(0, s.Length - 3);
            }
            s = s.Trim().Trim('"', '“', '”');
            return s.Trim();
        }
    }
}
