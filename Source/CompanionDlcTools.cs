using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        public bool ExecuteDlcTool(BrainAction a, Pawn pawn)
        {
            if (a == null || pawn == null || string.IsNullOrEmpty(a.tool)) return false;
            switch (a.tool)
            {
                case "dlc_features":
                    ShowBubble(pawn, DlcFeatureSummary());
                    AddChat("系统：" + DlcFeatureSummary());
                    return true;
                case "dlc_status":
                    string status = DlcStatus(pawn.Map);
                    ShowBubble(pawn, status);
                    AddChat("系统：" + status);
                    return true;
                case "dlc_inspect":
                case "dlc_options":
                    Thing inspect = FindTargetThing(pawn, a.target);
                    string text = inspect == null ? "附近没有可查看的 DLC 目标。" : DlcInspect(inspect);
                    ShowBubble(pawn, text);
                    AddChat("系统：" + text);
                    return true;
                case "mech_boss_options":
                    return MechBossOptions(pawn, false);
                case "mech_boss_call":
                    return MechBossOptions(pawn, true);
                case "mech_control":
                    return MechControl(pawn, false);
                case "mech_repair":
                    return MechControl(pawn, true);
                case "mech_haul":
                    return MechHaul(pawn);
                case "mech_disconnect":
                    return MechDisconnect(pawn);
                case "mech_disassemble":
                    return MechDisassemble(pawn);
                case "mech_autorepair":
                    return MechAutoRepair(pawn);
                case "mech_carrier_release":
                    return MechCarrierRelease(pawn);
                case "mech_escort":
                    return MechEscort(pawn, a.target);
                case "mech_bill":
                    return MechBill(pawn, a.target);
                case "mech_mode":
                    return MechMode(pawn, a.target ?? a.action);
                case "mech_group":
                    return MechGroup(pawn, a.target);
                case "mech_charge":
                    return MechCharge(pawn);
                case "mech_move":
                    return MechMove(pawn, a.x, a.z);
                case "mech_attack":
                    return MechAttack(pawn);
                case "mech_undraft":
                    return MechUndraft(pawn);
                case "pollution_area":
                    return PollutionArea(pawn, a.amount > 0);
                case "scanner_init":
                    return ScannerAction(pawn, true);
                case "scanner_cancel":
                    return ScannerAction(pawn, false);
                case "dlc_enter_device":
                    return EnterDevice(pawn, a.target);
                case "mech_ripscan":
                    return RipScan(pawn);
                case "psyfocus_target":
                    return PsyfocusTarget(pawn, a.amount);
                case "hemogen_target":
                    return HemogenTarget(pawn, a.amount);
                case "deathrest_auto":
                    return DeathrestAuto(pawn);
                case "dlc_assign":
                    return AssignToBuilding(pawn, a.target);
                case "ideology_role":
                    return AssignIdeologyRole(pawn, a.target);
                case "dlc_ability":
                    return DlcAbilityList(pawn);
                case "dlc_ability_cell":
                    return CastAbility(pawn, a.target, a.x, a.z);
                case "dlc_ability_pair":
                    return CastAbility(pawn, a.target, a.x, a.z);
                case "ghoul_infuse":
                    return GhoulInfuse(pawn, a.target);
                case "ghoul_move":
                    return GhoulMove(pawn, a.x, a.z);
                case "ghoul_attack":
                    return GhoulAttack(pawn);
                case "ghoul_feed":
                    return GhoulFeed(pawn);
                case "ghoul_rest":
                    return GhoulRest(pawn);
                case "ghoul_undraft":
                    return GhoulUndraft(pawn);
                case "dlc_prioritize":
                    return PrioritizeDlcWork(pawn, a.target);
                case "entity_contain":
                    return EntityContain(pawn, a.target);
                case "entity_study":
                    return EntityStudy(pawn, a.target);
                case "fishing_zone":
                    return FishingZone(pawn);
                case "fishing_config":
                    return FishingConfig(pawn, a.amount);
                case "refuel_config":
                    return RefuelConfig(pawn, a.target, a.amount);
                case "dlc_interact":
                    return DlcInteract(pawn, a.target);
            }
            return false;
        }

        private static string DlcFeatureSummary()
        {
            return "DLC：皇权=" + ModsConfig.RoyaltyActive + " 文化=" + ModsConfig.IdeologyActive +
                   " 生物科技=" + ModsConfig.BiotechActive + " 异象=" + ModsConfig.AnomalyActive +
                   " 奥德赛=" + ModsConfig.OdysseyActive;
        }

        private string DlcStatus(Map map)
        {
            if (map == null) return DlcFeatureSummary();
            List<Pawn> mechs = map.mapPawns.AllPawnsSpawned.Where(p => p.IsColonyMech && !p.Dead).ToList();
            List<Pawn> ghouls = map.mapPawns.AllPawnsSpawned.Where(p => p.IsMutant && p.mutant.Def == MutantDefOf.Ghoul).ToList();
            return DlcFeatureSummary() + "；机械体=" + mechs.Count + "，食尸鬼=" + ghouls.Count +
                   "，殖民地居民=" + map.mapPawns.FreeColonistsSpawnedCount;
        }

        private static string DlcInspect(Thing t)
        {
            if (t == null) return "没有目标。";
            StringBuilder sb = new StringBuilder();
            sb.Append(t.def.label).Append("（").Append(t.def.defName).Append("）");
            if (t is Pawn)
            {
                Pawn p = (Pawn)t;
                sb.Append("，生命=").Append(p.health.summaryHealth.SummaryHealthPercent.ToString("P0"));
                if (p.IsColonyMech) sb.Append("，机械体");
                if (p.IsMutant) sb.Append("，变异体=").Append(p.mutant.Def.defName);
                if (p.mechanitor != null) sb.Append("，带宽=").Append(p.mechanitor.UsedBandwidth).Append("/").Append(p.mechanitor.TotalBandwidth);
            }
            if (t.TryGetComp<CompRefuelable>() != null) sb.Append("，可燃料");
            if (t.TryGetComp<CompStudiable>() != null) sb.Append("，可研究");
            return sb.ToString();
        }

        private static Pawn FindNearestMech(Pawn actor)
        {
            if (actor == null || actor.Map == null) return null;
            return actor.Map.mapPawns.AllPawnsSpawned
                .Where(p => p.IsColonyMech && !p.Dead && p.Spawned)
                .OrderBy(p => p.Position.DistanceToSquared(actor.Position))
                .FirstOrDefault();
        }

        private static Pawn FindMechanitor(Pawn actor)
        {
            if (actor != null && actor.mechanitor != null) return actor;
            if (actor == null || actor.Map == null) return null;
            return actor.Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => p.mechanitor != null);
        }

        private static bool ControlledMech(Pawn mech)
        {
            if (mech == null || !mech.IsColonyMech) return false;
            Pawn owner = MechanitorUtility.GetOverseer(mech);
            return owner != null && owner.mechanitor != null;
        }

        private bool MechControl(Pawn actor, bool repair)
        {
            Pawn mechanitor = FindMechanitor(actor);
            Pawn mech = FindNearestMech(actor);
            if (mechanitor == null || mech == null) return Fail(actor, "没有可控制的机械体或机械师。");
            if (repair)
            {
                if (!MechRepairUtility.CanRepair(mech)) return Fail(actor, "这个机械体没有需要修理的损伤。");
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.RepairMech, mech), JobTag.Misc);
                ShowBubble(actor, "我去修一下 " + mech.LabelShort + "。");
                return true;
            }
            if (MechanitorUtility.GetOverseer(mech) == mechanitor) return Fail(actor, "这个机械体已经在控制范围内。");
            var report = MechanitorUtility.CanControlMech(mechanitor, mech);
            if (!report.Accepted) return Fail(actor, "现在不能控制它：" + report.Reason);
            actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.ControlMech, mech), JobTag.Misc);
            ShowBubble(actor, "我去接管 " + mech.LabelShort + "。");
            return true;
        }

        private bool MechHaul(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null) return Fail(actor, "附近没有机械体。");
            var giver = new WorkGiver_HaulMechToCharger();
            if (!giver.HasJobOnThing(actor, mech, true)) return Fail(actor, "没有可用的机械充电器，或不需要搬运。");
            actor.jobs.TryTakeOrderedJob(giver.JobOnThing(actor, mech, true), JobTag.Misc);
            return true;
        }

        private bool MechDisconnect(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null || !ControlledMech(mech)) return Fail(actor, "没有可断开的机械体。");
            MechanitorUtility.ForceDisconnectMechFromOverseer(mech);
            ShowBubble(actor, "已断开 " + mech.LabelShort + "。");
            return true;
        }

        private bool MechDisassemble(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null || !ControlledMech(mech)) return Fail(actor, "没有可拆解的机械体。");
            actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.DisassembleMech, mech), JobTag.Misc);
            return true;
        }

        private bool MechAutoRepair(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null) return Fail(actor, "附近没有机械体。");
            CompMechRepairable repairable = mech.TryGetComp<CompMechRepairable>();
            if (repairable == null) return Fail(actor, "这个机械体不支持自动维修。");
            repairable.autoRepair = true;
            return true;
        }

        private bool MechCarrierRelease(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null) return Fail(actor, "附近没有机械体。");
            CompMechCarrier carrier = mech.TryGetComp<CompMechCarrier>();
            if (carrier == null) return Fail(actor, "这个机械体不是携带机。");
            var report = carrier.CanSpawn;
            if (!report.Accepted) return Fail(actor, "现在不能释放子机：" + report.Reason);
            carrier.TrySpawnPawns();
            return true;
        }

        private bool MechEscort(Pawn actor, string targetName)
        {
            Pawn mechanitor = FindMechanitor(actor);
            if (mechanitor == null || mechanitor.mechanitor.controlGroups.Count == 0) return Fail(actor, "没有机械控制组。");
            Pawn escort = FindPawn(actor, targetName) ?? GetProtagonist();
            if (escort == null) return Fail(actor, "找不到要护送的人。");
            mechanitor.mechanitor.controlGroups[0].SetWorkMode(MechWorkModeDefOf.Escort, new GlobalTargetInfo(escort));
            return true;
        }

        private bool MechBill(Pawn actor, string recipeName)
        {
            Pawn mechanitor = FindMechanitor(actor);
            if (mechanitor == null || mechanitor.Map == null) return Fail(actor, "没有机械师。");
            Building_MechGestator gestator = mechanitor.Map.listerThings.AllThings.OfType<Building_MechGestator>().FirstOrDefault();
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(recipeName);
            if (gestator == null || recipe == null) return Fail(actor, "找不到机械孕育器或配方。");
            if (!recipe.AvailableNow) return Fail(actor, "配方尚未解锁。");
            Bill_Mech bill = gestator.BillStack.Bills.OfType<Bill_Mech>().FirstOrDefault(b => b.recipe == recipe);
            if (bill == null)
            {
                bill = BillUtility.MakeNewBill(recipe) as Bill_Mech;
                if (bill == null) return Fail(actor, "这个配方不是机械体配方。");
                gestator.BillStack.AddBill(bill);
            }
            bill.repeatMode = BillRepeatModeDefOf.RepeatCount;
            bill.repeatCount = 1;
            return true;
        }

        private bool MechMode(Pawn actor, string mode)
        {
            Pawn mechanitor = FindMechanitor(actor);
            if (mechanitor == null || mechanitor.mechanitor.controlGroups.Count == 0) return Fail(actor, "没有机械控制组。");
            MechWorkModeDef def = DefDatabase<MechWorkModeDef>.GetNamedSilentFail(mode);
            if (def == null) return Fail(actor, "未知机械模式：" + mode);
            mechanitor.mechanitor.controlGroups[0].SetWorkMode(def);
            return true;
        }

        private bool MechGroup(Pawn actor, string targetName)
        {
            Pawn mechanitor = FindMechanitor(actor);
            Pawn mech = FindNearestMech(actor);
            if (mechanitor == null || mech == null || mechanitor.mechanitor.controlGroups.Count == 0) return Fail(actor, "没有机械控制组。");
            mechanitor.mechanitor.controlGroups[0].Assign(mech);
            return true;
        }

        private bool MechCharge(Pawn actor)
        {
            Pawn mechanitor = FindMechanitor(actor);
            if (mechanitor == null || mechanitor.mechanitor.controlGroups.Count == 0) return Fail(actor, "没有机械控制组。");
            mechanitor.mechanitor.controlGroups[0].mechRechargeThresholds = new FloatRange(0.2f, 0.8f);
            return true;
        }

        private bool MechMove(Pawn actor, int x, int z)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null) return Fail(actor, "附近没有机械体。");
            IntVec3 cell = new IntVec3(x, 0, z);
            if (!cell.InBounds(mech.Map)) return Fail(actor, "目标坐标越界。");
            mech.drafter.Drafted = true;
            mech.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
            return true;
        }

        private bool MechAttack(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            Pawn enemy = actor.Map.mapPawns.AllPawnsSpawned
                .Where(p => p.HostileTo(Faction.OfPlayer) && !p.Dead)
                .OrderBy(p => p.Position.DistanceToSquared(mech == null ? actor.Position : mech.Position))
                .FirstOrDefault();
            if (mech == null || enemy == null) return Fail(actor, "附近没有机械体或敌人。");
            Verb verb = mech.TryGetAttackVerb(enemy, false);
            if (verb == null) return Fail(actor, "机械体没有可用攻击方式。");
            mech.drafter.Drafted = true;
            Job job = JobMaker.MakeJob(verb.IsMeleeAttack ? JobDefOf.AttackMelee : JobDefOf.AttackStatic, enemy);
            job.verbToUse = verb;
            mech.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            return true;
        }

        private bool MechUndraft(Pawn actor)
        {
            Pawn mech = FindNearestMech(actor);
            if (mech == null) return Fail(actor, "附近没有机械体。");
            mech.drafter.Drafted = false;
            return true;
        }

        private bool MechBossOptions(Pawn actor, bool call)
        {
            Pawn mechanitor = FindMechanitor(actor);
            if (mechanitor == null || mechanitor.mechanitor == null) return Fail(actor, "没有机械师。");
            var command = new Command_CallBossgroup(mechanitor.mechanitor);
            PropertyInfo prop = typeof(Command_CallBossgroup).GetProperty("FloatMenuOptions", BindingFlags.Instance | BindingFlags.NonPublic);
            if (prop == null) return Fail(actor, "当前版本不支持 Boss 召唤选项。");
            var options = ((IEnumerable<FloatMenuOption>)prop.GetValue(command, null)).ToList();
            if (!call)
            {
                string list = string.Join("；", options.Select(o => o.Label + (o.Disabled ? "(不可用)" : "")).ToArray());
                ShowBubble(actor, list);
                AddChat("系统：" + list);
                return true;
            }
            FloatMenuOption option = options.FirstOrDefault(o => !o.Disabled && o.action != null);
            if (option == null) return Fail(actor, "当前没有可用的 Boss 召唤选项。");
            option.action();
            return true;
        }

        private bool PollutionArea(Pawn actor, bool enable)
        {
            if (!ModsConfig.BiotechActive || actor.Map == null) return Fail(actor, "生物科技 DLC 未启用。");
            foreach (IntVec3 cell in CellsAround(actor, 7, 7)) actor.Map.areaManager.PollutionClear[cell] = enable;
            ShowBubble(actor, enable ? "污染清理区已标记。" : "污染清理标记已撤销。");
            return true;
        }

        private bool ScannerAction(Pawn actor, bool start)
        {
            if (!ModsConfig.BiotechActive || actor.Map == null) return Fail(actor, "生物科技 DLC 未启用。");
            Building_SubcoreScanner scanner = actor.Map.listerThings.AllThings.OfType<Building_SubcoreScanner>().FirstOrDefault();
            if (scanner == null) return Fail(actor, "附近没有次核心扫描器。");
            string label = start ? "SubcoreScannerStart" : "CommandCancelLoad";
            Command_Action command = scanner.GetGizmos().OfType<Command_Action>().FirstOrDefault(g => g.defaultLabel == label.Translate());
            if (command == null || command.Disabled || command.action == null) return Fail(actor, "扫描器当前没有可用的原生按钮。");
            command.action();
            return true;
        }

        private bool EnterDevice(Pawn actor, string targetName)
        {
            if (actor.Map == null) return Fail(actor, "没有地图。");
            Building_Enterable building = actor.Map.listerThings.AllThings.OfType<Building_Enterable>().FirstOrDefault();
            if (building == null) return Fail(actor, "附近没有可进入的设备。");
            var report = building.CanAcceptPawn(actor);
            if (!report.Accepted) return Fail(actor, "设备当前不能接收：" + report.Reason);
            building.SelectedPawn = actor;
            actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterBuilding, building), JobTag.Misc);
            return true;
        }

        private bool RipScan(Pawn actor)
        {
            if (!ModsConfig.BiotechActive || actor.Map == null) return Fail(actor, "生物科技 DLC 未启用。");
            Building_SubcoreScanner scanner = actor.Map.listerThings.AllThings.OfType<Building_SubcoreScanner>().FirstOrDefault(s => s.DestroyOccupantBrain);
            if (scanner == null) return Fail(actor, "没有可进行撕裂扫描的扫描器。");
            scanner.SelectedPawn = actor;
            actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterBuilding, scanner), JobTag.Misc);
            return true;
        }

        private bool PsyfocusTarget(Pawn actor, float percent)
        {
            if (actor.psychicEntropy == null || actor.GetPsylinkLevel() <= 0) return Fail(actor, "没有灵能能力。");
            actor.psychicEntropy.SetPsyfocusTarget(Mathf.Clamp(percent / 100f, 0f, 1f));
            return true;
        }

        private bool HemogenTarget(Pawn actor, float percent)
        {
            if (!ModsConfig.BiotechActive || actor.genes == null) return Fail(actor, "没有血源基因。");
            Gene_Hemogen gene = actor.genes.GetFirstGeneOfType<Gene_Hemogen>();
            if (gene == null) return Fail(actor, "没有血源基因。");
            gene.SetTargetValuePct(Mathf.Clamp(percent / 100f, 0f, 1f));
            return true;
        }

        private bool DeathrestAuto(Pawn actor)
        {
            if (!ModsConfig.BiotechActive || actor.genes == null) return Fail(actor, "没有死眠基因。");
            Gene_Deathrest gene = actor.genes.GetFirstGeneOfType<Gene_Deathrest>();
            if (gene == null) return Fail(actor, "没有死眠基因。");
            gene.autoWake = true;
            return true;
        }

        private bool AssignToBuilding(Pawn actor, string targetName)
        {
            if (actor.Map == null) return Fail(actor, "没有地图。");
            Thing best = FindTargetThing(actor, targetName);
            CompAssignableToPawn comp = best == null ? null : best.TryGetComp<CompAssignableToPawn>();
            if (comp == null) return Fail(actor, "目标没有可分配组件。");
            if (!comp.CanAssignTo(actor).Accepted) return Fail(actor, "当前不能分配。");
            comp.TryAssignPawn(actor);
            return comp.AssignedPawnsForReading.Contains(actor);
        }

        private bool AssignIdeologyRole(Pawn actor, string roleName)
        {
            if (!ModsConfig.IdeologyActive || actor.Ideo == null) return Fail(actor, "文化 DLC 未启用。");
            Precept_Role role = actor.Ideo.PreceptsListForReading.OfType<Precept_Role>()
                .FirstOrDefault(r => string.IsNullOrEmpty(roleName) || r.Label.Equals(roleName, StringComparison.OrdinalIgnoreCase) || r.def.defName.Equals(roleName, StringComparison.OrdinalIgnoreCase));
            if (role == null || !role.Active || !role.RequirementsMet(actor)) return Fail(actor, "没有符合条件的角色。");
            role.Assign(actor, true);
            return true;
        }

        private bool DlcAbilityList(Pawn actor)
        {
            List<string> names = new List<string>();
            if (actor.abilities != null) names.AddRange(actor.abilities.AllAbilitiesForReading.Select(a => a.def.defName));
            if (actor.royalty != null) names.AddRange(actor.royalty.AllAbilitiesForReading.Select(a => a.def.defName));
            string text = names.Count == 0 ? "当前没有可用能力。" : "可用能力：" + string.Join("、", names.Distinct().ToArray());
            ShowBubble(actor, text);
            AddChat("系统：" + text);
            return true;
        }

        private bool CastAbility(Pawn actor, string abilityName, int x, int z)
        {
            Ability ability = (actor.abilities != null ? actor.abilities.AllAbilitiesForReading : Enumerable.Empty<Ability>())
                .Concat(actor.royalty != null ? actor.royalty.AllAbilitiesForReading : Enumerable.Empty<Ability>())
                .FirstOrDefault(a => a.def.defName.Equals(abilityName, StringComparison.OrdinalIgnoreCase));
            if (ability == null) return Fail(actor, "没有这个能力：" + abilityName);
            LocalTargetInfo target = new LocalTargetInfo(new IntVec3(x, 0, z));
            if (!target.Cell.InBounds(actor.Map) || !ability.CanApplyOn(target) || !ability.AICanTargetNow(target)) return Fail(actor, "能力目标无效。");
            ability.QueueCastingJob(target, LocalTargetInfo.Invalid);
            return true;
        }

        private bool GhoulInfuse(Pawn actor, string targetName)
        {
            if (!ModsConfig.AnomalyActive) return Fail(actor, "异象 DLC 未启用。");
            Pawn target = FindPawn(actor, targetName) ?? actor;
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("GhoulInfusion");
            if (recipe == null || !recipe.AvailableNow) return Fail(actor, "食尸鬼灌注手术尚未解锁。");
            if (target.health.surgeryBills.Bills.Any(b => b.recipe == recipe)) return Fail(actor, "已经安排过灌注手术。");
            target.health.surgeryBills.AddBill(new Bill_Medical(recipe, null));
            return true;
        }

        private bool GhoulMove(Pawn actor, int x, int z)
        {
            Pawn ghoul = FindNearestGhoul(actor) ?? actor;
            if (!ghoul.IsMutant || ghoul.mutant.Def != MutantDefOf.Ghoul) return Fail(actor, "找不到食尸鬼。");
            IntVec3 cell = new IntVec3(x, 0, z);
            if (!cell.InBounds(ghoul.Map)) return Fail(actor, "目标越界。");
            ghoul.drafter.Drafted = true;
            ghoul.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
            return true;
        }

        private bool GhoulAttack(Pawn actor)
        {
            Pawn ghoul = FindNearestGhoul(actor);
            if (ghoul == null || actor.Map == null) return Fail(actor, "找不到食尸鬼。");
            Pawn enemy = actor.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.HostileTo(Faction.OfPlayer) && !p.Dead);
            if (enemy == null) return Fail(actor, "附近没有敌人。");
            ghoul.drafter.Drafted = true;
            ghoul.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.AttackMelee, enemy), JobTag.Misc);
            return true;
        }

        private bool GhoulFeed(Pawn actor)
        {
            Pawn ghoul = FindNearestGhoul(actor) ?? actor;
            Thing meat = actor.Map.listerThings.AllThings.FirstOrDefault(t => t.def.ingestible != null && t.IngestibleNow && t.def.ingestible.foodType.HasFlag(FoodTypeFlags.Meat) && ghoul.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Deadly));
            if (meat == null) return Fail(actor, "附近没有可吃的生肉。");
            Job job = JobMaker.MakeJob(JobDefOf.Ingest, meat);
            job.count = 1;
            ghoul.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            return true;
        }

        private bool GhoulRest(Pawn actor)
        {
            Pawn ghoul = FindNearestGhoul(actor) ?? actor;
            Building_Bed bed = RestUtility.FindBedFor(ghoul, ghoul, false, false);
            if (bed == null) return Fail(actor, "找不到床位。");
            ghoul.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobTag.Misc);
            return true;
        }

        private bool GhoulUndraft(Pawn actor)
        {
            Pawn ghoul = FindNearestGhoul(actor) ?? actor;
            if (ghoul.drafter == null) return false;
            ghoul.drafter.Drafted = false;
            return true;
        }

        private static Pawn FindNearestGhoul(Pawn actor)
        {
            if (actor == null || actor.Map == null) return null;
            return actor.Map.mapPawns.AllPawnsSpawned.Where(p => p.IsMutant && p.mutant.Def == MutantDefOf.Ghoul && !p.Dead)
                .OrderBy(p => p.Position.DistanceToSquared(actor.Position)).FirstOrDefault();
        }

        private bool PrioritizeDlcWork(Pawn actor, string workerName)
        {
            WorkGiverDef def = DefDatabase<WorkGiverDef>.AllDefs.FirstOrDefault(d => d.giverClass != null && d.giverClass.Name == workerName);
            if (def == null) return Fail(actor, "找不到这个工作类型：" + workerName);
            WorkGiver_Scanner giver = def.Worker as WorkGiver_Scanner;
            if (giver == null) return Fail(actor, "这个工作类型不可扫描。");
            return false;
        }

        private bool EntityContain(Pawn actor, string targetName)
        {
            if (!ModsConfig.AnomalyActive || actor.Map == null) return Fail(actor, "异象 DLC 未启用。");
            Thing target = FindTargetThing(actor, targetName);
            CompHoldingPlatformTarget comp = target == null ? null : target.TryGetComp<CompHoldingPlatformTarget>();
            if (comp == null || !comp.CanBeCaptured) return Fail(actor, "目标当前不可收容。");
            Building_HoldingPlatform platform = actor.Map.listerThings.AllThings.OfType<Building_HoldingPlatform>().FirstOrDefault(p => !p.Occupied);
            if (platform == null) return Fail(actor, "没有空置收容平台。");
            comp.targetHolder = platform;
            return true;
        }

        private bool EntityStudy(Pawn actor, string targetName)
        {
            if (!ModsConfig.AnomalyActive) return Fail(actor, "异象 DLC 未启用。");
            Thing target = FindTargetThing(actor, targetName);
            CompStudiable comp = target == null ? null : target.TryGetComp<CompStudiable>();
            if (comp == null) return Fail(actor, "目标不可研究。");
            comp.SetStudyEnabled(true);
            return true;
        }

        private bool FishingZone(Pawn actor)
        {
            if (!ModsConfig.OdysseyActive || actor.Map == null) return Fail(actor, "奥德赛 DLC 未启用。");
            List<IntVec3> cells = CellsAround(actor, 7, 7).Where(c => c.GetWaterBodyType(actor.Map) != WaterBodyType.None && actor.Map.waterBodyTracker.AnyFishPopulationAt(c)).ToList();
            if (cells.Count == 0) return Fail(actor, "附近没有可捕鱼水域。");
            Zone_Fishing zone = new Zone_Fishing(actor.Map.zoneManager);
            actor.Map.zoneManager.RegisterZone(zone);
            foreach (IntVec3 cell in cells) zone.AddCell(cell);
            return true;
        }

        private bool FishingConfig(Pawn actor, float amount)
        {
            if (!ModsConfig.OdysseyActive || actor.Map == null) return Fail(actor, "奥德赛 DLC 未启用。");
            Zone_Fishing zone = actor.Map.zoneManager.AllZones.OfType<Zone_Fishing>().FirstOrDefault();
            if (zone == null) return Fail(actor, "没有捕鱼区。");
            zone.repeatMode = FishRepeatMode.TargetCount;
            zone.targetCount = Mathf.Max(1, Mathf.RoundToInt(amount));
            return true;
        }

        private bool RefuelConfig(Pawn actor, string targetName, float percent)
        {
            Thing t = FindTargetThing(actor, targetName);
            CompRefuelable fuel = t == null ? null : t.TryGetComp<CompRefuelable>();
            if (fuel == null) return Fail(actor, "目标不支持燃料。");
            fuel.TargetFuelLevel = fuel.Props.fuelCapacity * Mathf.Clamp01(percent / 100f);
            fuel.allowAutoRefuel = true;
            return true;
        }

        private bool DlcInteract(Pawn actor, string label)
        {
            Thing t = FindTargetThing(actor, label);
            if (t == null) return Fail(actor, "找不到交互目标。");
            Command_Action command = t.GetGizmos().OfType<Command_Action>()
                .FirstOrDefault(g => g.defaultLabel.IndexOf(label, StringComparison.CurrentCultureIgnoreCase) >= 0 && !g.Disabled && g.action != null);
            if (command == null) return Fail(actor, "没有匹配的原生交互按钮。");
            command.action();
            return true;
        }

        private static Thing FindTargetThing(Pawn actor, string name)
        {
            if (actor == null || actor.Map == null) return null;
            if (string.IsNullOrEmpty(name)) return null;
            return actor.Map.listerThings.AllThings
                .Where(t => t.def.defName.Equals(name, StringComparison.OrdinalIgnoreCase) || t.def.label.Equals(name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Position.DistanceToSquared(actor.Position)).FirstOrDefault();
        }

        private static Pawn FindPawn(Pawn actor, string name)
        {
            if (actor == null || actor.Map == null) return null;
            if (string.IsNullOrEmpty(name)) return null;
            return actor.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.LabelShort.Equals(name, StringComparison.OrdinalIgnoreCase) || p.def.defName.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        private bool Fail(Pawn pawn, string message)
        {
            ShowBubble(pawn, message);
            return false;
        }
    }
}
