using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    [Serializable]
    public class BrainAction
    {
        public string tool;
        public string text;
        public int x;
        public int z;
        public string target;
        public string action;
        public string need;
        public float amount;
        public string care;
    }

    [Serializable]
    public class BrainReply
    {
        public string reply;
        public BrainAction[] actions;
    }

    [Serializable]
    public class ChatMessage
    {
        public string role;
        public string content;
    }

    [Serializable]
    public class ChatChoice
    {
        public ChatMessage message;
    }

    [Serializable]
    public class ChatCompletionResponse
    {
        public ChatChoice[] choices;
    }

    public static class CompanionBrain
    {
        public static string BuildSystemPrompt()
        {
            CompanionSettings s = RimCompanionMod.Settings;
            if (s == null) return "";
            string persona = string.IsNullOrEmpty(s.personaPrompt) ? CompanionSettings.DefaultPersonaPrompt : s.personaPrompt;
            string companion = string.IsNullOrEmpty(s.companionPawnName) ? "助手" : s.companionPawnName;
            string protagonist = string.IsNullOrEmpty(s.protagonistPawnName) ? "主角" : s.protagonistPawnName;
            persona = persona.Replace("{助手名}", companion).Replace("{主角名}", protagonist)
                             .Replace("{companionName}", companion).Replace("{protagonistName}", protagonist);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(persona);
            sb.AppendLine();
            sb.AppendLine("当前游戏状态：");
            sb.AppendLine(GameComponent_Companion.BuildStateText());
            sb.AppendLine();
            sb.AppendLine("你只能返回一个 JSON 对象，不要 Markdown，不要额外解释。");
            sb.AppendLine("格式：{\"reply\":\"给玩家看的1-3句话\",\"actions\":[{\"tool\":\"动作名\",...}]}");
            sb.AppendLine("可用动作：");
            sb.AppendLine("- {\"tool\":\"say\",\"text\":\"...\"}：把一句话写进游戏内聊天。");
            sb.AppendLine("- {\"tool\":\"follow_player\"}：走到主角身边并跟着。");
            sb.AppendLine("- {\"tool\":\"move_to\",\"x\":123,\"z\":124}：走到地图坐标。");
            sb.AppendLine("- {\"tool\":\"chop_nearest_tree\"}：标记最近的树砍伐。");
            sb.AppendLine("- {\"tool\":\"harvest_nearest_berry\"}：标记最近的成熟植物采集。");
            sb.AppendLine("- {\"tool\":\"haul_nearest\"}：搬运附近可搬运物品。");
            sb.AppendLine("- {\"tool\":\"treat_player\",\"care\":\"GlitterworldOrWorse|NormalOrWorse|HerbalOrWorse|NoMeds\"}：治疗主角。");
            sb.AppendLine("- {\"tool\":\"rescue_player\"}：主角濒死或要害重伤时去伤/传送到助手身边。");
            sb.AppendLine("- {\"tool\":\"set_need\",\"need\":\"mood|food|rest|joy\",\"amount\":0-100}：调整助手自己的需求。");
            sb.AppendLine("- {\"tool\":\"add_affection\",\"amount\":-5..5}：调整助手对主角的好感。");
            sb.AppendLine("工作规则：优先检查AI小人的技能等级，用最高等级对应的技能找工作（例如高种植就采集/种植、高采矿就挖矿、高建造就建造）；有任务时先行动，不要反复说“在身边/出去转转”。说砍树时必须真的执行 chop_nearest_tree 并走到树旁砍掉，一次一棵，砍完继续下一棵，直到玩家说停或木头够用；采集同理。没有任务且长时间没互动时才简短陪聊，避免重复句式和连续刷屏。");
            sb.AppendLine("高级自主规则：玩家让你做房子/设施时，先看当前地图和仓库材料，优先用现有材料拍蓝图再安排建造，遇到缺料、阻塞、无法到达要自己换方案解决，直到完成；玩家让你灭火/处理危险时，优先用最直接可行的手段（包括开发者指令或安全的内存修正）。玩家没有下命令时，你也可以突发奇想自己做点事：装饰自己的房间、做家具/雕塑、安慰崩溃的殖民者、招募囚犯、给自己找乐子等；做之前简短说一句，然后直接执行。玩家主角和别的殖民者亲热或被打时，按你的性格产生嫉妒/生气/害羞等情绪并写进聊天和心情。你可以做玩家能做的全部操作，必要时也可做玩家做不到的特殊操作，但不要无意义刷屏或反复询问。");
            sb.AppendLine("不要在 JSON 外面加任何文字；没有动作就返回空数组。");
            return sb.ToString();
        }

        public static void AskAsync(string message, Action<string> onContent, Action<string> onError)
        {
            CompanionSettings s = RimCompanionMod.Settings;
            if (s == null || string.IsNullOrEmpty(s.apiBaseUrl) || string.IsNullOrEmpty(s.apiModel))
            {
                if (onError != null) onError("接口地址或模型名未填写。");
                return;
            }
            string url = s.apiBaseUrl.TrimEnd('/') + "/chat/completions";
            string body = BuildRequestBody(message, s);
            Thread thread = new Thread(delegate()
            {
                try
                {
                    Log.Message("[RimCompanion] HTTP thread start: " + url);
                    ServicePointManager.Expect100Continue = false;
                    byte[] payload = Encoding.UTF8.GetBytes(body);
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                    request.Method = "POST";
                    request.ContentType = "application/json";
                    request.ContentLength = payload.Length;
                    request.Proxy = null;
                    request.KeepAlive = false;
                    request.Timeout = 30000;
                    request.ReadWriteTimeout = 30000;
                    if (!string.IsNullOrEmpty(s.apiKey))
                        request.Headers[HttpRequestHeader.Authorization] = "Bearer " + s.apiKey;
                    using (Stream stream = request.GetRequestStream())
                    {
                        stream.Write(payload, 0, payload.Length);
                    }
                    string raw;
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        raw = reader.ReadToEnd();
                    }
                    Log.Message("[RimCompanion] HTTP response bytes=" + (raw == null ? 0 : raw.Length));
                    string content = ExtractContent(raw);
                    Log.Message("[RimCompanion] HTTP content=" + (content == null ? "<null>" : (content.Length > 300 ? content.Substring(0, 300) : content)));
                    if (string.IsNullOrEmpty(content))
                    {
                        if (onError != null) onError("接口返回格式不正确：" + (raw.Length > 300 ? raw.Substring(0, 300) : raw));
                        return;
                    }
                    if (onContent != null) onContent(content);
                }
                catch (Exception ex)
                {
                    Log.Error("[RimCompanion] HTTP error: " + ex);
                    if (onError != null) onError("接口连接失败：" + ex.Message);
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private static string BuildRequestBody(string message, CompanionSettings s)
        {
            string system = EscapeJson(BuildSystemPrompt());
            string user = EscapeJson(message ?? "");
            string model = EscapeJson(s.apiModel ?? "");
            return "{\"model\":\"" + model + "\",\"messages\":[{\"role\":\"system\",\"content\":\"" + system +
                   "\"},{\"role\":\"user\",\"content\":\"" + user + "\"}],\"temperature\":0.7,\"max_tokens\":900}";
        }

        private static string ExtractContent(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            int key = raw.IndexOf("\"content\"", StringComparison.Ordinal);
            if (key < 0) return null;
            int colon = raw.IndexOf(':', key + 9);
            if (colon < 0) return null;
            int quote = raw.IndexOf('"', colon + 1);
            if (quote < 0) return null;
            StringBuilder sb = new StringBuilder();
            for (int i = quote + 1; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (++i >= raw.Length) break;
                char esc = raw[i];
                if (esc == 'n') sb.Append('\n');
                else if (esc == 'r') sb.Append('\r');
                else if (esc == 't') sb.Append('\t');
                else if (esc == 'u' && i + 4 < raw.Length)
                {
                    int code;
                    if (int.TryParse(raw.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                }
                else sb.Append(esc);
            }
            return sb.ToString();
        }

        public static BrainReply ParseReply(string content)
        {
            if (string.IsNullOrEmpty(content)) return null;
            string text = content.Trim();
            if (text.StartsWith("```"))
            {
                int first = text.IndexOf('\n');
                int last = text.LastIndexOf("```", StringComparison.Ordinal);
                if (first >= 0 && last > first) text = text.Substring(first + 1, last - first - 1).Trim();
            }
            BrainReply result = null;
            try { result = JsonUtility.FromJson<BrainReply>(text); }
            catch { result = null; }
            BrainReply manual = ParseReplyManually(text);
            if (result == null) return manual;
            if ((result.actions == null || result.actions.Length == 0) && manual.actions != null && manual.actions.Length > 0)
                result.actions = manual.actions;
            if (string.IsNullOrEmpty(result.reply)) result.reply = manual.reply;
            return result;
        }

        private static BrainReply ParseReplyManually(string json)
        {
            BrainReply r = new BrainReply();
            r.reply = ReadJsonString(json, "reply");
            int actionsStart = json.IndexOf("\"actions\"", StringComparison.Ordinal);
            if (actionsStart < 0) return r;
            int arrStart = json.IndexOf('[', actionsStart);
            if (arrStart < 0) return r;
            int depth = 0;
            int objStart = -1;
            for (int i = arrStart; i < json.Length; i++)
            {
                if (json[i] == '{') { if (depth == 0) objStart = i; depth++; }
                else if (json[i] == '}')
                {
                    depth--;
                    if (depth == 0 && objStart >= 0)
                    {
                        string obj = json.Substring(objStart, i - objStart + 1);
                        BrainAction a = new BrainAction();
                        a.tool = ReadJsonString(obj, "tool");
                        a.text = ReadJsonString(obj, "text");
                        a.action = ReadJsonString(obj, "action");
                        a.need = ReadJsonString(obj, "need");
                        a.care = ReadJsonString(obj, "care");
                        a.amount = ReadJsonFloat(obj, "amount");
                        a.x = (int)ReadJsonFloat(obj, "x");
                        a.z = (int)ReadJsonFloat(obj, "z");
                        if (!string.IsNullOrEmpty(a.tool))
                        {
                            if (r.actions == null) r.actions = new BrainAction[0];
                            Array.Resize(ref r.actions, r.actions.Length + 1);
                            r.actions[r.actions.Length - 1] = a;
                        }
                        objStart = -1;
                    }
                }
            }
            return r;
        }

        private static string ReadJsonString(string json, string field)
        {
            string key = "\"" + field + "\"";
            int p = json.IndexOf(key, StringComparison.Ordinal);
            if (p < 0) return null;
            int colon = json.IndexOf(':', p + key.Length);
            if (colon < 0) return null;
            int q = json.IndexOf('"', colon + 1);
            if (q < 0) return null;
            StringBuilder sb = new StringBuilder();
            for (int i = q + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"') return sb.ToString();
                if (c == '\\' && i + 1 < json.Length)
                {
                    i++;
                    char e = json[i];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static float ReadJsonFloat(string json, string field)
        {
            string key = "\"" + field + "\"";
            int p = json.IndexOf(key, StringComparison.Ordinal);
            if (p < 0) return 0f;
            int colon = json.IndexOf(':', p + key.Length);
            if (colon < 0) return 0f;
            int start = colon + 1;
            while (start < json.Length && (json[start] == ' ' || json[start] == '\t')) start++;
            int end = start;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-' || json[end] == '.')) end++;
            float value;
            return float.TryParse(json.Substring(start, end - start), out value) ? value : 0f;
        }

        private static string EscapeJson(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        }
    }
}
