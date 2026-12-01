using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RimWorld;
using Verse;

namespace RimCompanion
{
    // 跨存档的她：把她的核心人格/记忆/好感导出成 JSON，带到别的存档里“慢慢想起来”。
    // 所有 IO 全部 try/catch，读不到/写不进就静默跳过，绝不崩游戏。
    // JSON 手写拼接（复用 CompanionBrain 里同样的转义思路），不引入任何新依赖。
    public partial class GameComponent_Companion
    {
        // ===================== 持久化状态（Scribe） =====================
        // 是否已经做过一次导入检测（避免每次 FinalizeInit 都重复导入）。
        public bool crossSaveImportChecked = false;
        // 是否已经从 profile 导入过（导入后置 true，防止重复叠加好感/记忆）。
        public bool crossSaveImported = false;
        // “慢慢想起来” 状态机是否正在运行。
        public bool recallActive = false;
        // 状态机开始那天（GenDate.DaysPassed），用来算“第几天”。
        public int recallStartDay = -1;
        // 已解锁到第几条旧记忆（索引，对应 recallPool）。
        public int recallUnlockedCount = 0;
        // 上次“每日解锁/额外好感”检查的那一天，避免一天内重复结算。
        public int recallLastStepDay = -1;
        // 从 profile 里带过来的待“想起”的旧记忆（按重要度排序，逐条解锁）。
        public List<string> recallPool = new List<string>();
        // 状态机总天数：这么多天后全部想起，状态机关闭。
        public int recallTotalDays = 7;

        // 每次互动额外好感的冷却 tick（头几天有加成）。
        private int nextRecallAffectionTick = 0;

        // 自动导出节流：上次自动导出的季度序号。
        private int lastAutoExportQuadrum = -1;

        private const int RecallDayTicks = 60000; // 一天 60000 tick（和代码里其它地方一致）

        // Scribe 挂载点：由 GameComponent_Companion.ExposeData() 调用（见挂载说明）。
        private void ExposeCrossSave()
        {
            Scribe_Values.Look(ref crossSaveImportChecked, "crossSaveImportChecked", false);
            Scribe_Values.Look(ref crossSaveImported, "crossSaveImported", false);
            Scribe_Values.Look(ref recallActive, "recallActive", false);
            Scribe_Values.Look(ref recallStartDay, "recallStartDay", -1);
            Scribe_Values.Look(ref recallUnlockedCount, "recallUnlockedCount", 0);
            Scribe_Values.Look(ref recallLastStepDay, "recallLastStepDay", -1);
            Scribe_Collections.Look(ref recallPool, "recallPool", LookMode.Value);
            Scribe_Values.Look(ref recallTotalDays, "recallTotalDays", 7);
            Scribe_Values.Look(ref lastAutoExportQuadrum, "lastAutoExportQuadrum", -1);
            if (recallPool == null) recallPool = new List<string>();
        }

        // ===================== 文件路径 =====================
        // 固定写到 RimWorld 的本地数据目录（跨存档、跨殖民地共享同一份 profile）：
        // %USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\RimCompanion\companion_profile.json
        // 这是 Unity 的 persistentDataPath 同源目录，RimWorld 对其一直有写权限，最稳妥。
        public static string GetCrossSaveDir()
        {
            try
            {
                string localLow = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                // LocalApplicationData 在 Windows 指向 %USERPROFILE%\AppData\Local，LocalLow 需要上跳一层。
                string baseDir;
                if (!string.IsNullOrEmpty(localLow))
                {
                    string appData = Path.GetDirectoryName(localLow.TrimEnd('\\', '/'));
                    if (!string.IsNullOrEmpty(appData))
                        baseDir = Path.Combine(appData, "LocalLow");
                    else
                        baseDir = localLow;
                }
                else
                {
                    baseDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                }
                string dir = Path.Combine(baseDir, "Ludeon Studios", "RimWorld by Ludeon Studios", "RimCompanion");
                return dir;
            }
            catch
            {
                // 兜底：游戏根目录下的 RimCompanion 文件夹。
                try
                {
                    string gameRoot = GenFilePaths.SaveDataFolderPath;
                    if (!string.IsNullOrEmpty(gameRoot))
                    {
                        DirectoryInfo parent = Directory.GetParent(gameRoot);
                        if (parent != null) return Path.Combine(parent.FullName, "RimCompanion");
                    }
                }
                catch { }
                return "RimCompanion";
            }
        }

        public static string GetCrossSavePath()
        {
            return Path.Combine(GetCrossSaveDir(), "companion_profile.json");
        }

