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
        // 玩家通过聊天指定的建材 DefName（为空则自动挑）。拍完蓝图后清空。
        private static string forcedBlueprintStuff = null;
        // 本次拍蓝图时关于材料的提示（指定材料没货、改用别的等），拍完统一告诉玩家一次。
        private static string blueprintStuffNote = null;
        // 泛指“石砖”时用这个标记，实际按库存挑地图上最多的那种石砖。
        private const string AnyStoneBlocks = "@StoneBlocks";
        // 一张蓝图大致需要的材料量：低于这个数就认为“不够用”，优先换别的材料。
        private const int BlueprintStuffEnough = 150;
        // 正在记录的这一批蓝图（只在 RunWithBlueprintStuff 期间不为空）和上一批，用于“撤销”。
        // 按“地图+格子+建筑类型”记录：蓝图开工后会被同位置的框架替换，存 Thing 引用会丢。
        private class PlacedBlueprintRecord
        {
            public Map map;
            public IntVec3 cell;
            public BuildableDef def;
        }
        private static List<PlacedBlueprintRecord> recordingBlueprints = null;
        private static List<PlacedBlueprintRecord> lastBlueprintBatch = null;

        // 把中文材料名解析成 ThingDef（材料用的 defName）。返回 null 表示没指定。
        // 只匹配完整的材料词，避免“布置/布局”被当成布、“金属”被当成金子。
        public static string ResolveBlueprintStuffName(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            // 顺序很重要：先匹配更具体的
            if (ContainsAny(text, "塑钢")) return "Plasteel";
            if (ContainsAny(text, "玻璃")) return "Glass"; // 原版没有玻璃，装了相关 Mod 才生效；找不到会自动换别的材料
            if (ContainsAny(text, "玉石", "翡翠", "玉制", "用玉")) return "Jade";
            if (ContainsAny(text, "花岗岩")) return "BlocksGranite";
            if (ContainsAny(text, "大理石")) return "BlocksMarble";
            if (ContainsAny(text, "石灰岩")) return "BlocksLimestone";
            if (ContainsAny(text, "砂岩")) return "BlocksSandstone";
            if (ContainsAny(text, "板岩")) return "BlocksSlate";
            if (ContainsAny(text, "石砖", "石头", "石块", "石材", "砖石", "石制", "石质", "石墙", "用石")) return AnyStoneBlocks;
            if (ContainsAny(text, "钢铁", "钢材", "钢制", "钢墙", "用钢")) return "Steel";
            if (ContainsAny(text, "木头", "木材", "木料", "木制", "木质", "木板", "原木", "木墙", "木屋", "用木")) return "WoodLog";
            if (ContainsAny(text, "布料", "织物", "布制", "用布")) return "Cloth";
            if (ContainsAny(text, "白银", "银子", "银制", "银质", "用银")) return "Silver";
            if (ContainsAny(text, "黄金", "金子", "金制", "金质", "用金")) return "Gold";
            if (ContainsAny(text, "铀")) return "Uranium";
            return null;
        }

        // AI 动作里 stuff 字段的短写法（整个字段完全等于这些字时才认）。
        public static string ResolveShortStuffToken(string token)
        {
            switch (token)
            {
                case "木": case "木头": case "wood": case "Wood": return "WoodLog";
                case "钢": case "钢铁": case "steel": case "Steel": return "Steel";
                case "石": case "石砖": case "stone": case "Stone": return AnyStoneBlocks;
                case "塑钢": return "Plasteel";
                case "玻璃": return "Glass";
                case "玉": return "Jade";
                case "银": return "Silver";
                case "金": return "Gold";
                case "布": return "Cloth";
                case "铀": return "Uranium";
                default: return null;
            }
        }

        private static bool ContainsAny(string text, params string[] words)
        {
            for (int i = 0; i < words.Length; i++)
            {
                if (text.Contains(words[i])) return true;
            }
            return false;
        }

        // 统一入口：带着指定材料执行一次拍蓝图，无论成功、失败还是抛异常都会清掉指定材料，
        // 并把材料提示（例如“没有钢铁，改用木头”）告诉玩家一次。
        private bool RunWithBlueprintStuff(string stuffName, Func<bool> plan)
        {
            forcedBlueprintStuff = stuffName;
            blueprintStuffNote = null;
            recordingBlueprints = new List<PlacedBlueprintRecord>();
            try
            {
                return plan();
            }
            finally
            {
                // 记下这一批拍下的蓝图，方便玩家说“撤销”时一键清掉。
                if (recordingBlueprints != null && recordingBlueprints.Count > 0) lastBlueprintBatch = recordingBlueprints;
                recordingBlueprints = null;
                forcedBlueprintStuff = null;
                string note = blueprintStuffNote;
                blueprintStuffNote = null;
                if (!string.IsNullOrEmpty(note)) AddChat("系统：" + note);
            }
        }

        private static void NoteBlueprintStuff(string note)
        {
            if (string.IsNullOrEmpty(blueprintStuffNote)) blueprintStuffNote = note;
        }

        private static bool StuffFitsDef(ThingDef stuff, ThingDef def)
        {
            if (stuff == null || !stuff.IsStuff || stuff.stuffProps == null || stuff.stuffProps.categories == null) return false;
            if (def.stuffCategories == null || def.stuffCategories.Count == 0) return true;
            return stuff.stuffProps.categories.Any(c => def.stuffCategories.Contains(c));
        }

        private static int StuffCount(Map map, ThingDef stuff)
        {
            if (map == null || map.resourceCounter == null || stuff == null) return 0;
            return map.resourceCounter.GetCount(stuff);
        }

        // 解析玩家指定的材料：泛指石砖时挑库存最多的一种；返回 null 表示不可用。
        private static ThingDef ResolveForcedStuff(ThingDef def, Map map)
        {
            if (string.IsNullOrEmpty(forcedBlueprintStuff)) return null;
            if (forcedBlueprintStuff == AnyStoneBlocks)
            {
                ThingDef best = null;
                int bestCount = 0;
                foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefs)
                {
                    if (thing == null || thing.defName == null || !thing.defName.StartsWith("Blocks")) continue;
                    if (!StuffFitsDef(thing, def)) continue;
                    int c = StuffCount(map, thing);
                    if (c > bestCount) { best = thing; bestCount = c; }
                }
                if (best == null) NoteBlueprintStuff("仓库里没有石砖（要先在石匠台把石块切成石砖），这次改用别的材料。");
                return best;
            }
            ThingDef forced = DefDatabase<ThingDef>.GetNamedSilentFail(forcedBlueprintStuff);
            if (forced == null) return null;
            if (!StuffFitsDef(forced, def)) return null; // 这个建筑不能用该材料（比如床不能用石砖），静默换别的
            int count = StuffCount(map, forced);
            if (count <= 0)
            {
                NoteBlueprintStuff("仓库里没有" + forced.LabelCap + "，这次改用别的材料。");
                return null;
            }
            if (count < BlueprintStuffEnough)
                NoteBlueprintStuff(forced.LabelCap + "只有 " + count + " 个，可能不够整张蓝图用，缺的部分会显示缺料。");
            return forced;
        }

        public bool PlanStarterBase(out string message)
        {
            message = "";
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Map == null)
            {
                message = "先绑定一个 AI 小人，我才能拍基地蓝图。";
                return false;
            }
            // 冷却只在“附近确实还有蓝图/框架在建”时才生效；如果玩家把蓝图取消了，就允许立刻重拍。
            if (Find.TickManager != null && Find.TickManager.TicksGame - lastStarterBlueprintTick < 6000
                && HasPendingBlueprintsNear(companion))
            {
                message = "附近还有没建完的蓝图，等它建好或取消后再规划下一张。";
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
            Thing placed = GenConstruct.PlaceBlueprintForBuild(def, cell, map, rotation, Faction.OfPlayer, stuff);
            if (placed != null && recordingBlueprints != null)
                recordingBlueprints.Add(new PlacedBlueprintRecord { map = map, cell = placed.Position, def = def });
            return placed != null;
        }

        // 撤销 AI 最近一次拍下的蓝图：还没开工的蓝图直接删，已经开工的框架按“取消”处理（材料会掉出来）。
        // 已经建成的建筑不动。
        public bool UndoLastBlueprints(out string message)
        {
            List<PlacedBlueprintRecord> batch = lastBlueprintBatch;
            lastBlueprintBatch = null;
            if (batch == null || batch.Count == 0)
            {
                message = "最近没有我拍的蓝图可以撤销。";
                return false;
            }
            int removed = 0;
            for (int i = 0; i < batch.Count; i++)
            {
                PlacedBlueprintRecord r = batch[i];
                if (r == null || r.map == null || r.def == null || !r.cell.InBounds(r.map)) continue;
                List<Thing> things = r.map.thingGrid.ThingsListAt(r.cell);
                for (int j = things.Count - 1; j >= 0; j--)
                {
                    Thing t = things[j];
                    if (t == null || t.Destroyed || t.Faction != Faction.OfPlayer) continue;
                    if (!(t is Blueprint) && !(t is Frame)) continue;
                    if (t.def == null || t.def.entityDefToBuild != r.def) continue;
                    t.Destroy(DestroyMode.Cancel);
                    removed++;
                }
            }
            message = removed > 0 ? "已经撤销刚才拍的 " + removed + " 个蓝图。" : "刚才的蓝图已经建好或被清掉了，没有可撤销的。";
            return removed > 0;
        }

        // AI 小人附近是否还有没建完的蓝图/框架（玩家取消蓝图后这里会变 false）。
        private static bool HasPendingBlueprintsNear(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return false;
            Map map = pawn.Map;
            IntVec3 center = pawn.Position;
            List<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                Thing t = blueprints[i];
                if (t != null && !t.Destroyed && t.Position.DistanceTo(center) <= 40f) return true;
            }
            List<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                Thing t = frames[i];
                if (t != null && !t.Destroyed && t.Position.DistanceTo(center) <= 40f) return true;
            }
            return false;
        }

        private static ThingDef ChooseBlueprintStuff(ThingDef def, Map map)
        {
            if (def == null || !def.MadeFromStuff) return null;
            // 若玩家指定了建材，且该材料适用于此建筑、仓库里也有货，就用它。
            ThingDef forced = ResolveForcedStuff(def, map);
            if (forced != null) return forced;
            // 优先用便宜、常用的建材：木头优先，其次按市场价值从低到高（缺货的跳过），
            // 数量只作为同价位里的次要参考。只有“够用”（≥ BlueprintStuffEnough）的材料才优先；
            // 都不够时选库存最多的，避免只有 1 根木头也选木头、导致整张蓝图缺料。
            ThingDef wood = ThingDefOf.WoodLog;
            List<ThingDef> candidates = new List<ThingDef>();
            foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefs)
            {
                if (!StuffFitsDef(thing, def)) continue;
                if (StuffCount(map, thing) <= 0) continue; // 仓库里没有的就不作为候选
                candidates.Add(thing);
            }
            if (candidates.Count == 0) return StuffFitsDef(wood, def) ? wood : GenStuff.DefaultStuffFor(def); // 兜底，后续会显示缺料
            if (candidates.Contains(wood) && StuffCount(map, wood) >= BlueprintStuffEnough) return wood;
            List<ThingDef> enough = candidates.Where(t => StuffCount(map, t) >= BlueprintStuffEnough).ToList();
            if (enough.Count > 0)
            {
                enough.Sort((a, b) =>
                {
                    float va = a.BaseMarketValue;
                    float vb = b.BaseMarketValue;
                    if (Math.Abs(va - vb) > 0.001f) return va.CompareTo(vb); // 便宜优先
                    return StuffCount(map, b).CompareTo(StuffCount(map, a)); // 同价时数量多的优先
                });
                return enough[0];
            }
            // 都不够：选库存最多的；同数量时便宜优先。
            candidates.Sort((a, b) =>
            {
                int c = StuffCount(map, b).CompareTo(StuffCount(map, a));
                if (c != 0) return c;
                return a.BaseMarketValue.CompareTo(b.BaseMarketValue);
            });
            return candidates[0];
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
