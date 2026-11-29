using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private int lastStarterBlueprintTick = -99999;
        private int starterPresetIndex = 0;

        public bool PlanStarterBase(out string message)
        {
            message = "";
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Map == null)
            {
                message = "先绑定一个 AI 小人，我才能拍基地蓝图。";
                return false;
            }
            if (Find.TickManager != null && Find.TickManager.TicksGame - lastStarterBlueprintTick < 6000)
            {
                message = "刚拍过一张基地蓝图，等一会儿再规划下一张。";
                return false;
            }

            string selectedPreset = RimCompanionMod.Settings == null ? "" : RimCompanionMod.Settings.basePresetName;
            List<string> basePresets = GetBasePresetNames();
            if (string.IsNullOrEmpty(selectedPreset) || selectedPreset == "自动轮换")
            {
                if (basePresets.Count > 0)
                {
                    selectedPreset = basePresets[starterPresetIndex % basePresets.Count];
                    starterPresetIndex++;
                }
            }
            if (!string.IsNullOrEmpty(selectedPreset) && selectedPreset != "固定11×9")
            {
                string presetMessage;
                if (PlanPresetRoom(selectedPreset, out presetMessage))
                {
                    lastStarterBlueprintTick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
                    message = presetMessage;
                    return true;
                }
                Log.Warning("[RimCompanion] preset base failed, fallback to fixed: " + presetMessage);
            }

            Map map = companion.Map;
            ThingDef wall = ThingDefOf.Wall;
            ThingDef door = ThingDefOf.Door;
            ThingDef bed = DefDatabase<ThingDef>.GetNamedSilentFail("Bed");
            ThingDef table = DefDatabase<ThingDef>.GetNamedSilentFail("Table2x2c");
            ThingDef chair = DefDatabase<ThingDef>.GetNamedSilentFail("DiningChair");
            ThingDef torch = DefDatabase<ThingDef>.GetNamedSilentFail("TorchLamp");
            TerrainDef floor = DefDatabase<TerrainDef>.GetNamedSilentFail("WoodFloor");
            if (floor == null) floor = DefDatabase<TerrainDef>.GetNamedSilentFail("Concrete");
            if (wall == null || door == null)
            {
                message = "当前游戏找不到墙或门的定义，拍不了基地。";
                return false;
            }

            ThingDef stuff = ChooseBlueprintStuff(wall, map);
            IntVec3 origin;
            const int width = 11;
            const int height = 9;
            if (!FindStarterBaseSite(map, companion.Position, width, height, wall, door, stuff, out origin))
            {
                message = "附近找不到一块 11×9 的平地，周围先清一清石头或建筑吧。";
                return false;
            }

            int minX = origin.x;
            int minZ = origin.z;
            int placed = 0;
            int doorX = minX + width / 2;

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    if (x != 0 && x != width - 1 && z != 0 && z != height - 1) continue;
                    IntVec3 cell = new IntVec3(minX + x, 0, minZ + z);
                    ThingDef def = (z == 0 && x == doorX) ? door : wall;
                    if (PlaceBlueprint(map, def, cell, stuff)) placed++;
                }
            }

            if (floor != null && floor.BuildableByPlayer && floor.IsResearchFinished)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    for (int z = 1; z < height - 1; z++)
                    {
                        IntVec3 cell = new IntVec3(minX + x, 0, minZ + z);
                        if (PlaceBlueprint(map, floor, cell, null)) placed++;
                    }
                }
            }

            placed += TryPlaceFurniture(map, bed, stuff, InteriorCells(minX, minZ, width, height));
            placed += TryPlaceFurniture(map, table, stuff, InteriorCells(minX, minZ, width, height));
            placed += TryPlaceFurniture(map, chair, stuff, InteriorCells(minX, minZ, width, height));
            placed += TryPlaceFurniture(map, chair, stuff, InteriorCells(minX, minZ, width, height));
            placed += TryPlaceFurniture(map, torch, stuff, InteriorCells(minX, minZ, width, height));
            placed += TryPlaceFurniture(map, torch, stuff, InteriorCells(minX, minZ, width, height));

            int stockpileCells = 0;
            try
            {
                Zone_Stockpile stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager);
                map.zoneManager.RegisterZone(stockpile);
                for (int x = Math.Max(minX + 1, minX + width - 5); x < minX + width - 1; x++)
                {
                    for (int z = minZ + 1; z < Math.Min(minZ + 4, minZ + height - 1); z++)
                    {
                        IntVec3 cell = new IntVec3(x, 0, z);
                        if (map.zoneManager.ZoneAt(cell) == null)
                        {
                            stockpile.AddCell(cell);
                            stockpileCells++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] stockpile blueprint failed: " + ex.Message);
            }

            lastStarterBlueprintTick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            message = "前期基地蓝图拍好了：建筑/地板 " + placed + " 处、仓库区 " + stockpileCells + " 格。缺材会显示红色，搬运工补料后就能建。";
            ShowBubble(companion, message);
            AddChat("系统：" + message);
            return true;
        }

        private static List<IntVec3> InteriorCells(int minX, int minZ, int width, int height)
        {
            List<IntVec3> cells = new List<IntVec3>();
            for (int x = 1; x < width - 1; x++)
            {
                for (int z = 1; z < height - 1; z++)
                {
                    cells.Add(new IntVec3(minX + x, 0, minZ + z));
                }
            }
            cells.Sort(delegate(IntVec3 a, IntVec3 b)
            {
                int da = Math.Abs(a.x - (minX + width / 2)) + Math.Abs(a.z - (minZ + height / 2));
                int db = Math.Abs(b.x - (minX + width / 2)) + Math.Abs(b.z - (minZ + height / 2));
                return da.CompareTo(db);
            });
            return cells;
        }

        private static int TryPlaceFurniture(Map map, ThingDef def, ThingDef stuff, List<IntVec3> cells)
        {
            if (def == null || cells == null) return 0;
            for (int i = 0; i < cells.Count; i++)
            {
                if (PlaceBlueprint(map, def, cells[i], def.MadeFromStuff ? stuff : null)) return 1;
            }
            return 0;
        }

        private static bool PlaceBlueprint(Map map, BuildableDef def, IntVec3 cell, ThingDef stuff)
        {
            return PlaceBlueprint(map, def, cell, stuff, Rot4.North);
        }

        private static bool PlaceBlueprint(Map map, BuildableDef def, IntVec3 cell, ThingDef stuff, Rot4 rotation)
        {
            if (map == null || def == null || !cell.InBounds(map)) return false;
            if (!def.BuildableByPlayer || !def.IsResearchFinished) return false;
            AcceptanceReport report = GenConstruct.CanPlaceBlueprintAt(def, cell, rotation, map, false, null, null, stuff);
            if (!report.Accepted) return false;
            return GenConstruct.PlaceBlueprintForBuild(def, cell, map, rotation, Faction.OfPlayer, stuff) != null;
        }

        private static ThingDef ChooseBlueprintStuff(ThingDef def, Map map)
        {
            if (def == null || !def.MadeFromStuff) return null;
            ThingDef best = null;
            int bestCount = -1;
            foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefs)
            {
                if (thing == null || !thing.IsStuff || thing.stuffProps == null || thing.stuffProps.categories == null) continue;
                if (def.stuffCategories != null && def.stuffCategories.Count > 0 && !thing.stuffProps.categories.Any(c => def.stuffCategories.Contains(c))) continue;
                int count = map.resourceCounter == null ? 0 : map.resourceCounter.GetCount(thing);
                if (count > bestCount)
                {
                    best = thing;
                    bestCount = count;
                }
            }
            if (best == null) best = ThingDefOf.WoodLog;
            return best;
        }

        private static bool FindStarterBaseSite(Map map, IntVec3 near, int width, int height, ThingDef wall, ThingDef door, ThingDef stuff, out IntVec3 origin)
        {
            origin = IntVec3.Invalid;
            for (int radius = 0; radius <= 35; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (radius > 0 && Math.Abs(dx) != radius && Math.Abs(dz) != radius) continue;
                        IntVec3 candidate = new IntVec3(near.x + dx - width / 2, 0, near.z + dz - height / 2);
                        if (CanUseStarterSite(map, candidate, width, height, wall, door, stuff))
                        {
                            origin = candidate;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static bool CanUseStarterSite(Map map, IntVec3 origin, int width, int height, ThingDef wall, ThingDef door, ThingDef stuff)
        {
            int doorX = origin.x + width / 2;
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    IntVec3 cell = new IntVec3(origin.x + x, 0, origin.z + z);
                    if (!cell.InBounds(map) || cell.Fogged(map) || cell.GetEdifice(map) != null) return false;
                    if (x == 0 || x == width - 1 || z == 0 || z == height - 1)
                    {
                        ThingDef def = (z == 0 && x == doorX) ? door : wall;
                        if (!GenConstruct.CanBuildOnTerrain(def, cell, map, Rot4.North, null)) return false;
                    }
                }
            }
            return true;
        }
    }
}
