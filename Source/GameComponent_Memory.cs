using System;
using System.Collections.Generic;
using System.Text;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        // 中期记忆：一条事件（tick + 文本 + 权重 1-5）
        public class MemEntry : IExposable
        {
            public int tick;
            public string text;
            public int weight = 1;

            public MemEntry() { }

            public MemEntry(int tick, string text, int weight)
            {
                this.tick = tick;
                this.text = text;
                this.weight = weight;
            }

            public void ExposeData()
            {
                Scribe_Values.Look(ref tick, "tick", 0);
                Scribe_Values.Look(ref text, "text", "");
                Scribe_Values.Look(ref weight, "weight", 1);
            }
        }

        public List<MemEntry> memMid = new List<MemEntry>();
        public List<MemEntry> memLong = new List<MemEntry>();
        private int lastCompactDay = -1;

        private const int MemMidCap = 60;
        private const int MemLongCap = 30;
        private const int MemLongKeepDays = 15; // 中期事件超过这么多天且权重>=3才升格

        // 向后兼容：老存档没有这些字段时 ExposeData 用默认值初始化（Scribe 默认 null 时这里兜底）。
        private void ExposeMemory()
        {
            Scribe_Collections.Look(ref memMid, "memMid", LookMode.Deep);
            Scribe_Collections.Look(ref memLong, "memLong", LookMode.Deep);
            Scribe_Values.Look(ref lastCompactDay, "lastCompactDay", -1);
            if (memMid == null) memMid = new List<MemEntry>();
            if (memLong == null) memLong = new List<MemEntry>();
        }

        // 记一条“事件”（进中期；权重>=4 同时进长期）。情绪/绑定/纪念等走这里。
        public void AddEvent(string text, int weight)
        {
            if (string.IsNullOrEmpty(text)) return;
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (weight < 1) weight = 1;
            if (weight > 5) weight = 5;
            if (memMid == null) memMid = new List<MemEntry>();
            memMid.Add(new MemEntry(tick, text, weight));
            while (memMid.Count > MemMidCap) TrimLowest(memMid);
            if (weight >= 4) AddLongTerm(text, weight);
        }

        private void AddLongTerm(string text, int weight)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (memLong == null) memLong = new List<MemEntry>();
            // 去重：同一句不再重复进长期
            for (int i = 0; i < memLong.Count; i++)
            {
                if (memLong[i] != null && memLong[i].text == text) return;
            }
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            memLong.Add(new MemEntry(tick, text, weight));
            while (memLong.Count > MemLongCap) TrimLowest(memLong);
        }

        // 丢掉权重最低且最旧的一条（权重优先，权重相同丢最旧）
        private static void TrimLowest(List<MemEntry> list)
        {
            if (list == null || list.Count == 0) return;
            int worst = 0;
            for (int i = 1; i < list.Count; i++)
            {
                MemEntry a = list[i];
                MemEntry b = list[worst];
                if (a == null) { worst = i; continue; }
                if (b == null) continue;
                if (a.weight < b.weight || (a.weight == b.weight && a.tick < b.tick)) worst = i;
            }
            list.RemoveAt(worst);
        }

        // 每天整理一次：中期里超过 MemLongKeepDays 天且权重>=3 的升格进长期。
        private void CompactMemoriesIfNeeded()
        {
            if (Find.TickManager == null) return;
            int tick = Find.TickManager.TicksGame;
            int day = tick / 60000;
            if (day == lastCompactDay) return;
            lastCompactDay = day;
            if (memMid == null || memLong == null) return;
            int cutoffTick = tick - MemLongKeepDays * 60000;
            List<MemEntry> promote = null;
            for (int i = memMid.Count - 1; i >= 0; i--)
            {
                MemEntry e = memMid[i];
                if (e == null) { memMid.RemoveAt(i); continue; }
                if (e.weight >= 3 && e.tick <= cutoffTick && e.tick > 0)
                {
                    if (promote == null) promote = new List<MemEntry>();
                    promote.Add(e);
                    memMid.RemoveAt(i);
                }
            }
            if (promote != null)
            {
                for (int i = 0; i < promote.Count; i++) AddLongTerm(promote[i].text, promote[i].weight);
            }
        }

        // 给 prompt 用：返回“长期记忆”与“近期事件”两段文字（已截断）。
        public string BuildLayeredMemoryText(bool chatMode)
        {
            StringBuilder sb = new StringBuilder();
            string longText = TopMemText(memLong, chatMode ? 3 : 5, 300);
            if (!string.IsNullOrEmpty(longText))
            {
                sb.AppendLine("长期记忆：");
                sb.AppendLine(longText);
            }
            if (!chatMode)
            {
                string midText = TopMemText(memMid, 5, 300);
                if (!string.IsNullOrEmpty(midText))
                {
                    sb.AppendLine("近期事件：");
                    sb.AppendLine(midText);
                }
            }
            return sb.ToString();
        }

        // 按权重降序、再按新→旧排序，取前 n 条，拼成“- 文本”行，总长不超过 maxChars。
        private static string TopMemText(List<MemEntry> list, int n, int maxChars)
        {
            if (list == null || list.Count == 0) return "";
            List<MemEntry> sorted = new List<MemEntry>();
            for (int i = 0; i < list.Count; i++) if (list[i] != null) sorted.Add(list[i]);
            sorted.Sort(delegate (MemEntry a, MemEntry b)
            {
                if (a.weight != b.weight) return b.weight.CompareTo(a.weight);
                return b.tick.CompareTo(a.tick);
            });
            StringBuilder sb = new StringBuilder();
            int count = 0;
            for (int i = 0; i < sorted.Count && count < n; i++)
            {
                string line = "- " + sorted[i].text + "\n";
                if (sb.Length + line.Length > maxChars) break;
                sb.Append(line);
                count++;
            }
            return sb.ToString();
        }

        private void ClearLayeredMemory()
        {
            if (memMid != null) memMid.Clear();
            if (memLong != null) memLong.Clear();
            lastCompactDay = -1;
        }
    }
}