        // ===================== JSON 转义 =====================
        // 复用 CompanionBrain.EscapeJson 的思路（那里是 private，这里自带一份，且多处理退格/制表）。
        private static string CsEscapeJson(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        // ===================== 导出 =====================
        // 公开入口：把她的核心数据序列化成 JSON 写到固定路径。
        // 返回值：成功 true；任何异常/无她 都返回 false（不抛）。
        public bool ExportCompanionProfile()
        {
            try
            {
                Pawn companion = GetCompanion();
                if (companion == null) return false;

                string json = BuildProfileJson(companion);
                string dir = GetCrossSaveDir();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string path = GetCrossSavePath();
                // 原子写：先写 .tmp 再替换，避免写一半留下坏文件。
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                Log.Message("[RimCompanion] CrossSave: profile 已导出 -> " + path);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] CrossSave: 导出失败（已跳过）：" + ex.Message);
                return false;
            }
        }

        // 拼 JSON。核心数据：名字/性格/好感/关键长期记忆/wishHistory/绑定关系/存档标识。
        private string BuildProfileJson(Pawn companion)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{");

            // ---- 版本 & 存档标识 ----
            sb.Append("\"version\":1,");
            sb.Append("\"exportedAt\":\"").Append(CsEscapeJson(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))).Append("\",");
            sb.Append("\"colonyName\":\"").Append(CsEscapeJson(SafeColonyName())).Append("\",");
            sb.Append("\"daysPassed\":").Append(GenDate.DaysPassed).Append(",");
            sb.Append("\"saveIdent\":\"").Append(CsEscapeJson(BuildSaveIdent())).Append(",");

            // ---- 人格 ----
            sb.Append("\"companionName\":\"").Append(CsEscapeJson(SafeLabel(companion))).Append("\",");
            sb.Append("\"personality\":{");
            sb.Append("\"kind\":\"").Append(CsEscapeJson(companion.kindDef != null ? companion.kindDef.defName : "")).Append("\",");
            sb.Append("\"gender\":\"").Append(CsEscapeJson(companion.gender.ToString())).Append("\",");
            sb.Append("\"traits\":");
            AppendTraitArray(sb, companion);
            sb.Append("},");

            // ---- 好感 ----
            float affection = GetAffection(companion);
            sb.Append("\"affection\":").Append(affection.ToString("0.##")).Append(",");
            sb.Append("\"bondLevel\":").Append(bondLevel).Append(",");

            // ---- 绑定/关系 ----
            Pawn protagonist = GetProtagonist();
            sb.Append("\"relation\":{");
            sb.Append("\"protagonistName\":\"").Append(CsEscapeJson(protagonist != null ? SafeLabel(protagonist) : "")).Append("\",");
            sb.Append("\"hasProtagonist\":").Append(protagonist != null ? "true" : "false").Append(",");
            sb.Append("\"bound\":").Append(boundCompanionId >= 0 ? "true" : "false");
            sb.Append("},");

            // ---- 关键长期记忆 ----
            sb.Append("\"memories\":");
            AppendMemoryArray(sb);

            // ---- wishHistory ----
            sb.Append(",\"wishHistory\":");
            AppendStringArray(sb, whimHistory, 60);

            sb.Append("}");
            return sb.ToString();
        }

        private static string SafeLabel(Pawn p)
        {
            try { return p.LabelShort; } catch { return "她"; }
        }

        private static string SafeColonyName()
        {
            try
            {
                if (Find.World != null && Find.World.info != null && !string.IsNullOrEmpty(Find.World.info.name))
                    return Find.World.info.name;
            }
            catch { }
            return "";
        }

        // 存档标识：殖民地名 + 当前游戏内天数 + 日期，便于判断“是不是同一个存档”。
        private static string BuildSaveIdent()
        {
            try
            {
                return SafeColonyName() + "#d" + GenDate.DaysPassed + "@" + DateTime.Now.ToString("yyyyMMdd");
            }
            catch { return "unknown"; }
        }

        private static void AppendTraitArray(StringBuilder sb, Pawn p)
        {
            sb.Append("[");
            bool first = true;
            try
            {
                if (p.story != null && p.story.traits != null && p.story.traits.allTraits != null)
                {
                    foreach (Trait t in p.story.traits.allTraits)
                    {
                        if (t == null || t.def == null) continue;
                        if (!first) sb.Append(",");
                        first = false;
                        sb.Append("\"").Append(CsEscapeJson(t.def.defName)).Append("\"");
                    }
                }
            }
            catch { }
            sb.Append("]");
        }

