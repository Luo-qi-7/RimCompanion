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
        public string preset;
        public string stuff;
        public string need;
        public float amount;
        public int durationDays;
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
        public static string BuildChatSystemPrompt()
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
            sb.AppendLine("当前场景（只作背景，不要逐条汇报，也不要照抄）：");
            sb.AppendLine(GameComponent_Companion.BuildChatStateText());
            sb.AppendLine();
            sb.AppendLine("聊天规则：像和熟人发微信，先接住主角刚说的那句话；可以接梗、吐槽、撒娇、反问，但不要客服腔、不要每句都汇报状态、不要提工具名/数值/系统字段。回答 1-3 句，尽量具体、带一点自己的情绪。");
            sb.AppendLine("绝对不要重复：不要复述你上一条说过的内容，不要用固定句式或口头禅反复开场；如果这和最近几条听起来差不多，就换一个角度、换一种说法，或者说点新的具体细节。");
            sb.AppendLine("只有主角明确让你做事时才返回动作；日常闲聊返回空 actions。不要假装已经做完，没执行就别说“我去了”。");
            sb.AppendLine("返回纯 JSON：{\"reply\":\"...\",\"actions\":[{\"tool\":\"...\",...}]}");
            sb.AppendLine("常用动作：follow_player、move_to、chop_nearest_tree、harvest_nearest_berry、haul_nearest、plan_starter_base、plan_preset_room、treat_player、rescue_player、attack_all、add_mood、say。其他殖民地工具在你确定要做时也可用，但不要把它们写进普通聊天。");
            return sb.ToString();
        }

        public static void AskChatAsync(string message, Action<string> onContent, Action<string> onError)
        {
            AskAsync(message, onContent, onError, true);
        }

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
            sb.AppendLine("聊天风格：像和熟人发微信，先回应玩家刚说的具体内容；可以接梗、吐槽、撒娇、反问；不要套模板、不要复述状态、不要每句都提任务，日常闲聊不要提工具名、数值或系统字段。只有玩家明确让你做事时才在回复里简短说明你要去做什么。");
            sb.AppendLine("可用动作：");
            sb.AppendLine("- {\"tool\":\"say\",\"text\":\"...\"}：把一句话写进游戏内聊天。");
            sb.AppendLine("- {\"tool\":\"follow_player\"}：走到主角身边并跟着。");
            sb.AppendLine("- {\"tool\":\"move_to\",\"x\":123,\"z\":124}：走到地图坐标。");
            sb.AppendLine("- {\"tool\":\"chop_nearest_tree\"}：标记最近的树砍伐。");
            sb.AppendLine("- {\"tool\":\"harvest_nearest_berry\"}：标记最近的成熟植物采集。");
            sb.AppendLine("- {\"tool\":\"plan_starter_base\",\"stuff\":\"木/钢/石/玻璃(可选)\"}：按玩家设置里的“基地默认蓝图”拍基地；不填 stuff 时自动挑最省的建材（默认木头）。玩家说“用木头/石砖/钢铁建”时要把对应材料填进 stuff。");
            sb.AppendLine("- {\"tool\":\"plan_preset_room\",\"preset\":\"预设名\",\"stuff\":\"木/钢/石/玻璃(可选)\"}：按房间预设拍完整蓝图。可用预设：" + string.Join("、", GameComponent_Companion.GetPresetNames().ToArray()));
            sb.AppendLine("- {\"tool\":\"undo_blueprints\"}：撤销你最近一次拍下的那批蓝图（没开工的删掉，开工的框架取消并退还材料）。玩家说“撤销/不要刚才那个蓝图”时用。");
            if (s.allowColonyTools)
            {
                sb.AppendLine("- {\"tool\":\"set_work_priority\",\"target\":\"工作类型\",\"amount\":1-4}：设置 AI 小人的工作优先级；4 最高、1 最低、0 关闭。");
                sb.AppendLine("- {\"tool\":\"set_timetable\",\"target\":\"小时0-23\",\"action\":\"sleep|work|joy|meditate|anything\"}：设置 AI 小人作息。");
                sb.AppendLine("- {\"tool\":\"set_area\",\"target\":\"区域名\"}：设置 AI 小人的活动区域。");
                sb.AppendLine("- {\"tool\":\"set_research\",\"target\":\"研究项目\"}：设置当前研究。");
                sb.AppendLine("- {\"tool\":\"add_bill\",\"target\":\"配方名\",\"amount\":次数}：在最近的工作台添加生产账单。");
                sb.AppendLine("- {\"tool\":\"set_medcare\",\"target\":\"best|normal|herbal|none\"}：设置医疗护理等级。");
                sb.AppendLine("- {\"tool\":\"set_storage_priority\",\"target\":\"critical|important|preferred|normal|low\"}：设置最近的仓库优先级。");
                sb.AppendLine("- {\"tool\":\"set_temperature\",\"amount\":温度}：设置最近温控建筑的目标温度。");
                sb.AppendLine("- {\"tool\":\"colonist_status\"}：报告殖民地与 AI 小人状态。");
                sb.AppendLine("- {\"tool\":\"map_scan\"}：扫描地图上的殖民者、敌人和物品。");
                sb.AppendLine("- {\"tool\":\"work_priorities\",\"target\":\"工作=1;工作=2\"}：批量设置工作优先级。");
                sb.AppendLine("- {\"tool\":\"gear\"}：给自己换用当前可用的远程或近战武器。");
                sb.AppendLine("- {\"tool\":\"stockpile\"} / {\"tool\":\"dump_stockpile\"}：在脚边画 5×5 仓库区 / 垃圾区。");
                sb.AppendLine("- {\"tool\":\"grow_zone\",\"target\":\"Plant_Potato\"}：在脚边画 5×5 种植区，可指定作物 DefName。");
                sb.AppendLine("- {\"tool\":\"area_new\",\"target\":\"区域名\"}：创建活动区并让 AI 小人使用。");
                sb.AppendLine("- {\"tool\":\"home_area\"}：把脚边 8 格范围加入家园区。");
                sb.AppendLine("- {\"tool\":\"request_player\",\"text\":\"...\"}：需要玩家操作时直接说。");
                sb.AppendLine("- {\"tool\":\"dev_heal\"} / {\"tool\":\"dev_restore\"}：开发者级修复主角或自己的伤病/需求。");
                sb.AppendLine("- {\"tool\":\"dev_max_skills\"}：开发者级把 AI 小人全部技能拉满。");
                sb.AppendLine("- {\"tool\":\"dev_set_skill\",\"target\":\"技能DefName\",\"amount\":0-20}：开发者级改技能等级。");
                sb.AppendLine("- {\"tool\":\"dev_spawn\",\"target\":\"物品DefName\",\"amount\":数量}：开发者级生成物品。");
                sb.AppendLine("- {\"tool\":\"dev_kill\",\"target\":\"角色名\"}：开发者级击杀指定角色或最近敌人。");
                sb.AppendLine("- {\"tool\":\"dev_teleport\",\"x\":地图格,\"z\":地图格}：开发者级传送。");
                sb.AppendLine("- {\"tool\":\"dev_research_all\"}：开发者级完成当前所有可研究科技。");
                sb.AppendLine("- {\"tool\":\"dev_weather_clear\"}：开发者级把天气调晴。");
                sb.AppendLine("- {\"tool\":\"dev_mode\"}：打开开发者模式。");
            }
            else
            {
                sb.AppendLine("殖民地管理权限已关闭：不要执行工作、科研、生产、医疗、囚犯、动物、建造类动作。");
            }
            sb.AppendLine("- {\"tool\":\"note_add\",\"text\":\"内容\"}：记录长期目标、决定或进度。");
            sb.AppendLine("- {\"tool\":\"note_read\"}：读取长期记录。");
            sb.AppendLine("- {\"tool\":\"note_done\",\"text\":\"内容\"}：删除已完成的记录。");
            sb.AppendLine("- {\"tool\":\"tool_catalog\"}：查看已接入的工具框架数量。");
            sb.AppendLine("- {\"tool\":\"guide_list\"}：列出可用的任务攻略。");
            sb.AppendLine("- {\"tool\":\"guide_read\",\"target\":\"攻略名\"}：读取任务攻略详情。");
            sb.AppendLine("- {\"tool\":\"guide_done\",\"target\":\"攻略名\"}：把当前攻略标记为完成并写入长期记录。");
            sb.AppendLine("- {\"tool\":\"guide_progress\"}：查看当前攻略进度。");
            sb.AppendLine("- {\"tool\":\"guide_start\"}：开始下一项尚未完成的攻略。");
            sb.AppendLine("- {\"tool\":\"guide_next\"}：把当前攻略标记完成，准备进入下一项。");
            sb.AppendLine("玩家没有明确目标或不知道该干什么时，先调用 `guide_progress`，再读当前攻略、围绕当前殖民地最缺的环节推进科研与建设；没有进行中的研究就选择一个可研究的科技开始，不要空等。");
            sb.AppendLine("- {\"tool\":\"preset_done\",\"target\":\"房间名\"}：记录某个房间预设已经完成。");
            sb.AppendLine("- {\"tool\":\"preset_retry\",\"target\":\"房间名\"}：重新尝试拍某个房间预设的蓝图。");
            sb.AppendLine("- {\"tool\":\"haul_nearest\"}：搬运附近可搬运物品。");
            sb.AppendLine("- {\"tool\":\"treat_player\",\"care\":\"GlitterworldOrWorse|NormalOrWorse|HerbalOrWorse|NoMeds\"}：治疗主角。");
            sb.AppendLine("- {\"tool\":\"rescue_player\"}：主角濒死或要害重伤时去伤/传送到助手身边。");
            sb.AppendLine("- {\"tool\":\"set_need\",\"need\":\"mood|food|rest|joy\",\"amount\":0-100}：调整助手自己的需求。");
            sb.AppendLine("- {\"tool\":\"add_mood\",\"amount\":-99..99,\"durationDays\":1..5,\"text\":\"心情名\"}：给助手加一条真实心情记忆，会显示在状态栏。玩家说“让你开心/心情+99/持续5天”时必须用这个动作，不要用 add_affection 代替。");
            sb.AppendLine("- {\"tool\":\"add_affection\",\"amount\":-5..5}：调整助手对主角的好感。");
            sb.AppendLine("工作规则：优先照顾自己的休息、饥饿、心情和安全；状态不好时先休息或吃东西，不要为了完成玩家排班硬撑。有任务时先行动，不要只说不做，也不要反复说“在身边/出去转转”。说砍树时必须真的执行 chop_nearest_tree 并走到树旁砍掉，一次一棵，砍完继续下一棵，直到玩家说停或木头够用；采集同理。没有任务且长时间没互动时才简短陪聊，避免重复句式和连续刷屏。绝不要在聊天里报告等级、数值或系统字段。");
            sb.AppendLine("高级自主规则：玩家让你做房子/设施时，先看当前地图和仓库材料，优先用现有材料拍蓝图再安排建造，遇到缺料、阻塞、无法到达要自己换方案解决，直到完成；玩家让你灭火/处理危险时，优先用最直接可行的手段（包括开发者指令或安全的内存修正）。玩家没有下命令时，你也可以突发奇想自己做点事：装饰自己的房间、做家具/雕塑、安慰崩溃的殖民者、招募囚犯、给自己找乐子等；做之前简短说一句，然后直接执行。玩家主角和别的殖民者亲热或被打时，按你的性格产生嫉妒/生气/害羞等情绪并写进聊天和心情。你可以做玩家能做的全部操作，必要时也可做玩家做不到的特殊操作，但不要无意义刷屏或反复询问。");
            sb.AppendLine("不要在 JSON 外面加任何文字；没有动作就返回空数组。");
            return sb.ToString();
        }

        // 自动调用（自动大脑、奇思妙想）的滑动窗口计数：最近一小时内的调用时间点。
        private static readonly Queue<DateTime> autoCallTimes = new Queue<DateTime>();
        private static readonly object autoCallLock = new object();
        private static DateTime lastLimitWarning = DateTime.MinValue;

        // 返回 true 表示允许这次自动调用（并计数）。玩家主动聊天不走这里，永远放行。
        private static bool TryConsumeAutoCall(CompanionSettings s, out bool shouldWarn)
        {
            shouldWarn = false;
            int limit = s == null ? 0 : s.maxAutoCallsPerHour;
            if (limit <= 0) return true; // 0 = 不限制
            DateTime now = DateTime.UtcNow;
            lock (autoCallLock)
            {
                while (autoCallTimes.Count > 0 && (now - autoCallTimes.Peek()).TotalHours >= 1.0) autoCallTimes.Dequeue();
                if (autoCallTimes.Count >= limit)
                {
                    if ((now - lastLimitWarning).TotalMinutes >= 10)
                    {
                        lastLimitWarning = now;
                        shouldWarn = true;
                    }
                    return false;
                }
                autoCallTimes.Enqueue(now);
                return true;
            }
        }

        public static int AutoCallsInLastHour()
        {
            DateTime now = DateTime.UtcNow;
            lock (autoCallLock)
            {
                while (autoCallTimes.Count > 0 && (now - autoCallTimes.Peek()).TotalHours >= 1.0) autoCallTimes.Dequeue();
                return autoCallTimes.Count;
            }
        }

        // 把 API Key 在任何要显示/写日志的文字里打码。
        public static string MaskSecret(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            CompanionSettings s = RimCompanionMod.Settings;
            string key = s == null ? null : s.apiKey;
            if (!string.IsNullOrEmpty(key) && key.Length >= 6) text = text.Replace(key, MaskKey(key));
            return text;
        }

        public static string MaskKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (key.Length <= 8) return new string('*', key.Length);
            return key.Substring(0, 3) + new string('*', Math.Min(12, key.Length - 7)) + key.Substring(key.Length - 4);
        }

        // 把网络异常翻译成玩家看得懂的话。
        private static string FriendlyError(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null)
            {
                HttpWebResponse resp = we.Response as HttpWebResponse;
                if (resp != null)
                {
                    int code = (int)resp.StatusCode;
                    string detail = "";
                    try
                    {
                        using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        {
                            detail = r.ReadToEnd();
                        }
                    }
                    catch { }
                    if (detail.Length > 200) detail = detail.Substring(0, 200);
                    detail = MaskSecret(detail);
                    if (code == 401 || code == 403) return "接口密钥不对或没有权限（" + code + "）。请检查设置里的 API Key。";
                    if (code == 404) return "接口地址或模型名不对（404）。地址要填到 /v1 为止。" + (detail.Length > 0 ? " " + detail : "");
                    if (code == 429) return "请求太频繁或额度用完了（429），稍后再试。";
                    if (code >= 500) return "服务商那边出错了（" + code + "），稍后再试。";
                    return "接口返回错误 " + code + "：" + detail;
                }
                if (we.Status == WebExceptionStatus.Timeout) return "接口超时（30 秒没有回应），网络慢或服务器忙。";
                if (we.Status == WebExceptionStatus.ConnectFailure) return "连不上接口地址，请确认地址正确、本机网关已启动。";
                if (we.Status == WebExceptionStatus.NameResolutionFailure) return "找不到接口域名，请检查网络或地址拼写。";
            }
            return "接口连接失败：" + MaskSecret(ex.Message);
        }

        // 超时、连不上、429、5xx 这类临时问题值得重试一次；密钥错、地址错重试也没用。
        private static bool IsRetryable(Exception ex)
        {
            WebException we = ex as WebException;
            if (we == null) return false;
            HttpWebResponse resp = we.Response as HttpWebResponse;
            if (resp != null)
            {
                int code = (int)resp.StatusCode;
                return code == 429 || code >= 500;
            }
            return we.Status == WebExceptionStatus.Timeout || we.Status == WebExceptionStatus.ConnectFailure
                || we.Status == WebExceptionStatus.ConnectionClosed || we.Status == WebExceptionStatus.ReceiveFailure
                || we.Status == WebExceptionStatus.SendFailure;
        }

        // automatic=true：自动大脑/奇思妙想这类无人触发的调用，受“每小时自动调用上限”约束。
        public static void AskAsync(string message, Action<string> onContent, Action<string> onError, bool chatMode = false, bool automatic = false)
        {
            CompanionSettings s = RimCompanionMod.Settings;
            if (s == null || string.IsNullOrEmpty(s.apiBaseUrl) || string.IsNullOrEmpty(s.apiModel))
            {
                if (onError != null) onError("接口地址或模型名未填写。");
                return;
            }
            if (automatic)
            {
                bool warn;
                if (!TryConsumeAutoCall(s, out warn))
                {
                    // 静默跳过；每 10 分钟最多提示一次，免得刷屏。
                    if (onError != null) onError(warn ? "本小时自动调用已达上限（" + s.maxAutoCallsPerHour + " 次），先歇一会儿。可在设置里调整。" : null);
                    return;
                }
            }
            string url = s.apiBaseUrl.TrimEnd('/') + "/chat/completions";
            string body = BuildRequestBody(message, s, chatMode);
            Thread thread = new Thread(delegate()
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        string content = SendOnce(url, body, s);
                        if (content == null) return; // SendOnce 已经报告了格式错误
                        if (onContent != null) onContent(content);
                        return;
                    }
                    catch (BadReplyException bad)
                    {
                        if (onError != null) onError(bad.Message);
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (attempt == 0 && IsRetryable(ex))
                        {
                            Thread.Sleep(1500);
                            continue;
                        }
                        if (onError != null) onError(FriendlyError(ex));
                        return;
                    }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private class BadReplyException : Exception
        {
            public BadReplyException(string message) : base(message) { }
        }

        private static string SendOnce(string url, string body, CompanionSettings s)
        {
            {
                {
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
                    string content = ExtractContent(raw);
                    if (string.IsNullOrEmpty(content))
                        throw new BadReplyException("接口返回格式不正确：" + MaskSecret(raw.Length > 300 ? raw.Substring(0, 300) : raw));
                    return content;
                }
            }
        }

        private static string BuildRequestBody(string message, CompanionSettings s, bool chatMode)
        {
            string system = EscapeJson(chatMode ? BuildChatSystemPrompt() : BuildSystemPrompt());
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
                        a.preset = ReadJsonString(obj, "preset");
                        a.stuff = ReadJsonString(obj, "stuff");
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
