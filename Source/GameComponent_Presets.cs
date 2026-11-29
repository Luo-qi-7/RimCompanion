using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private class PresetBuildLine
        {
            public string DefName;
            public int X;
            public int Z;
            public int Rotation;
            public string Stuff;
        }

        private class PresetZoneLine
        {
            public string Kind;
            public int X1;
            public int Z1;
            public int X2;
            public int Z2;
        }

        private class PresetRoom
        {
            public string Id;
            public string Purpose;
            public int Width;
            public int Height;
            public bool HasFloorHash;
            public List<PresetBuildLine> Builds = new List<PresetBuildLine>();
            public List<PresetZoneLine> Zones = new List<PresetZoneLine>();
        }

        private static string PresetDirectory
        {
            get
            {
                string assembly = typeof(RimCompanionMod).Assembly.Location;
                string modRoot = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(assembly)));
                return Path.Combine(modRoot, "Presets");
            }
        }

        public static string MatchPresetName(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (string name in GetPresetNames())
            {
                if (text.IndexOf(name, StringComparison.CurrentCultureIgnoreCase) >= 0) return name;
            }
            return "";
        }

        public static List<string> GetPresetNames()
        {
            List<string> names = new List<string>();
            try
            {
                if (!Directory.Exists(PresetDirectory)) return names;
                foreach (string path in Directory.GetFiles(PresetDirectory, "*.txt"))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (!string.Equals(name, "README", StringComparison.OrdinalIgnoreCase)) names.Add(name);
                }
                names.Sort(StringComparer.CurrentCulture);
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] preset list failed: " + ex.Message);
            }
            return names;
        }

        public static List<string> GetBasePresetNames()
        {
            List<string> names = GetPresetNames();
            names.RemoveAll(n => n == "迷你集体监狱" || n == "集体监狱");
            int starting = names.IndexOf("开局小屋");
            if (starting > 0)
            {
                string name = names[starting];
                names.RemoveAt(starting);
                names.Insert(0, name);
            }
            return names;
        }

        public bool PlanPresetRoom(string presetName, out string message)
        {
            message = "";
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Map == null)
            {
                message = "先绑定一个 AI 小人，我才能拍房间蓝图。";
                return false;
            }

            string path = ResolvePresetPath(presetName);
            if (path == null)
            {
                List<string> names = GetPresetNames();
                message = "找不到这个房间预设。可用预设：" + string.Join("、", names.ToArray());
                return false;
            }

            PresetRoom room = ParsePreset(path);
            if (room == null || room.Builds.Count == 0)
            {
                message = "这个房间预设没有可建造的内容。";
                return false;
            }

            Map map = companion.Map;
            ThingDef wall = ThingDefOf.Wall;
            IntVec3 origin;
            if (!FindPresetSite(map, companion.Position, room.Width, room.Height, wall, out origin))
            {
                message = "附近找不到一块 " + room.Width + "×" + room.Height + " 的空地，先清一清石头或建筑吧。";
                return false;
            }

            int placed = 0;
            int skipped = 0;
            foreach (PresetBuildLine line in room.Builds)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(line.DefName);
                if (def == null) { skipped++; continue; }
                ThingDef stuff = null;
                if (!string.IsNullOrEmpty(line.Stuff) && line.Stuff != "-")
                    stuff = DefDatabase<ThingDef>.GetNamedSilentFail(line.Stuff);
                if (stuff == null && def.MadeFromStuff) stuff = ChooseBlueprintStuff(def, map);
                IntVec3 cell = new IntVec3(origin.x + line.X, 0, origin.z + line.Z);
                if (PlaceBlueprint(map, def, cell, stuff, new Rot4(line.Rotation % 4))) placed++;
                else skipped++;
            }

            if (room.HasFloorHash)
            {
                TerrainDef floor = DefDatabase<TerrainDef>.GetNamedSilentFail("WoodFloor");
                if (floor == null) floor = DefDatabase<TerrainDef>.GetNamedSilentFail("Concrete");
                if (floor != null)
                {
                    for (int x = 1; x < room.Width - 1; x++)
                    {
                        for (int z = 1; z < room.Height - 1; z++)
                        {
                            IntVec3 cell = new IntVec3(origin.x + x, 0, origin.z + z);
                            if (PlaceBlueprint(map, floor, cell, null, Rot4.North)) placed++;
                        }
                    }
                }
            }

            int zoneCells = ApplyPresetZones(map, room, origin);
            message = "「" + (string.IsNullOrEmpty(room.Purpose) ? room.Id : room.Purpose) + "」蓝图拍好了：建筑 " + placed + " 处";
            if (skipped > 0) message += "，跳过 " + skipped + " 处";
            if (zoneCells > 0) message += "，区域 " + zoneCells + " 格";
            message += "。缺材会显示红色，补料后就能建。";
            ShowBubble(companion, message);
            AddChat("系统：" + message);
            return true;
        }

        private static string ResolvePresetPath(string presetName)
        {
            if (string.IsNullOrEmpty(presetName)) return null;
            try
            {
                if (!Directory.Exists(PresetDirectory)) return null;
                string direct = Path.Combine(PresetDirectory, presetName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? presetName : presetName + ".txt");
                if (File.Exists(direct)) return direct;
                foreach (string path in Directory.GetFiles(PresetDirectory, "*.txt"))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (name.IndexOf(presetName, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                        presetName.IndexOf(name, StringComparison.CurrentCultureIgnoreCase) >= 0)
                        return path;
                }
            }
            catch { }
            return null;
        }

        private static PresetRoom ParsePreset(string path)
        {
            PresetRoom room = new PresetRoom();
            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0) continue;
                    if (parts[0] == "ROOM")
                    {
                        room.Id = GetField(parts, "id");
                        room.Purpose = GetField(parts, "purpose");
                    }
                    else if (parts[0] == "FOOTPRINT" && parts.Length >= 2)
                    {
                        string[] size = parts[1].Split('x');
                        if (size.Length == 2)
                        {
                            int.TryParse(size[0], out room.Width);
                            int.TryParse(size[1], out room.Height);
                        }
                    }
                    else if (parts[0] == "BUILD" && parts.Length >= 6)
                    {
                        PresetBuildLine build = new PresetBuildLine();
                        build.DefName = parts[1];
                        int.TryParse(parts[2], out build.X);
                        int.TryParse(parts[3], out build.Z);
                        int.TryParse(parts[4], out build.Rotation);
                        build.Stuff = parts.Length > 5 ? parts[5] : "-";
                        room.Builds.Add(build);
                    }
                    else if (parts[0] == "FLOOR_HASH")
                    {
                        room.HasFloorHash = true;
                    }
                    else if (parts[0] == "ZONE" && parts.Length >= 4)
                    {
                        PresetZoneLine zone = new PresetZoneLine();
                        zone.Kind = parts[1];
                        int.TryParse(parts[2], out zone.X1);
                        int.TryParse(parts[3], out zone.Z1);
                        zone.X2 = zone.X1;
                        zone.Z2 = zone.Z1;
                        if (parts.Length >= 6)
                        {
                            int.TryParse(parts[4], out zone.X2);
                            int.TryParse(parts[5], out zone.Z2);
                        }
                        room.Zones.Add(zone);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] preset parse failed: " + ex.Message);
                return null;
            }
            if (room.Width <= 0 || room.Height <= 0) return null;
            return room;
        }

        private static string GetField(string[] parts, string key)
        {
            foreach (string part in parts)
            {
                if (part.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return part.Substring(key.Length + 1);
            }
            return "";
        }

        private static bool FindPresetSite(Map map, IntVec3 near, int width, int height, ThingDef wall, out IntVec3 origin)
        {
            origin = IntVec3.Invalid;
            int totalWidth = width + 2;
            int totalHeight = height + 2;
            for (int radius = 0; radius <= 40; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (radius > 0 && Math.Abs(dx) != radius && Math.Abs(dz) != radius) continue;
                        IntVec3 candidate = new IntVec3(near.x + dx - totalWidth / 2, 0, near.z + dz - totalHeight / 2);
                        if (CanUsePresetSite(map, candidate, totalWidth, totalHeight, wall)) { origin = candidate; return true; }
                    }
                }
            }
            return false;
        }

        private static bool CanUsePresetSite(Map map, IntVec3 origin, int width, int height, ThingDef wall)
        {
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    IntVec3 cell = new IntVec3(origin.x + x, 0, origin.z + z);
                    if (!cell.InBounds(map) || cell.Fogged(map) || cell.GetEdifice(map) != null) return false;
                    if (x == 0 || x == width - 1 || z == 0 || z == height - 1)
                    {
                        if (wall != null && !GenConstruct.CanBuildOnTerrain(wall, cell, map, Rot4.North, null)) return false;
                    }
                }
            }
            return true;
        }

        private static int ApplyPresetZones(Map map, PresetRoom room, IntVec3 origin)
        {
            int count = 0;
            try
            {
                foreach (PresetZoneLine line in room.Zones)
                {
                    if (!string.Equals(line.Kind, "stockpile", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(line.Kind, "grow", StringComparison.OrdinalIgnoreCase)) continue;
                    int minX = Math.Min(line.X1, line.X2);
                    int maxX = Math.Max(line.X1, line.X2);
                    int minZ = Math.Min(line.Z1, line.Z2);
                    int maxZ = Math.Max(line.Z1, line.Z2);
                    for (int x = minX; x <= maxX; x++)
                    {
                        for (int z = minZ; z <= maxZ; z++)
                        {
                            IntVec3 cell = new IntVec3(origin.x + x, 0, origin.z + z);
                            if (!cell.InBounds(map) || map.zoneManager.ZoneAt(cell) != null) continue;
                            Zone zone = null;
                            if (string.Equals(line.Kind, "stockpile", StringComparison.OrdinalIgnoreCase))
                                zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager);
                            else
                                zone = new Zone_Growing(map.zoneManager);
                            map.zoneManager.RegisterZone(zone);
                            zone.AddCell(cell);
                            count++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] preset zone failed: " + ex.Message);
            }
            return count;
        }
    }
}
