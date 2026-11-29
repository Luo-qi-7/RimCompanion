using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        public bool ExecuteDevTool(BrainAction a, Pawn companion)
        {
            if (a == null) return false;
            Pawn target = GetProtagonist() ?? companion;
            switch (a.tool)
            {
                case "dev_heal":
                    return DevHeal(target);
                case "dev_restore":
                    if (target == null) return false;
                    DevHeal(target);
                    DevSetNeed(target, "food", 1f);
                    DevSetNeed(target, "rest", 1f);
                    DevSetNeed(target, "joy", 1f);
                    DevSetNeed(target, "comfort", 1f);
                    if (target.needs != null && target.needs.mood != null) target.needs.mood.CurLevelPercentage = 1f;
                    ShowBubble(target, "状态全恢复了。");
                    return true;
                case "dev_kill":
                    return DevKill(a.target);
                case "dev_spawn":
                    return DevSpawn(a.target, a.amount <= 0f ? 1 : (int)a.amount);
                case "dev_set_skill":
                    return DevSetSkill(target, a.target, (int)a.amount);
                case "dev_max_skills":
                    return DevMaxSkills(target);
                case "dev_teleport":
                    return DevTeleport(target, a.x, a.z);
                case "dev_research_all":
                    return DevResearchAll();
                case "dev_weather_clear":
                    if (Find.CurrentMap == null) return false;
                    Find.CurrentMap.weatherManager.TransitionTo(WeatherDef.Named("Clear"));
                    ShowBubble(companion, "天气我调晴了。");
                    return true;
                case "dev_mode":
                    Prefs.DevMode = true;
                    ShowBubble(companion, "开发者模式已打开。");
                    return true;
                default:
                    return false;
            }
        }

        private bool DevHeal(Pawn pawn)
        {
            if (pawn == null || pawn.health == null) return false;
            List<Hediff> bad = new List<Hediff>();
            foreach (Hediff h in pawn.health.hediffSet.hediffs)
                if (h != null && h.def != null && h.def.isBad) bad.Add(h);
            foreach (Hediff h in bad) pawn.health.RemoveHediff(h);
            ShowBubble(pawn, "伤口和病痛都清掉了。");
            return true;
        }

        private void DevSetNeed(Pawn pawn, string needName, float value)
        {
            if (pawn == null || pawn.needs == null) return;
            switch (needName)
            {
                case "food":
                    if (pawn.needs.food != null) pawn.needs.food.CurLevelPercentage = value;
                    break;
                case "rest":
                    if (pawn.needs.rest != null) pawn.needs.rest.CurLevelPercentage = value;
                    break;
                case "joy":
                    if (pawn.needs.joy != null) pawn.needs.joy.CurLevelPercentage = value;
                    break;
                case "comfort":
                    if (pawn.needs.comfort != null) pawn.needs.comfort.CurLevelPercentage = value;
                    break;
            }
        }

        private bool DevMaxSkills(Pawn pawn)
        {
            if (pawn == null || pawn.skills == null) return false;
            foreach (SkillRecord skill in pawn.skills.skills)
                if (skill != null && skill.def != null) skill.Level = 20;
            ShowBubble(pawn, "技能全满了。");
            return true;
        }

        private bool DevSetSkill(Pawn pawn, string skillName, int level)
        {
            if (pawn == null || pawn.skills == null || string.IsNullOrEmpty(skillName)) return false;
            SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(skillName);
            if (def == null) def = DefDatabase<SkillDef>.AllDefs.FirstOrDefault(d => d != null && d.label == skillName);
            if (def == null) return false;
            SkillRecord skill = pawn.skills.GetSkill(def);
            if (skill == null) return false;
            skill.Level = Mathf.Clamp(level, 0, 20);
            ShowBubble(pawn, "技能调好了：" + def.label + " " + skill.Level + "。");
            return true;
        }

        private bool DevKill(string targetName)
        {
            if (Find.CurrentMap == null) return false;
            Pawn victim = null;
            if (!string.IsNullOrEmpty(targetName))
                victim = Find.CurrentMap.mapPawns.AllPawns.FirstOrDefault(p => p != null && p.LabelShort == targetName);
            if (victim == null)
                victim = Find.CurrentMap.mapPawns.AllPawns
                    .Where(p => p != null && p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer))
                    .OrderBy(p => p.Position.DistanceToSquared(GetCompanion()?.Position ?? IntVec3.Invalid))
                    .FirstOrDefault();
            if (victim == null) return false;
            victim.Kill(null);
            ShowBubble(GetCompanion(), "解决掉了：" + victim.LabelShort + "。");
            return true;
        }

        private bool DevSpawn(string defName, int count)
        {
            if (Find.CurrentMap == null || string.IsNullOrEmpty(defName)) return false;
            string key = defName.Trim().ToLowerInvariant();
            if (key == "钢铁" || key == "钢") defName = "Steel";
            else if (key == "木头" || key == "木材") defName = "WoodLog";
            else if (key == "白银" || key == "银") defName = "Silver";
            else if (key == "黄金" || key == "金") defName = "Gold";
            else if (key == "药品" || key == "药") defName = "MedicineIndustrial";
            else if (key == "食物" || key == "饭") defName = "MealSimple";
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) def = DefDatabase<ThingDef>.AllDefs.FirstOrDefault(d => d != null && d.label == defName);
            if (def == null) return false;
            IntVec3 cell = GetCompanion()?.Position ?? Find.CurrentMap.Center;
            for (int i = 0; i < Mathf.Clamp(count, 1, 500); i++)
            {
                Thing thing = ThingMaker.MakeThing(def, null);
                if (thing == null) break;
                GenSpawn.Spawn(thing, CellFinder.RandomClosewalkCellNear(cell, Find.CurrentMap, 5), Find.CurrentMap);
            }
            ShowBubble(GetCompanion(), "生成好了：" + def.label + " ×" + count + "。");
            return true;
        }

        private bool DevTeleport(Pawn pawn, int x, int z)
        {
            if (pawn == null || Find.CurrentMap == null) return false;
            IntVec3 cell = new IntVec3(x, 0, z);
            if (!cell.InBounds(Find.CurrentMap)) return false;
            pawn.Position = cell;
            pawn.Notify_Teleported();
            ShowBubble(pawn, "到了。");
            return true;
        }

        private bool DevResearchAll()
        {
            ResearchManager manager = Find.ResearchManager;
            if (manager == null) return false;
            List<ResearchProjectDef> projects = DefDatabase<ResearchProjectDef>.AllDefs
                .Where(p => p != null && !p.IsFinished).ToList();
            foreach (ResearchProjectDef project in projects)
                manager.FinishProject(project, false, null, false);
            ShowBubble(GetCompanion(), "能研究的都研究完了。");
            return true;
        }
    }
}
