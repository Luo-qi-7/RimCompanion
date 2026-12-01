using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private int lastAssistTick = 0;
        private int lastLearnTick = 0;
        private int lastTendHelpTick = 0;
        private int lastHaulHelpTick = 0;

        // 每 120 tick 调用，整体冷却。
        private void AutoAssistCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null || RimCompanionMod.Settings == null) return;
            if (!RimCompanionMod.Settings.autoMode) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null) return;
            if (companion.Dead || companion.Downed || !companion.Spawned || companion.jobs == null) return;
            if (protagonist.Dead || !protagonist.Spawned) return;
            if (!IsAIControlled(companion) || companion.InMentalState || companion.Drafted) return;
            if (companion.Map != protagonist.Map) return;
            if (!dangerLow()) return;
            if (protagonist.Drafted) return; // 主角在战斗/被征召时不打扰

            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastAssistTick < 2500) return;

            float dist = companion.Position.DistanceTo(protagonist.Position);

            // 优先级：治疗 > 工作协助/搬运 > 观察学习
            if (TryHelpTend(companion, protagonist, tick, dist)) { lastAssistTick = tick; return; }
            if (TryHelpWork(companion, protagonist, tick, dist)) { lastAssistTick = tick; return; }
            if (TryObserveLearn(companion, protagonist, tick, dist)) { lastAssistTick = tick; return; }
        }

        // 治疗：主角有伤口需要治疗、未倒地 → 过去包扎
        private bool TryHelpTend(Pawn companion, Pawn protagonist, int tick, float dist)
        {
            if (tick - lastTendHelpTick < 6000) return false;
            if (protagonist.Downed) return false; // 倒地交给 AutoRescueCheck
            if (protagonist.health == null || !protagonist.health.HasHediffsNeedingTend()) return false;
            if (dist > 20f) return false;
            if (!companion.CanReach(protagonist, PathEndMode.ClosestTouch, Danger.Some)) return false;
            lastTendHelpTick = tick;
            Thing medicine = HealthAIUtility.FindBestMedicine(companion, protagonist);
            Job tend = medicine != null
                ? JobMaker.MakeJob(JobDefOf.TendPatient, protagonist, medicine)
                : JobMaker.MakeJob(JobDefOf.TendPatient, protagonist);
            tend.count = 1;
            if (!companion.jobs.TryTakeOrderedJob(tend, JobTag.Misc, false)) return false;
            ShowBubble(companion, CompanionLines.Pick("colonist_down"));
            AddEvent("给主角包扎伤口", 2);
            AddAffection(companion, 0.5f);
            return true;
        }

        // 工作协助 / 分担搬运：主角在建造、或负重高时，帮搬一次东西（不花材料、不拍蓝图）
        private bool TryHelpWork(Pawn companion, Pawn protagonist, int tick, float dist)
        {
            if (tick - lastHaulHelpTick < 8000) return false;
            if (dist > 18f) return false;
            if (companion.CurJob != null && !IsIdleJob(companion.CurJobDef)) return false;

            bool building = protagonist.CurJob != null && protagonist.CurJob.workGiverDef != null
                && protagonist.CurJob.workGiverDef.workType == WorkTypeDefOf.Construction;
            bool overloaded = false;
            try { overloaded = protagonist.carryTracker != null && protagonist.carryTracker.CarriedThing != null; } catch { }
            if (!building && !overloaded) return false;

            lastHaulHelpTick = tick;
            if (TryHaulNearest(companion))
            {
                ShowBubble(companion, building ? "我帮你把材料递过去。" : "东西我来拿，你别累着。");
                AddEvent(building ? "帮主角递建造材料" : "替主角分担搬运", 2);
                AddAffection(companion, 0.5f);
                return true;
            }
            return false;
        }

        // 观察学习：主角在干工作类 job、助手在旁边看着，给助手加经验
        private bool TryObserveLearn(Pawn companion, Pawn protagonist, int tick, float dist)
        {
            if (tick - lastLearnTick < 15000) return false;
            if (dist > 6f) return false;
            JobDef job = protagonist.CurJobDef;
            if (job == null || IsIdleJob(job)) return false;
            if (companion.CurJob != null && !IsIdleJob(companion.CurJobDef)) return false;
            SkillDef skill = SkillFromJob(job);
            if (skill == null) return false;
            SkillRecord rec = companion.skills == null ? null : companion.skills.GetSkill(skill);
            if (rec == null) return false;
            lastLearnTick = tick;
            try { rec.Learn(120f, true); } catch { }
            ShowBubble(companion, "我在旁边看你做" + skill.label + "，学着呢。");
            AddEvent("在旁边看主角做" + skill.label, 2);
            return true;
        }

        private static SkillDef SkillFromJob(JobDef job)
        {
            if (job == null) return null;
            if (job == JobDefOf.Repair)
                return SkillDefOf.Construction;
            if (job == JobDefOf.Harvest || job == JobDefOf.Sow || job == JobDefOf.CutPlant)
                return SkillDefOf.Plants;
            if (job == JobDefOf.Mine)
                return SkillDefOf.Mining;
            if (job == JobDefOf.HaulToCell || job == JobDefOf.HaulToContainer)
                return null; // 搬运不算技能
            if (job == JobDefOf.TendPatient)
                return SkillDefOf.Medicine;
            if (job == JobDefOf.DoBill)
                return SkillDefOf.Crafting;
            return null;
        }
    }
}
