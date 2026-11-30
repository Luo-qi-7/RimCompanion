using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        public bool ExecuteColonyTool(BrainAction a, Pawn pawn)
        {
            if (a == null || pawn == null || string.IsNullOrEmpty(a.tool)) return false;
            switch (a.tool)
            {
                case "set_work_priority":
                    return SetWorkPriority(pawn, a.target, (int)Math.Round(a.amount));
                case "set_timetable":
                    return SetTimetable(pawn, a.target, a.action);
                case "timetable_hours":
                case "timetablehour":
                    return SetTimetable(pawn, a.target, a.action);
                case "timetable":
                case "timetable_all":
                    return SetAllTimetable(pawn, a.target ?? a.action);
                case "set_area":
                case "area":
                case "allowed_area_assign":
                    return SetAllowedArea(pawn, a.target);
                case "allowed_area_create":
                    return CreateAllowedArea(pawn, a.target ?? "AI区");
                case "set_research":
                    return SetResearch(a.target);
                case "add_bill":
                    return AddBill(pawn, a.target, (int)Math.Round(a.amount));
                case "set_medcare":
                    return SetMedicalCare(pawn, a.target);
                case "set_storage_priority":
                    return SetStoragePriority(pawn, a.target);
                case "set_temperature":
                    return SetTemperature(pawn, a.amount);
                case "colonist_status":
                case "map_scan":
                    // 状态已经在系统提示里；这里只返回，不再每轮刷屏。
                    return true;
                case "note_add":
                    AddMemory(a.text ?? a.target ?? "未命名记录");
                    return true;
                case "note_read":
                    ShowBubble(pawn, ReadNotes());
                    AddChat("系统：" + ReadNotes());
                    return true;
                case "note_done":
                    return RemoveNote(a.text ?? a.target);
                case "work_priorities":
                    return ApplyWorkPriorities(pawn, a.target);
                case "gear":
                    return TryEquipRangedWeapon(pawn);
                case "tool_catalog":
                    string summary = ToolCatalogSummary();
                    ShowBubble(pawn, summary);
                    AddChat("系统：" + summary);
                    return true;
                case "plan":
                case "build_perimeter":
                    string planMessage = null;
                    if (!RunWithBlueprintStuff(ResolveBlueprintStuffForAction(a), () => PlanStarterBase(out planMessage))
                        && !string.IsNullOrEmpty(planMessage)) AddChat("系统：" + planMessage);
                    return true;
                case "preset_build":
                case "build_room":
                case "build":
                    string presetMessage = null;
                    if (!RunWithBlueprintStuff(ResolveBlueprintStuffForAction(a), () => PlanPresetRoom(a.preset ?? a.target, out presetMessage))
                        && !string.IsNullOrEmpty(presetMessage)) AddChat("系统：" + presetMessage);
                    return true;
                case "production_add":
                case "production":
                    return AddBill(pawn, a.target, (int)Math.Round(a.amount));
                case "research":
                    return SetResearch(a.target);
                case "medical_care":
                case "medical":
                    return SetMedicalCare(pawn, a.target);
                case "storage_priority":
                case "storage":
                    return SetStoragePriority(pawn, a.target);
                case "temperature":
                    return SetTemperature(pawn, a.amount);
                case "hostility_response":
                    return SetHostilityResponse(pawn, a.target ?? a.action);
                case "self_tend":
                    if (pawn.playerSettings == null) return false;
                    pawn.playerSettings.selfTend = true;
                    return true;
                case "prisoner_recruit":
                    return SetPrisonerInteraction(pawn, "Recruit");
                case "prisoner_release":
                    return ReleasePrisoner(pawn);
                case "prisoner_interaction":
                    return SetPrisonerInteraction(pawn, a.target ?? a.action);
                case "animal_train":
                    return TrainAnimal(pawn, a.target ?? a.text);
                case "animal_release":
                    return ReleaseAnimal(pawn);
                case "surgery":
                    return AddSurgeryBill(pawn, a.target, a.text);
                case "no_action":
                    return true;
                case "say":
                    string line = a.text ?? a.target ?? "";
                    if (string.IsNullOrEmpty(line)) return false;
                    ShowBubble(pawn, line);
                    AddChat("系统：" + line);
                    return true;
                case "draft":
                    if (pawn.drafter == null) return false;
                    pawn.drafter.Drafted = true;
                    return true;
                case "attack_all":
                    AttackNearestEnemy(pawn);
                    return true;
                case "home_area_auto":
                    return ExpandHomeArea(pawn, 12);
                case "request_player":
                    ShowBubble(pawn, a.text ?? a.target ?? "老大，我需要你帮个忙。");
                    AddChat("系统：" + (a.text ?? a.target ?? "老大，我需要你帮个忙。"));
                    return true;
                case "stockpile":
                    return CreateStockpile(pawn, false);
                case "dump_stockpile":
                    return CreateStockpile(pawn, true);
                case "grow_zone":
                    return CreateGrowingZone(pawn, a.target);
                case "area_new":
                    return CreateAllowedArea(pawn, a.target ?? "AI区");
                case "home_area":
                    return ExpandHomeArea(pawn, 8);
                default:
                    return ExecuteDlcTool(a, pawn);
            }
        }

        private bool CreateStockpile(Pawn pawn, bool dumping)
        {
            if (pawn == null || pawn.Map == null) return false;
            List<IntVec3> cells = CellsAround(pawn, 5, 5);
            if (cells.Count == 0) return false;
            Zone_Stockpile zone = new Zone_Stockpile(dumping ? StorageSettingsPreset.DumpingStockpile : StorageSettingsPreset.DefaultStockpile, pawn.Map.zoneManager);
            pawn.Map.zoneManager.RegisterZone(zone);
            foreach (IntVec3 cell in cells) zone.AddCell(cell);
            if (dumping) zone.RenamableLabel = "AI垃圾区";
            ShowBubble(pawn, dumping ? "垃圾区画好了。" : "仓库画好了。");
            return true;
        }

        private bool CreateGrowingZone(Pawn pawn, string plantName)
        {
            if (pawn == null || pawn.Map == null) return false;
            ThingDef plant = DefDatabase<ThingDef>.GetNamedSilentFail(plantName ?? "Plant_Potato");
            if (plant == null || plant.plant == null || !plant.plant.Sowable) plant = ThingDefOf.Plant_Potato;
            List<IntVec3> cells = CellsAround(pawn, 5, 5);
            if (cells.Count == 0) return false;
            Zone_Growing zone = new Zone_Growing(pawn.Map.zoneManager);
            pawn.Map.zoneManager.RegisterZone(zone);
            zone.SetPlantDefToGrow(plant);
            foreach (IntVec3 cell in cells) zone.AddCell(cell);
            ShowBubble(pawn, "种植区画好了。");
            return true;
        }

        private bool CreateAllowedArea(Pawn pawn, string label)
        {
            if (pawn == null || pawn.Map == null || pawn.playerSettings == null) return false;
            Area_Allowed area;
            if (!pawn.Map.areaManager.TryMakeNewAllowed(out area)) return false;
            area.SetLabel(label);
            foreach (IntVec3 cell in CellsAround(pawn, 7, 7)) area[cell] = true;
            pawn.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            ShowBubble(pawn, "活动区“" + label + "”画好了。");
            return true;
        }

        private static bool ExpandHomeArea(Pawn pawn, int radius)
        {
            if (pawn == null || pawn.Map == null) return false;
            Area home = pawn.Map.areaManager.Home;
            if (home == null) return false;
            CellRect rect = CellRect.CenteredOn(pawn.Position, radius);
            foreach (IntVec3 cell in rect.Cells) if (cell.InBounds(pawn.Map)) home[cell] = true;
            return true;
        }

        private static List<IntVec3> CellsAround(Pawn pawn, int width, int height)
        {
            List<IntVec3> cells = new List<IntVec3>();
            int minX = pawn.Position.x - width / 2;
            int minZ = pawn.Position.z - height / 2;
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    IntVec3 cell = new IntVec3(minX + x, 0, minZ + z);
                    if (!cell.InBounds(pawn.Map)) continue;
                    if (pawn.Map.zoneManager.ZoneAt(cell) != null) continue;
                    cells.Add(cell);
                }
            }
            return cells;
        }

        private static bool SetWorkPriority(Pawn pawn, string workName, int priority)
        {
            if (pawn.workSettings == null) return false;
            WorkTypeDef def = DefDatabase<WorkTypeDef>.AllDefs.FirstOrDefault(w =>
                string.Equals(w.defName, workName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(w.label, workName, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(w.label) && w.label.IndexOf(workName, StringComparison.CurrentCultureIgnoreCase) >= 0));
            if (def == null) return false;
            priority = Math.Max(0, Math.Min(4, priority));
            pawn.workSettings.SetPriority(def, priority);
            return true;
        }

        private static bool SetTimetable(Pawn pawn, string hourText, string assignment)
        {
            if (pawn.timetable == null) return false;
            int hour;
            if (!int.TryParse(hourText, out hour))
            {
                string digits = new string((hourText ?? "").Where(char.IsDigit).ToArray());
                if (!int.TryParse(digits, out hour)) return false;
            }
            hour = Math.Max(0, Math.Min(23, hour));
            TimeAssignmentDef def = TimeAssignmentDefOf.Anything;
            string key = (assignment ?? "").ToLowerInvariant();
            if (key.Contains("sleep") || key.Contains("睡")) def = TimeAssignmentDefOf.Sleep;
            else if (key.Contains("work") || key.Contains("工作")) def = TimeAssignmentDefOf.Work;
            else if (key.Contains("joy") || key.Contains("娱乐")) def = TimeAssignmentDefOf.Joy;
            else if (key.Contains("meditate") || key.Contains("冥想")) def = TimeAssignmentDefOf.Meditate;
            pawn.timetable.SetAssignment(hour, def);
            return true;
        }

        private static bool SetAllTimetable(Pawn pawn, string assignment)
        {
            if (pawn == null || pawn.timetable == null) return false;
            TimeAssignmentDef def = TimeAssignmentDefOf.Anything;
            string key = (assignment ?? "").ToLowerInvariant();
            if (key.Contains("sleep") || key.Contains("睡")) def = TimeAssignmentDefOf.Sleep;
            else if (key.Contains("work") || key.Contains("工作")) def = TimeAssignmentDefOf.Work;
            else if (key.Contains("joy") || key.Contains("娱乐")) def = TimeAssignmentDefOf.Joy;
            else if (key.Contains("meditate") || key.Contains("冥想")) def = TimeAssignmentDefOf.Meditate;
            for (int hour = 0; hour < 24; hour++) pawn.timetable.SetAssignment(hour, def);
            return true;
        }

        private static bool SetAllowedArea(Pawn pawn, string areaName)
        {
            if (pawn.Map == null || pawn.playerSettings == null) return false;
            Area area = pawn.Map.areaManager.AllAreas.FirstOrDefault(x =>
                string.Equals(x.Label, areaName, StringComparison.CurrentCultureIgnoreCase));
            if (area == null) return false;
            pawn.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            return true;
        }

        private static bool SetResearch(string projectName)
        {
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefs.FirstOrDefault(p =>
                string.Equals(p.defName, projectName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.label, projectName, StringComparison.CurrentCultureIgnoreCase) ||
                (!string.IsNullOrEmpty(p.label) && p.label.IndexOf(projectName, StringComparison.CurrentCultureIgnoreCase) >= 0));
            if (project == null || project.IsFinished) return false;
            Find.ResearchManager.SetCurrentProject(project);
            return true;
        }

        private static bool AddBill(Pawn pawn, string recipeName, int count)
        {
            if (pawn.Map == null) return false;
            RecipeDef recipe = DefDatabase<RecipeDef>.AllDefs.FirstOrDefault(r =>
                string.Equals(r.defName, recipeName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.label, recipeName, StringComparison.CurrentCultureIgnoreCase) ||
                (!string.IsNullOrEmpty(r.label) && r.label.IndexOf(recipeName, StringComparison.CurrentCultureIgnoreCase) >= 0));
            if (recipe == null) return false;
            Building_WorkTable table = pawn.Map.listerThings.AllThings
                .OfType<Building_WorkTable>()
                .Where(t => t != null && t.Spawned && t.def != null && t.def.AllRecipes != null && t.def.AllRecipes.Contains(recipe))
                .OrderBy(t => t.Position.DistanceTo(pawn.Position))
                .FirstOrDefault();
            if (table == null || table.BillStack == null) return false;
            Bill_Production bill = new Bill_Production(recipe);
            if (count > 0)
            {
                bill.repeatMode = BillRepeatModeDefOf.RepeatCount;
                bill.repeatCount = count;
            }
            table.BillStack.AddBill(bill);
            return true;
        }

        private static bool SetMedicalCare(Pawn pawn, string care)
        {
            if (pawn.playerSettings == null) return false;
            string key = (care ?? "").ToLowerInvariant();
            if (key.Contains("best") || key.Contains("最好") || key.Contains("闪耀")) pawn.playerSettings.medCare = MedicalCareCategory.Best;
            else if (key.Contains("herbal") || key.Contains("草药")) pawn.playerSettings.medCare = MedicalCareCategory.HerbalOrWorse;
            else if (key.Contains("none") || key.Contains("无")) pawn.playerSettings.medCare = MedicalCareCategory.NoMeds;
            else pawn.playerSettings.medCare = MedicalCareCategory.NormalOrWorse;
            return true;
        }

        private static bool SetHostilityResponse(Pawn pawn, string mode)
        {
            if (pawn == null || pawn.playerSettings == null) return false;
            string key = (mode ?? "").ToLowerInvariant();
            if (key.Contains("attack") || key.Contains("反击") || key.Contains("攻击")) pawn.playerSettings.hostilityResponse = HostilityResponseMode.Attack;
            else if (key.Contains("flee") || key.Contains("逃")) pawn.playerSettings.hostilityResponse = HostilityResponseMode.Flee;
            else if (key.Contains("ignore") || key.Contains("无视") || key.Contains("忽略")) pawn.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
            else return false;
            return true;
        }

        private static bool SetStoragePriority(Pawn pawn, string priorityName)
        {
            if (pawn.Map == null) return false;
            Zone_Stockpile stockpile = pawn.Map.zoneManager.AllZones.OfType<Zone_Stockpile>()
                .OrderBy(z => z.Position.DistanceTo(pawn.Position)).FirstOrDefault();
            if (stockpile == null) return false;
            string key = (priorityName ?? "").ToLowerInvariant();
            if (key.Contains("critical") || key.Contains("关键")) stockpile.settings.Priority = StoragePriority.Critical;
            else if (key.Contains("important") || key.Contains("重要")) stockpile.settings.Priority = StoragePriority.Important;
            else if (key.Contains("preferred") || key.Contains("偏好")) stockpile.settings.Priority = StoragePriority.Preferred;
            else if (key.Contains("low") || key.Contains("低")) stockpile.settings.Priority = StoragePriority.Low;
            else stockpile.settings.Priority = StoragePriority.Normal;
            return true;
        }

        private static bool SetTemperature(Pawn pawn, float temperature)
        {
            if (pawn.Map == null) return false;
            Building building = pawn.Map.listerThings.AllThings
                .OfType<Building>()
                .Where(b => b != null && b.Spawned && b.TryGetComp<CompTempControl>() != null)
                .OrderBy(b => b.Position.DistanceTo(pawn.Position))
                .FirstOrDefault();
            if (building == null) return false;
            CompTempControl comp = building.TryGetComp<CompTempControl>();
            if (comp == null) return false;
            comp.targetTemperature = Math.Max(-200f, Math.Min(200f, temperature));
            return true;
        }

        private string ReadNotes()
        {
            if (memories == null || memories.Count == 0) return "还没有记录。";
            int start = Math.Max(0, memories.Count - 12);
            return "最近的记录：\n" + string.Join("\n", memories.Skip(start).ToArray());
        }

        private bool RemoveNote(string text)
        {
            if (memories == null || string.IsNullOrEmpty(text)) return false;
            for (int i = memories.Count - 1; i >= 0; i--)
            {
                if (memories[i] != null && memories[i].IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                {
                    memories.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        private bool ApplyWorkPriorities(Pawn pawn, string spec)
        {
            if (pawn == null || pawn.workSettings == null || string.IsNullOrEmpty(spec)) return false;
            bool any = false;
            string[] parts = spec.Split(new char[] { ';', '；', ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string[] pair = part.Split(new char[] { '=', ':', '：' }, StringSplitOptions.RemoveEmptyEntries);
                if (pair.Length < 2) continue;
                int p;
                if (!int.TryParse(pair[1].Trim(), out p)) continue;
                any |= SetWorkPriority(pawn, pair[0].Trim(), p);
            }
            return any;
        }

        private static Pawn NearestPrisoner(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return null;
            return pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != null && !p.Dead && p.IsPrisonerOfColony && p.guest != null)
                .OrderBy(p => p.Position.DistanceTo(pawn.Position))
                .FirstOrDefault();
        }

        private bool SetPrisonerInteraction(Pawn pawn, string mode)
        {
            Pawn prisoner = NearestPrisoner(pawn);
            if (prisoner == null || prisoner.guest == null) return false;
            PrisonerInteractionModeDef def = DefDatabase<PrisonerInteractionModeDef>.GetNamedSilentFail(mode);
            if (def == null) return false;
            prisoner.guest.SetExclusiveInteraction(def);
            ShowBubble(pawn, "囚犯互动设为：" + def.label);
            return true;
        }

        private bool ReleasePrisoner(Pawn pawn)
        {
            Pawn prisoner = NearestPrisoner(pawn);
            if (prisoner == null || prisoner.guest == null) return false;
            prisoner.guest.Released = true;
            ShowBubble(pawn, "囚犯已释放。");
            return true;
        }

        private bool TrainAnimal(Pawn pawn, string trainableName)
        {
            if (pawn == null || pawn.Map == null) return false;
            Pawn animal = pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != null && !p.Dead && p.RaceProps != null && p.RaceProps.Animal && p.Faction == Faction.OfPlayer)
                .OrderBy(p => p.Position.DistanceTo(pawn.Position))
                .FirstOrDefault();
            if (animal == null || animal.training == null) return false;
            TrainableDef def = DefDatabase<TrainableDef>.GetNamedSilentFail(trainableName);
            if (def == null || !animal.training.CanBeTrained(def)) return false;
            animal.training.SetWantedRecursive(def, true);
            ShowBubble(pawn, "已把 " + animal.LabelShort + " 的训练设为：" + def.label);
            return true;
        }

        private bool ReleaseAnimal(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return false;
            Pawn animal = pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != null && !p.Dead && p.RaceProps != null && p.RaceProps.Animal && p.Faction == Faction.OfPlayer)
                .OrderBy(p => p.Position.DistanceTo(pawn.Position))
                .FirstOrDefault();
            if (animal == null) return false;
            ReleaseAnimalToWildUtility.DoReleaseAnimal(animal, pawn);
            ShowBubble(pawn, animal.LabelShort + " 已放归野外。");
            return true;
        }

        private bool AddSurgeryBill(Pawn pawn, string patientName, string recipeName)
        {
            if (pawn == null || string.IsNullOrEmpty(recipeName)) return false;
            Pawn patient = FindPawnByName(patientName);
            if (patient == null || patient.health == null) return false;
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(recipeName);
            if (recipe == null || !recipe.IsSurgery || recipe.Worker == null) return false;
            BodyPartRecord part = recipe.Worker.GetPartsToApplyOn(patient, recipe).FirstOrDefault();
            if (recipe.targetsBodyPart && part == null) return false;
            Bill_Medical bill = new Bill_Medical(recipe, null);
            patient.health.surgeryBills.AddBill(bill);
            bill.Part = part;
            ShowBubble(pawn, "已给 " + patient.LabelShort + " 安排手术：" + recipe.label);
            return true;
        }

        private static string ToolCatalogSummary()
        {
            List<string> parts = new List<string>();
            foreach (IGrouping<string, CompanionToolCatalog.ToolDef> group in CompanionToolCatalog.All.GroupBy(t => t.category).OrderBy(g => g.Key))
                parts.Add(group.Key + " " + group.Count());
            return "已接入 " + CompanionToolCatalog.All.Length + " 个工具框架：" + string.Join("、", parts.ToArray()) + "。";
        }

        private static string ScanMap(Pawn pawn)
        {
            if (pawn.Map == null) return "不在任何地图上。";
            int colonists = pawn.Map.mapPawns.FreeColonistsSpawnedCount;
            int enemies = pawn.Map.mapPawns.AllPawnsSpawned.Count(p => p != null && p.HostileTo(Faction.OfPlayer));
            int items = pawn.Map.listerThings.AllThings.Count(t => t != null && t.Spawned && t.def != null && t.def.category == ThingCategory.Item);
            return "地图扫描：殖民者 " + colonists + "，敌对单位 " + enemies + "，地面物品 " + items + "。";
        }
    }
}
