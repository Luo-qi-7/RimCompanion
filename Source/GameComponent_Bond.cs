using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        // 羁绊：由好感度换算成 0-5 级；绑定时记 bindTick，解除清空。
        public int bondLevel = 0;
        public int bindTick = 0;
        public HashSet<string> firedBondMilestones = new HashSet<string>();
        private int lastSharedTick = 0;
        private int lastBondLineTick = 0;

        private void ExposeBond()
        {
            Scribe_Values.Look(ref bondLevel, "bondLevel", 0);
            Scribe_Values.Look(ref bindTick, "bindTick", 0);
            Scribe_Collections.Look(ref firedBondMilestones, "firedBondMilestones", LookMode.Value);
            if (firedBondMilestones == null) firedBondMilestones = new HashSet<string>();
        }

        private void ClearBond()
        {
            bondLevel = 0;
            bindTick = 0;
            if (firedBondMilestones != null) firedBondMilestones.Clear();
            lastSharedTick = 0;
            lastBondLineTick = 0;
        }

        private static int AffectionToBond(float affection)
        {
            if (affection < 60f) return 0;
            if (affection < 70f) return 1;
            if (affection < 80f) return 2;
            if (affection < 90f) return 3;
            if (affection < 98f) return 4;
            return 5;
        }

        private static readonly string[] BondLevelUpLines = new string[]
        {
            "不知道从什么时候起，我越来越离不开你了。",
            "我们之间，好像不只是搭伙过日子了。",
            "有你在，这个破殖民地也没那么难熬了。",
            "我大概……比我自己以为的还要在乎你。",
            "你要一直在我身边啊，说好了。"
        };

        // 每 300 tick 块里调用：更新羁绊等级 + 纪念日 + 日常共同经历。
        private void AutoBondCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null || RimCompanionMod.Settings == null) return;
            if (!RimCompanionMod.Settings.autoMode) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null || companion.Dead || protagonist.Dead) return;
            if (!IsAIControlled(companion) || !companion.Spawned) return;

            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;

            // 1. 羁绊等级
            int level = AffectionToBond(GetAffection(companion));
            if (level > bondLevel)
            {
                bondLevel = level;
                string line = BondLevelUpLines[Mathf.Clamp(level - 1, 0, BondLevelUpLines.Length - 1)];
                ShowBubble(companion, line);
                AddChat(companion.LabelShort + "：" + line);
                AddEvent("和主角的羁绊升到了" + bondLevel + "级", 4);
                AddMoodMemoryForHours(companion, 3f, 24f, "羁绊加深");
            }
            else if (level < bondLevel)
            {
                // 好感掉下来也允许回落，但不触发台词。
                bondLevel = level;
            }

            // 2. 纪念日（按游戏天数从 bindTick 起算）
            if (bindTick > 0 && tick >= bindTick)
            {
                int days = (tick - bindTick) / 60000;
                CheckAnniversary(companion, days, "day1", 1, "绑定第一天",
                    new string[] { "今天是绑定后的第一天，我会好好跟着你的。", "往后的日子，请多指教啦，老大。", "第一天，有点小紧张，也有点期待。" });
                CheckAnniversary(companion, days, "day5", 5, "绑定第五天",
                    new string[] { "不知不觉五天了，感觉像过了好久，又好像才刚开始。", "五天了欸，我们配合越来越默契了。", "第五天，记一下，这是我们的小日子。" });
                CheckAnniversary(companion, days, "day15", 15, "绑定半个月",
                    new string[] { "半个月了。这段时间，谢谢你一直没把我当外人。", "十五天，够我记住你所有的习惯了。", "半个月的相处，我已经很习惯有你了。" });
                CheckAnniversary(companion, days, "day60", 60, "绑定一整个季度",
                    new string[] { "整整一个季度了，从第一天到现在，我都在。", "一季过去了，这个家越来越像我该待的地方。", "六十天，说短不短，说长不长，还好你一直在。" });
            }

            // 3. 日常共同经历：同图近距、主角未倒地，每 20000 tick 最多一次
            if (companion.Map == protagonist.Map && !protagonist.Downed &&
                companion.Position.DistanceTo(protagonist.Position) <= 10f &&
                tick - lastSharedTick >= 20000 && dangerLow())
            {
                lastSharedTick = tick;
                string shared = PickSharedMoment(companion, protagonist);
                if (!string.IsNullOrEmpty(shared))
                {
                    ShowBubble(companion, shared);
                    AddEvent(shared, 2);
                    AddAffection(companion, 0.3f);
                }
            }
        }

        private bool dangerLow()
        {
            if (Find.CurrentMap == null || Find.CurrentMap.dangerWatcher == null) return true;
            return (int)Find.CurrentMap.dangerWatcher.DangerRating < 2;
        }

        private void CheckAnniversary(Pawn companion, int days, string key, int targetDay, string label, string[] lines)
        {
            if (days < targetDay) return;
            string milestoneKey = "bond_" + key;
            if (firedBondMilestones.Contains(milestoneKey)) return;
            firedBondMilestones.Add(milestoneKey);
            string line = lines[Rand.Range(0, lines.Length)];
            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);
            AddEvent(label + "：" + line, 5);
            AddMoodMemoryForHours(companion, 3f, 24f, label);
        }

        // 根据主角当前在干什么挑一句“共同经历”。
        private string PickSharedMoment(Pawn companion, Pawn protagonist)
        {
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            float hour = GenLocalDate.HourFloat(protagonist.Map);
            bool night = hour < 6f || hour >= 20f;
            JobDef job = protagonist.CurJobDef;
            if (job == JobDefOf.Ingest)
                return P(new string[] { "跟你一起吃，饭都香一点。", "吃饭都不忘了叫上你，嘿嘿。" });
            if (job == JobDefOf.LayDown || job == JobDefOf.Wait_Asleep || job == JobDefOf.Wait_Downed)
                return P(new string[] { "你睡着的样子还挺乖的，我不吵你。", "睡吧，我帮你看着。" });
            if (job != null && !IsIdleJob(job))
                return P(new string[] { "你在忙，我也在旁边搭把手。", "有你一起干活，都不觉得累了。" });
            if (night)
                return P(new string[] { "今晚的星星真亮，你看到了吗？", "夜里挺凉的，挨着你暖一点。" });
            return CompanionLines.Pick("idle_together");
        }

        private string P(string[] lines)
        {
            if (lines == null || lines.Length == 0) return "";
            return lines[Rand.Range(0, lines.Length)];
        }
    }
}
