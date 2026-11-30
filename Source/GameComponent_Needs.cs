using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private int nextNeedDecisionTick;
        private int lastMoodAlertTick;
        private int nextMentalTalkTick;

        private void AutoNeedsCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null || RimCompanionMod.Settings == null) return;
            if (!RimCompanionMod.Settings.autoMode) return;
            Pawn companion = GetCompanion();
            if (companion == null || companion.Dead || companion.Downed || !companion.Spawned || companion.jobs == null) return;
            if (!IsAIControlled(companion) || companion.InMentalState || companion.Drafted) return;

            int tick = Find.TickManager.TicksGame;
            if (tick < nextNeedDecisionTick) return;
            nextNeedDecisionTick = tick + 120;

            float rest = NeedPercent(companion, "rest");
            float food = NeedPercent(companion, "food");
            bool alreadyResting = companion.CurJobDef == JobDefOf.LayDown;
            bool alreadyEating = companion.CurJobDef == JobDefOf.Ingest;
            if (companion.CurJobDef == JobDefOf.TendPatient || companion.CurJobDef == JobDefOf.Rescue) return;
            if (IsPlayerCareJob(companion)) return;
            if (companion.CurJob != null && !IsIdleJob(companion.CurJobDef)) return;
            if (alreadyResting || alreadyEating) return;

            if (rest < 0.35f)
            {
                if (TryRest(companion)) return;
            }
            if (food < 0.30f)
            {
                if (TryEat(companion)) return;
            }

            if (TryEquipRangedWeapon(companion)) return;

            if (NeedPercent(companion, "mood") < 0.30f && tick - lastMoodAlertTick > 2500)
            {
                lastMoodAlertTick = tick;
                ShowBubble(companion, "我今天心情有点低落……你能陪我说说话吗？");
                return;
            }

            if (NeedPercent(companion, "comfort") < 0.30f && TryComfort(companion)) return;
            if (NeedPercent(companion, "joy") < 0.25f && TryRecreation(companion)) return;
        }

        private void AutoMentalStateTalk()
        {
            if (Current.Game == null) return;
            Pawn companion = GetCompanion();
            if (companion == null || companion.Dead || !companion.Spawned || !companion.InMentalState) return;
            int tick = Find.TickManager.TicksGame;
            if (tick < nextMentalTalkTick) return;
            nextMentalTalkTick = tick + 1800;

            MentalState state = companion.MentalState;
            string defName = state == null || state.def == null ? "" : state.def.defName;
            string reason = "心里那根弦断了";
            if (state != null)
            {
                if (state.causedByMood) reason = "心情压垮了我";
                else if (state.causedByDamage) reason = "疼得我受不了";
                else if (state.causedByPsycast) reason = "脑子里有声音";
                else if (state.causedByPawn != null) reason = "被" + state.causedByPawn.LabelShort + "逼的";
            }

            string line;
            if (defName.Contains("Berserk"))
                line = "别过来！我脑子里全是声音，谁靠近我我就打谁！";
            else if (defName.Contains("Wander"))
                line = "我不想听安排……我就想走，走到哪算哪。";
            else if (defName.Contains("Panic"))
                line = "都在看我……都在笑我……我要躲起来！";
            else
                line = "我撑不住了，真的撑不住了……" + reason + "。";

            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);
        }

        private static bool IsIdleJob(JobDef def)
        {
            if (def == null) return true;
            return def == JobDefOf.Wait || def == JobDefOf.Wait_Wander || def == JobDefOf.GotoWander || def == JobDefOf.Wait_Asleep;
        }

        private bool IsPlayerCareJob(Pawn pawn)
        {
            if (pawn == null || pawn.CurJob == null) return false;
            Pawn protagonist = GetProtagonist();
            if (protagonist == null) return false;
            JobDef def = pawn.CurJobDef;
            Thing targetA = pawn.CurJob.targetA.Thing;
            Thing targetB = pawn.CurJob.targetB.Thing;
            if (targetA == protagonist || targetB == protagonist) return true;
            if (def == JobDefOf.TendPatient || def == JobDefOf.Rescue)
            {
                // These jobs may briefly target medicine or a bed while the patient is in targetA/targetB.
                if (pawn.carryTracker != null && pawn.carryTracker.CarriedThing != null)
                    return true;
                if (targetA == protagonist || targetB == protagonist) return true;
            }
            return false;
        }

        private void InterruptCurrentJob(Pawn pawn)
        {
            if (pawn == null || pawn.jobs == null || pawn.CurJob == null) return;
            if (IsIdleJob(pawn.CurJobDef)) return;
            if (pawn.CurJobDef == JobDefOf.TendPatient || pawn.CurJobDef == JobDefOf.Rescue) return;
            if (IsPlayerCareJob(pawn)) return;
            try { pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false); }
            catch { }
        }

        private static float NeedPercent(Pawn pawn, string needName)
        {
            if (pawn == null || pawn.needs == null) return 1f;
            Need need = null;
            if (needName == "food") need = pawn.needs.food;
            else if (needName == "rest") need = pawn.needs.rest;
            else if (needName == "mood") need = pawn.needs.mood;
            else if (needName == "joy") need = pawn.needs.joy;
            else if (needName == "comfort") need = Traverse.Create(pawn.needs).Field("comfort").GetValue<Need>();
            return need == null ? 1f : need.CurLevelPercentage;
        }

        private bool TryRest(Pawn pawn)
        {
            Building_Bed bed = RestUtility.FindBedFor(pawn, pawn, false, false);
            if (bed == null) bed = RestUtility.FindBedFor(pawn, pawn, false, true);
            if (bed == null) return false;
            Job job = JobMaker.MakeJob(JobDefOf.LayDown, bed);
            if (!pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, false)) return false;
            ShowBubble(pawn, "有点累了，我先去躺一会儿。");
            return true;
        }

        private bool TryEat(Pawn pawn)
        {
            Thing food = null;
            ThingDef foodDef = null;
            bool found = FoodUtility.TryFindBestFoodSourceFor(
                pawn, pawn, false, out food, out foodDef,
                true, false, false, false, false, false, true, true, false, false, false,
                FoodPreferability.Undefined);

            if (found && food != null && ((food.def != null && food.def.IsDrug) || (foodDef != null && foodDef.IsDrug)))
            {
                // Hard rule: never consume drugs.
                food = null;
                foodDef = null;
                found = false;
            }
            if (found && food != null)
            {
                Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
                job.count = 1;
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, false))
                {
                    ShowBubble(pawn, "肚子饿了，我先吃点东西。");
                    return true;
                }
            }

            if (DesignateNearestPlant(pawn, false, DesignationDefOf.HarvestPlant))
            {
                ShowBubble(pawn, "吃的没了，我去采点浆果。");
                return true;
            }

            return TryHuntForFood(pawn);
        }

        private bool TryHaulNearest(Pawn pawn)
        {
            if (pawn.Map == null || pawn.carryTracker == null) return false;
            Thing best = null;
            float bestDist = float.MaxValue;
            foreach (Thing thing in pawn.Map.listerThings.AllThings)
            {
                if (thing == null || !thing.Spawned || thing.Destroyed || thing.def == null) continue;
                if (thing.def.category != ThingCategory.Item) continue;
                if (thing.def.IsDrug) continue;
                if (thing.IsForbidden(pawn) || !pawn.CanReserve(thing) || !pawn.CanReach(thing, PathEndMode.ClosestTouch, Danger.Some)) continue;
                float dist = thing.Position.DistanceTo(pawn.Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = thing;
                }
            }
            if (best == null) return false;
            IntVec3 storeCell;
            if (!StoreUtility.TryFindBestBetterStoreCellFor(best, pawn, pawn.Map, StoragePriority.Unstored, Faction.OfPlayer, out storeCell, true)) return false;
            Job job = JobMaker.MakeJob(JobDefOf.HaulToCell, best, storeCell);
            job.count = Math.Max(1, Math.Min(best.stackCount, pawn.carryTracker.MaxStackSpaceEver(best.def)));
            JobDef before = pawn.CurJobDef;
            TakeWorkJob(pawn, job);
            if (pawn.CurJobDef == before && pawn.CurJobDef != JobDefOf.HaulToCell) return false;
            ShowBubble(pawn, "先把这些东西收进仓库。");
            return true;
        }

        private bool TryComfort(Pawn pawn)
        {
            Building_Bed bed = RestUtility.FindBedFor(pawn, pawn, false, false);
            if (bed == null) return false;
            if (!pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobTag.Misc, false)) return false;
            ShowBubble(pawn, "这里不太舒服，我找个舒服点的地方待一会儿。");
            return true;
        }

        private bool TryRecreation(Pawn pawn)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Meditate);
            if (!pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, false)) return false;
            ShowBubble(pawn, "有点闷，我静一静换换心情。");
            return true;
        }

        private bool TryHuntForFood(Pawn pawn)
        {
            if (pawn.Map == null || pawn.equipment == null) return false;

            ThingWithComps current = pawn.equipment.Primary;
            bool hasRanged = current != null && current.def != null && current.def.IsRangedWeapon;
            if (!hasRanged && current == null && TryEquipRangedWeapon(pawn)) return true;

            Pawn prey = null;
            float bestDist = float.MaxValue;
            float hunterSize = pawn.RaceProps == null ? 1f : pawn.RaceProps.baseBodySize;
            foreach (Pawn animal in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (animal == null || animal.Dead || animal.Downed || animal == pawn) continue;
                if (animal.RaceProps == null || !animal.RaceProps.Animal) continue;
                if (animal.RaceProps.predator) continue;
                if (animal.Faction != null && !animal.HostileTo(Faction.OfPlayer)) continue;
                float size = animal.RaceProps.baseBodySize;
                if (size > hunterSize * 1.15f) continue;
                if (size > 0.75f && !hasRanged) continue;
                if (animal.IsForbidden(pawn) || !pawn.CanReserve(animal) || !pawn.CanReach(animal, PathEndMode.Touch, Danger.Some)) continue;
                float dist = animal.Position.DistanceTo(pawn.Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    prey = animal;
                }
            }

            if (prey == null) return false;
            if (!pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Hunt, prey), JobTag.Misc, false)) return false;
            ShowBubble(pawn, "没吃的了，我去打只小动物。");
            return true;
        }

        private bool TryEquipRangedWeapon(Pawn pawn)
        {
            if (pawn.Map == null) return false;
            ThingWithComps bestRanged = null;
            ThingWithComps bestMelee = null;
            float bestRangedScore = float.MinValue;
            float bestMeleeScore = float.MinValue;
            foreach (Thing thing in pawn.Map.listerThings.AllThings)
            {
                ThingWithComps weapon = thing as ThingWithComps;
                if (weapon == null || weapon.def == null) continue;
                if (!weapon.Spawned || weapon.Destroyed || weapon.IsForbidden(pawn) || !pawn.CanReserve(weapon) || !pawn.CanReach(weapon, PathEndMode.ClosestTouch, Danger.Some)) continue;
                float score = 100f - weapon.Position.DistanceTo(pawn.Position);
                if (weapon.def.IsRangedWeapon)
                {
                    if (weapon.def.Verbs != null && weapon.def.Verbs.Count > 0)
                    {
                        score += Math.Min(30f, weapon.def.Verbs[0].range);
                        if (weapon.def.Verbs[0].verbClass != null && weapon.def.Verbs[0].verbClass.Name.ToLower().Contains("mortar")) continue;
                    }
                    if (score > bestRangedScore)
                    {
                        bestRangedScore = score;
                        bestRanged = weapon;
                    }
                }
                else if (weapon.def.IsMeleeWeapon && score > bestMeleeScore)
                {
                    bestMeleeScore = score;
                    bestMelee = weapon;
                }
            }
            ThingWithComps current = pawn.equipment == null ? null : pawn.equipment.Primary;
            bool currentRanged = current != null && current.def != null && current.def.IsRangedWeapon;
            if (currentRanged) return false;
            if (bestRanged == null && current != null) return false;
            ThingWithComps best = bestRanged != null ? bestRanged : bestMelee;
            if (best == null) return false;
            if (!pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Equip, best), JobTag.Misc, false)) return false;
            ShowBubble(pawn, "没武器不行，我先去拿把远程武器。");
            return true;
        }
    }
}