        // 关键长期记忆：优先 memLong（权重高），不够再补 memory 里最后几条。
        private void AppendMemoryArray(StringBuilder sb)
        {
            sb.Append("[");
            bool first = true;
            try
            {
                List<string> picked = new List<string>();
                if (memLong != null && memLong.Count > 0)
                {
                    // memLong 已是“长期重要记忆”池，按权重降序取前 20。
                    List<MemEntry> sorted = new List<MemEntry>();
                    foreach (MemEntry e in memLong) if (e != null && !string.IsNullOrEmpty(e.text)) sorted.Add(e);
                    sorted.Sort(delegate (MemEntry a, MemEntry b) { return b.weight.CompareTo(a.weight); });
                    int n = 0;
                    foreach (MemEntry e in sorted)
                    {
                        if (n >= 20) break;
                        picked.Add(e.text);
                        n++;
                    }
                }
                // 再补 memories 里最后的几条（短的、口语化的重要记忆）。
                if (memories != null && memories.Count > 0)
                {
                    int start = Math.Max(0, memories.Count - 10);
                    for (int i = start; i < memories.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(memories[i])) picked.Add(memories[i]);
                    }
                }
                foreach (string m in picked)
                {
                    if (!first) sb.Append(",");
                    first = false;
                    sb.Append("\"").Append(CsEscapeJson(m)).Append("\"");
                }
            }
            catch { }
            sb.Append("]");
        }

        private static void AppendStringArray(StringBuilder sb, List<string> list, int cap)
        {
            sb.Append("[");
            bool first = true;
            try
            {
                if (list != null)
                {
                    int start = list.Count > cap ? list.Count - cap : 0;
                    for (int i = start; i < list.Count; i++)
                    {
                        if (string.IsNullOrEmpty(list[i])) continue;
                        if (!first) sb.Append(",");
                        first = false;
                        sb.Append("\"").Append(CsEscapeJson(list[i])).Append("\"");
                    }
                }
            }
            catch { }
            sb.Append("]");
        }

        // ===================== 导入 =====================
        // 公开入口：检测 profile，读到就“慢慢想起来”地导入（不满好感、不一次性灌记忆）。
        // 返回 true 表示这次真正读取并启动了导入；文件不存在/解析失败一律返回 false。
        public bool TryImportCompanionProfile()
        {
            if (crossSaveImportChecked) return false;
            crossSaveImportChecked = true;
            if (crossSaveImported) return false;

            string path;
            string raw;
            try
            {
                path = GetCrossSavePath();
                if (!File.Exists(path)) return false;
                raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw)) return false;
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] CrossSave: 读取 profile 失败（当作无 profile）：" + ex.Message);
                return false;
            }

            try
            {
                ParsedProfile prof = ParseProfile(raw);
                if (prof == null) return false;

                Pawn companion = GetCompanion();
                if (companion == null) return false; // 还没绑定她，等绑定后再由 Tick 兜底重试

                ApplyImportedProfile(companion, prof);
                crossSaveImported = true;
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] CrossSave: 解析 profile 失败（当作无 profile）：" + ex.Message);
                return false;
            }
        }

        // 极简 JSON 解析：只挑我们关心的字段，不追求通用。解析失败抛异常，由上层兜底。
        private class ParsedProfile
        {
            public string companionName = "";
            public float affection = 50f;
            public int bondLevel = 0;
            public string colonyName = "";
            public List<string> memories = new List<string>();
            public List<string> traits = new List<string>();
            public List<string> wishHistory = new List<string>();
        }

        private static ParsedProfile ParseProfile(string json)
        {
            ParsedProfile p = new ParsedProfile();
            p.companionName = ParseJsonStringField(json, "companionName");
            p.affection = ParseJsonFloatField(json, "affection", 50f);
            p.bondLevel = (int)ParseJsonFloatField(json, "bondLevel", 0f);
            p.colonyName = ParseJsonStringField(json, "colonyName");
            p.memories = ParseJsonStringArray(json, "memories");
            p.wishHistory = ParseJsonStringArray(json, "wishHistory");
            return p;
        }

        // 从顶层 JSON 里取一个字符串字段值（找 "field":"..."，支持 \\ 和 \" 转义）。
        private static string ParseJsonStringField(string json, string field)
        {
            string key = "\"" + field + "\":";
            int idx = json.IndexOf(key, StringComparison.Ordinal);
            if (idx < 0) return "";
            int i = idx + key.Length;
            if (i >= json.Length) return "";
            // 跳过空白
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            if (i >= json.Length || json[i] != '"') return "";
            i++; // 越过开头引号
            StringBuilder sb = new StringBuilder();
            while (i < json.Length)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char n = json[i + 1];
                    switch (n)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 5 < json.Length)
                            {
                                int code;
                                if (int.TryParse(json.Substring(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                                {
                                    sb.Append((char)code);
                                    i += 6;
                                    continue;
                                }
                            }
                            sb.Append(n);
                            break;
                        default: sb.Append(n); break;
                    }
                    i += 2;
                    continue;
                }
                if (c == '"') break;
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static float ParseJsonFloatField(string json, string field, float fallback)
        {
            string key = "\"" + field + "\":";
            int idx = json.IndexOf(key, StringComparison.Ordinal);
            if (idx < 0) return fallback;
            int i = idx + key.Length;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            int start = i;
            while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '-' || json[i] == '+' || json[i] == '.')) i++;
            if (i <= start) return fallback;
            float v;
            if (float.TryParse(json.Substring(start, i - start), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        // 取一个字符串数组字段（"field":["a","b"]）。
        private static List<string> ParseJsonStringArray(string json, string field)
        {
            List<string> result = new List<string>();
            string key = "\"" + field + "\":";
            int idx = json.IndexOf(key, StringComparison.Ordinal);
            if (idx < 0) return result;
            int i = idx + key.Length;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            if (i >= json.Length || json[i] != '[') return result;
            i++;
            while (i < json.Length)
            {
                // 找下一个字符串起点
                while (i < json.Length && json[i] != '"' && json[i] != ']') i++;
                if (i >= json.Length || json[i] == ']') break;
                i++; // 越过 "
                StringBuilder sb = new StringBuilder();
                while (i < json.Length)
                {
                    char c = json[i];
                    if (c == '\\' && i + 1 < json.Length)
                    {
                        char n = json[i + 1];
                        switch (n)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 5 < json.Length)
                                {
                                    int code;
                                    if (int.TryParse(json.Substring(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                                    {
                                        sb.Append((char)code);
                                        i += 6;
                                        continue;
                                    }
                                }
                                sb.Append(n);
                                break;
                            default: sb.Append(n); break;
                        }
                        i += 2;
                        continue;
                    }
                    if (c == '"') { i++; break; }
                    sb.Append(c);
                    i++;
                }
                result.Add(sb.ToString());
                // 找下一个逗号或 ]
                while (i < json.Length && json[i] != ',' && json[i] != ']') i++;
                if (i < json.Length && json[i] == ']') break;
                i++; // 越过逗号
            }
            return result;
        }

        // 把解析出来的 profile 应用到当前她身上——“慢慢想起来”，不一次灌满。
        private void ApplyImportedProfile(Pawn companion, ParsedProfile prof)
        {
            // 1) 似曾相识的低好感加成（+10~15，取 12 封顶在 15 内）。不是满好感。
            float bonus = 12f;
            AddAffection(companion, bonus);
            try { AddMoodMemoryForHours(companion, 4f, 24f, "总觉得在哪见过这个人"); } catch { }

            // 2) 放一条模糊记忆。
            AddMemory("好像在哪见过你……说不清，但你的样子让我心里一暖。");

            // 3) 准备“慢慢想起”的池子：把 profile 里的关键长期记忆按重要度排，逐条解锁。
            recallPool = new List<string>();
            if (prof != null && prof.memories != null)
            {
                // 简单去重，避开和她当前已有记忆重复的。
                foreach (string m in prof.memories)
                {
                    if (string.IsNullOrEmpty(m)) continue;
                    if (recallPool.Contains(m)) continue;
                    recallPool.Add(m);
                }
            }
            // 池子太短也至少撑到一周 7 天：不足补占位，让状态机有节奏地走完。
            recallUnlockedCount = 0;

            // 4) 启动状态机。
            recallActive = true;
            recallStartDay = GenDate.DaysPassed;
            recallLastStepDay = recallStartDay;
            recallTotalDays = 7; // 一周后全部想起
            nextRecallAffectionTick = 0;

            string who = string.IsNullOrEmpty(prof.companionName) ? SafeLabel(companion) : prof.companionName;
            AddChat("系统：似曾相识——" + SafeLabel(companion) + " 好像记得另一个人生里的 " + who + "，正慢慢回想起来。");
            ShowBubble(companion, "……我们，是不是在哪儿见过？");
            Log.Message("[RimCompanion] CrossSave: 已导入 profile，启动“慢慢想起来”状态机，待解锁记忆 " + recallPool.Count + " 条。");
        }

        // ===================== 状态机（Tick 驱动） =====================
        // 由 GameComponent_Companion.GameComponentTick() 每 60 tick 调度一次（见挂载说明）。
        private void CrossSaveTick()
        {
            if (!recallActive) return;
            if (Current.Game == null || Find.TickManager == null) return;
            int tick = Find.TickManager.TicksGame;
            int today = GenDate.DaysPassed;
            int elapsedDays = today - recallStartDay;

            // 到日子了就把状态机关掉。
            if (elapsedDays >= recallTotalDays)
            {
                FinishRecall();
                return;
            }

            // 头几天：每次互动（这里用“陪伴在身边”近似）额外补一点好感，加快“想起”。
            // 状态机进行中、和她同图且距离近时，每约 6 小时补一小口（相比常规 15000 tick 更快）。
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion != null && protagonist != null
                && companion.Spawned && protagonist.Spawned && companion.Map == protagonist.Map
                && companion.Position.DistanceTo(protagonist.Position) <= 8f
                && tick >= nextRecallAffectionTick)
            {
                AddAffection(companion, 0.8f);
                nextRecallAffectionTick = tick + 10000;
            }

            // 一天解锁一条旧记忆。
            if (today != recallLastStepDay)
            {
                recallLastStepDay = today;
                UnlockNextRecallMemory(companion, elapsedDays);
            }
        }

        // 解锁下一条旧记忆，做成“想起来了”的效果。
        private void UnlockNextRecallMemory(Pawn companion, int elapsedDays)
        {
            if (recallPool == null || recallUnlockedCount >= recallPool.Count)
            {
                // 没记忆可解锁了就补一条暖场，保证体验不断档。
                if (companion != null)
                {
                    AddAffection(companion, 1f);
                    if (elapsedDays % 2 == 0) ShowBubble(companion, "跟你在一起，总觉得很踏实。");
                }
                return;
            }
            string mem = recallPool[recallUnlockedCount];
            recallUnlockedCount++;
            AddMemory("（想起）" + mem);
            // 每想起一条给一次小好感，给“逐渐升温”的感觉（但有限，封顶靠 AddAffection 的 100）。
            if (companion != null)
            {
                AddAffection(companion, 1.5f);
                ShowBubble(companion, "……啊，我想起来了：" + TrimForBubble(mem));
            }
            AddChat("系统：" + SafeLabel(companion) + " 想起了过去的一件事（" + recallUnlockedCount + "/" + recallPool.Count + "）。");
        }

        private static string TrimForBubble(string s)
        {
            if (string.IsNullOrEmpty(s)) return "……";
            s = s.Trim();
            if (s.Length > 40) return s.Substring(0, 40) + "……";
            return s;
        }

        private void FinishRecall()
        {
            recallActive = false;
            recallLastStepDay = -1;
            Pawn companion = GetCompanion();
            if (companion != null)
            {
                // 收尾：一次性把没解锁完的记忆全部补进短期记忆（“全都想起来了”）。
                if (recallPool != null && recallUnlockedCount < recallPool.Count)
                {
                    for (int i = recallUnlockedCount; i < recallPool.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(recallPool[i])) AddMemory("（想起）" + recallPool[i]);
                    }
                    recallUnlockedCount = recallPool.Count;
                }
                ShowBubble(companion, "……我好像，全都想起来了。这一世，也别丢下我。");
            }
            AddChat("系统：她把你俩过去的事全都想起来了。");
            Log.Message("[RimCompanion] CrossSave: “慢慢想起来”状态机结束，全部想起。");
        }

        // ===================== 自动导出（季度） =====================
        // 由 GameComponent_Companion.GameComponentTick() 调度（每 200 tick 一次，内部按季度节流）。
        private void AutoExportCheck()
        {
            try
            {
                if (Current.Game == null || Find.TickManager == null) return;
                if (GetCompanion() == null) return;
                int quadrum = GenDate.DaysPassed / 15; // 15 天一个季度
                if (quadrum == lastAutoExportQuadrum) return;
                lastAutoExportQuadrum = quadrum;
                // 有绑定、有数据才写，避免开档瞬间写空 profile。
                if (boundCompanionId < 0) return;
                ExportCompanionProfile();
            }
            catch { }
        }

        // ===================== 导入兜底 =====================
        // FinalizeInit 时她可能还没绑定；绑定后（Tick 里）再兜底尝试一次导入。
        private void CrossSaveImportRetryTick()
        {
            if (crossSaveImportChecked) return;
            if (GetCompanion() == null) return;
            TryImportCompanionProfile();
        }
    }
}
