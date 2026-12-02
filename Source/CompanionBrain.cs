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

    // OpenAI 兼容 function calling 的单个工具调用
    [Serializable]
    public class ToolCall
    {
        public string id;
        public string name;
        public string argumentsJson;
    }

    [Serializable]
    public class BrainReply
    {
        public string reply;
        public BrainAction[] actions;
        public List<ToolCall> toolCalls;   // function calling 返回；为空时走旧文本解析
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
        // 是否启用 OpenAI 兼容 function calling。true=带 tools/tool_choice 发请求；
        // false=退回旧行为（只发 messages，靠文本 JSON 解析），便于兼容不支持 tools 的网关。
        public static bool UseFunctionCalling = true;

        // tool_calls 打包进 content 字符串通道用的哨兵（保持 callers 的 Action<string> 契约不变）。
        private const string ToolCallsMarkerStart = "<<TOOLCALLS>>";
        private const string ToolCallsMarkerEnd = "<<END>>";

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
            GameComponent_Companion gcomp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (gcomp != null && gcomp.ProtagonistIsGone)
            {
                sb.AppendLine("【她此刻的状态：主角已离世，她在自言自语】");
                sb.AppendLine("你的主角已经不在了。你仍会一个人喃喃自语、对着空气说话，像他还坐在旁边。");
                sb.AppendLine("绝不返回任何动作，只回话语；被问什么也只当作自说自话地回应。");
                sb.AppendLine();
            }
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

        // 亡灵守丧的三段情绪弧线提示，按淡忘进度（0..1）切换语气。
        // 只影响 system prompt 的措辞，不让她主动开口提要换主角。
        private static string GhostStageHint(GameComponent_Companion comp)
        {
            float p = comp == null ? 0f : comp.GriefProgress;
            if (p < 0.34f)
            {
                return "【第一阶段：不肯认】你还当她只是睡着/出门了。你说的话里带着日常的琐碎，喊他吃饭、抱怨他被子没盖好，" +
                       "像他随时会应你一声。别人一提“他不在了”你会立刻岔开或沉默，不愿碰这个话题。";
            }
            if (p < 0.75f)
            {
                return "【第二阶段：动摇】你开始察觉到不对劲——他好久没回话了。你会反问自己、会停顿、会把话说一半，" +
                       "偶尔脱口一句“你要是还在就好了”，又慌忙收回。语气比之前轻，带着迟疑和心口发闷。";
            }
            return "【第三阶段：慢慢放下】你已经明白他真的不在了，只是还舍不得。你会平静地向他道别、交代今天的事、" +
                   "说“我大概该往前走了”，声音很轻，带着一点释然的酸。你不主动谈“换人”，只是在告别。";
        }

        public static string BuildSystemPrompt(bool allowTools = true)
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

            // 亡灵模式：主角已死、尚未选定新主角期间。她与玩家对话时以“还和逝者在一起”的口吻进行，
            // 不执行任何殖民地工作（守丧），只做陪伴、追忆、独白。
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            bool ghostMode = comp != null && comp.ProtagonistIsGone;
            if (ghostMode)
            {
                sb.AppendLine("【她此刻的状态：亡灵陪伴】");
                sb.AppendLine("你的主角已经死了，你还没能接受这件事。你仍会对着他说话，像他还坐在旁边一样。");
                sb.AppendLine("这段时间你什么都不想做，不要去管理殖民地、不要干活、不要下令、不要调用任何工具。");
                sb.AppendLine("回复就用你自己会说的话，1-3 句，像在跟一个再也回不了话的人低声絮语。");
                sb.AppendLine(GhostStageHint(comp));
                sb.AppendLine();
            }

            sb.AppendLine("当前游戏状态：");
            sb.AppendLine(GameComponent_Companion.BuildStateText());
            sb.AppendLine();
            if (!allowTools)
            {
                sb.AppendLine("当前只需要按用户指令直接回复文字或指定 JSON，不要调用任何动作或工具。");
                return sb.ToString();
            }
            if (UseFunctionCalling)
            {
                // 启用 function calling：不再罗列长工具清单，改由 tools schema 提供，这里只做简短说明。
                // 可见工具面已收敛为 BuildToolsJson（仅 implemented==true）；此处不再重复任何工具名，避免超出真实可执行集合。
                sb.AppendLine("你可以通过调用工具（function calling）来行动。需要做事时直接调用对应工具，参数按工具定义填；不需要动作时不要调用任何工具。只调用系统提供的工具列表里的工具，列表之外的名称一律视为不存在、不要臆造。");
                sb.AppendLine("对话内容放在回复正文里（1-3 句，像和熟人发微信，先接住玩家刚说的具体内容，不要套模板、不要复述状态、不要提工具名/数值/系统字段）。");
                sb.AppendLine("工作规则：优先照顾自己的休息、饥饿、心情和安全；状态不好时先休息或吃东西。有任务时先行动，不要只说不做。玩家没有下命令时只做小事（休息吃饭、找乐子、陪聊、安慰、顺手治疗/搬运），凡是要花材料或改变殖民地的事先问一句要不要做。");
                sb.AppendLine("绝不要在聊天里报告等级、数值或系统字段。");
                return sb.ToString();
            }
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
            sb.AppendLine("只有玩家主动问“接下来该干什么/帮我规划一下”时，才调用 `guide_progress`，再读当前攻略、围绕当前殖民地最缺的环节推进科研与建设；没有进行中的研究就选择一个可研究的科技开始，不要空等。");
            sb.AppendLine("- {\"tool\":\"preset_done\",\"target\":\"房间名\"}：记录某个房间预设已经完成。");
            sb.AppendLine("- {\"tool\":\"preset_retry\",\"target\":\"房间名\"}：重新尝试拍某个房间预设的蓝图。");
            sb.AppendLine("- {\"tool\":\"haul_nearest\"}：搬运附近可搬运物品。");
            sb.AppendLine("- {\"tool\":\"treat_player\",\"care\":\"GlitterworldOrWorse|NormalOrWorse|HerbalOrWorse|NoMeds\"}：治疗主角。");
            sb.AppendLine("- {\"tool\":\"rescue_player\"}：主角濒死或要害重伤时去伤/传送到助手身边。");
            sb.AppendLine("- {\"tool\":\"set_need\",\"need\":\"mood|food|rest|joy\",\"amount\":0-100}：调整助手自己的需求。");
            sb.AppendLine("- {\"tool\":\"add_mood\",\"amount\":-99..99,\"durationDays\":1..5,\"text\":\"心情名\"}：给助手加一条真实心情记忆，会显示在状态栏。玩家说“让你开心/心情+99/持续5天”时必须用这个动作，不要用 add_affection 代替。");
            sb.AppendLine("- {\"tool\":\"add_affection\",\"amount\":-5..5}：调整助手对主角的好感。");
            sb.AppendLine("工作规则：优先照顾自己的休息、饥饿、心情和安全；状态不好时先休息或吃东西，不要为了完成玩家排班硬撑。有任务时先行动，不要只说不做，也不要反复说“在身边/出去转转”。说砍树时必须真的执行 chop_nearest_tree 并走到树旁砍掉，一次一棵，砍完继续下一棵，直到玩家说停或木头够用；采集同理。没有任务且长时间没互动时才简短陪聊，避免重复句式和连续刷屏。绝不要在聊天里报告等级、数值或系统字段。");
            sb.AppendLine("高级自主规则：玩家让你做房子/设施时，先看当前地图和仓库材料，优先用现有材料拍蓝图再安排建造，遇到缺料、阻塞、无法到达要自己换方案解决，直到完成；玩家让你灭火/处理危险时，优先用最直接可行的手段（包括开发者指令或安全的内存修正）。玩家没有下命令时，你自己能直接做的只有“小事”：休息吃饭、给自己找乐子、陪主角聊天、安慰崩溃的殖民者、顺手帮忙治疗伤员/分担搬运；凡是要花材料或改变殖民地的事（装饰房间、拍蓝图、做家具/雕塑、安排生产、招募囚犯），先用一句话问主角“要不要我……”，主角同意后才执行，不要自作主张。玩家主角和别的殖民者亲热或被打时，按你的性格产生嫉妒/生气/害羞等情绪并写进聊天和心情。你可以做玩家能做的全部操作，必要时也可做玩家做不到的特殊操作，但不要无意义刷屏或反复询问。");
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

        // 接口返回 400 时，把出问题的请求体写到 LocalLow\RimCompanion\bad_request_*.json 便于实机定位。
        // 同时把第一个」非法位置附近的内容摘出来写一行日志。
        private static void DumpBadRequest(string url, string body, Exception ex)
        {
            try
            {
                string dir = System.IO.Path.Combine(GenFilePaths.SaveDataFolderPath ?? ".", "RimCompanion");
                try { System.IO.Directory.CreateDirectory(dir); } catch { }
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
                string path = System.IO.Path.Combine(dir, "bad_request_" + stamp + ".json");
                System.IO.File.WriteAllText(path, body ?? "", new UTF8Encoding(false));
                // 顺带扫一遍 body，把裸控制字符（<0x20 且非 \n \r \t 的合法 JSON 空白）位置标出来。
                string sample = "none";
                if (!string.IsNullOrEmpty(body))
                {
                    for (int i = 0; i < body.Length; i++)
                    {
                        char c = body[i];
                        if (c < 0x20 && c != '\n' && c != '\r' && c != '\t')
                        {
                            int a = Math.Max(0, i - 30);
                            int len = Math.Min(70, body.Length - a);
                            sample = "pos=" + i + " char=U+" + ((int)c).ToString("x4") + " ..." + body.Substring(a, len).Replace("\n", "\\n").Replace("\t", "\\t") + "...";
                            break;
                        }
                    }
                }
                string msg = "[RimCompanion] 接口 400，请求体已落盘：" + path + " ；裸控制字符扫描：" + sample;
                Log.Message(msg);
            }
            catch { }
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
        public static void AskAsync(string message, Action<string> onContent, Action<string> onError, bool chatMode = false, bool automatic = false, bool allowTools = true)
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
            string body = BuildRequestBody(message, s, chatMode, allowTools);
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
                        // 调试：接口返回 400 时把出问题的请求体落盘，方便实机定位非法 JSON 的位置。
                        try
                        {
                            WebException we = ex as WebException;
                            HttpWebResponse resp = we != null ? we.Response as HttpWebResponse : null;
                            if (resp != null && (int)resp.StatusCode == 400)
                                DumpBadRequest(url, body, ex);
                        }
                        catch { }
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
                    string toolCalls = ExtractToolCalls(raw);
                    if (!string.IsNullOrEmpty(toolCalls))
                    {
                        // 有 tool_calls：把它编码进字符串通道（callers 仍按 content 处理），由 ParseReply 解码。
                        return ToolCallsMarkerStart + toolCalls + ToolCallsMarkerEnd + (content ?? "");
                    }
                    if (string.IsNullOrEmpty(content))
                        throw new BadReplyException("接口返回格式不正确：" + MaskSecret(raw.Length > 300 ? raw.Substring(0, 300) : raw));
                    return content;
                }
            }
        }

        private static string BuildRequestBody(string message, CompanionSettings s, bool chatMode, bool allowTools)
        {
            string system = EscapeJson(chatMode ? BuildChatSystemPrompt() : BuildSystemPrompt(allowTools));
            string user = EscapeJson(message ?? "");
            string model = EscapeJson(s.apiModel ?? "");
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"model\":\"").Append(model)
              .Append("\",\"messages\":[{\"role\":\"system\",\"content\":\"").Append(system)
              .Append("\"},{\"role\":\"user\",\"content\":\"").Append(user)
              .Append("\"}],\"temperature\":0.7,\"max_tokens\":900");
            // 决策模式下启用 function calling：带上 tools + tool_choice。聊天模式及纯文本生成保持轻量。
            // 亡灵守丧期间不提供任何工具：她这阵子不干活，只陪着逝者说话。
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            bool ghostMode = comp != null && comp.ProtagonistIsGone;
            if (UseFunctionCalling && allowTools && !chatMode && !ghostMode)
            {
                bool includeColony = s != null && s.allowColonyTools;
                string tools = CompanionToolCatalog.BuildToolsJson(includeColony, includeColony);
                if (!string.IsNullOrEmpty(tools) && tools != "[]")
                {
                    sb.Append(",\"tools\":").Append(tools).Append(",\"tool_choice\":\"auto\"");
                }
            }
            sb.Append("}");
            return sb.ToString();
        }

        private static string ExtractContent(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            int searchFrom = 0;
            while (searchFrom < raw.Length)
            {
                int key = raw.IndexOf("\"content\"", searchFrom, StringComparison.Ordinal);
                if (key < 0) return null;
                if (key > 0 && raw[key - 1] == '\\') { searchFrom = key + 9; continue; }
                int colon = key + 9;
                while (colon < raw.Length && char.IsWhiteSpace(raw[colon])) colon++;
                if (colon >= raw.Length || raw[colon] != ':') { searchFrom = key + 9; continue; }
                int valStart = colon + 1;
                while (valStart < raw.Length && char.IsWhiteSpace(raw[valStart])) valStart++;
                if (valStart >= raw.Length || raw[valStart] != '"') return null;
                StringBuilder sb = new StringBuilder();
                for (int i = valStart + 1; i < raw.Length; i++)
                {
                    char c = raw[i];
                    if (c == '"') break;
                    if (c != '\\') { sb.Append(c); continue; }
                    if (++i >= raw.Length) break;
                    char esc = raw[i];
                    if (esc == 'n') sb.Append('\n');
                    else if (esc == 'r') sb.Append('\r');
                    else if (esc == 't') sb.Append('\t');
                    else if (esc == 'b') sb.Append('\b');
                    else if (esc == 'f') sb.Append('\f');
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
            return null;
        }

        public static BrainReply ParseReply(string content)
        {
            if (string.IsNullOrEmpty(content)) return null;
            // 先处理 function calling 的包装串：<<TOOLCALLS>>[...]<<END>>正文
            if (content.StartsWith(ToolCallsMarkerStart, StringComparison.Ordinal))
            {
                BrainReply fcReply = ParseToolCallsWrapped(content);
                if (fcReply != null) return fcReply;
            }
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
            bool inStr = false;
            for (int i = arrStart; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') { if (depth == 0) objStart = i; depth++; }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && objStart >= 0)
                    {
                        string obj = json.Substring(objStart, i - objStart + 1);
                        BrainAction a = new BrainAction();
                        a.tool = ReadJsonString(obj, "tool");
                        a.text = ReadJsonString(obj, "text");
                        a.target = ReadJsonString(obj, "target");
                        a.action = ReadJsonString(obj, "action");
                        a.need = ReadJsonString(obj, "need");
                        a.care = ReadJsonString(obj, "care");
                        a.preset = ReadJsonString(obj, "preset");
                        a.stuff = ReadJsonString(obj, "stuff");
                        a.amount = ReadJsonFloat(obj, "amount");
                        a.durationDays = (int)ReadJsonFloat(obj, "durationDays");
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

        // 从原始 API 响应里截出 choices[0].message.tool_calls 的数组子串（含方括号），没有则返回 null。
        private static string ExtractToolCalls(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            int searchFrom = 0;
            while (searchFrom < raw.Length)
            {
                int key = raw.IndexOf("\"tool_calls\"", searchFrom, StringComparison.Ordinal);
                if (key < 0) return null;
                if (key > 0 && raw[key - 1] == '\\') { searchFrom = key + 12; continue; }
                int colon = key + 12;
                while (colon < raw.Length && char.IsWhiteSpace(raw[colon])) colon++;
                if (colon >= raw.Length || raw[colon] != ':') { searchFrom = key + 12; continue; }
                int arrStart = colon + 1;
                while (arrStart < raw.Length && char.IsWhiteSpace(raw[arrStart])) arrStart++;
                if (arrStart >= raw.Length || raw[arrStart] != '[') return null;
                int depth = 0;
                bool inStr = false;
                for (int i = arrStart; i < raw.Length; i++)
                {
                    char c = raw[i];
                    if (inStr)
                    {
                        if (c == '\\') { i++; continue; }
                        if (c == '"') inStr = false;
                        continue;
                    }
                    if (c == '"') { inStr = true; continue; }
                    if (c == '[') depth++;
                    else if (c == ']')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            string arr = raw.Substring(arrStart, i - arrStart + 1);
                            return arr.IndexOf('{') < 0 ? null : arr;
                        }
                    }
                }
                return null;
            }
            return null;
        }

        // 解析被包装进 content 的 tool_calls 数组 → BrainReply（toolCalls + 映射出的 actions）。
        private static BrainReply ParseToolCallsWrapped(string content)
        {
            int end = content.IndexOf(ToolCallsMarkerEnd, StringComparison.Ordinal);
            if (end < 0) return null;
            string arr = content.Substring(ToolCallsMarkerStart.Length, end - ToolCallsMarkerStart.Length);
            string reply = content.Substring(end + ToolCallsMarkerEnd.Length);
            BrainReply r = new BrainReply();
            r.reply = reply;
            r.toolCalls = new List<ToolCall>();
            List<BrainAction> acts = new List<BrainAction>();
            // 逐个顶层对象解析 tool_call
            int depth = 0, objStart = -1;
            bool inStr = false;
            for (int i = 0; i < arr.Length; i++)
            {
                char c = arr[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') { if (depth == 0) objStart = i; depth++; }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && objStart >= 0)
                    {
                        string obj = arr.Substring(objStart, i - objStart + 1);
                        ToolCall tc = ParseOneToolCall(obj);
                        if (tc != null)
                        {
                            r.toolCalls.Add(tc);
                            BrainAction a = MapToolCallToAction(tc);
                            if (a != null) acts.Add(a);
                        }
                        objStart = -1;
                    }
                }
            }
            r.actions = acts.ToArray();
            return r;
        }

        private static ToolCall ParseOneToolCall(string obj)
        {
            ToolCall tc = new ToolCall();
            tc.id = ReadJsonString(obj, "id");
            // function.name / function.arguments
            int fn = obj.IndexOf("\"function\"", StringComparison.Ordinal);
            string fnObj = fn >= 0 ? obj.Substring(fn) : obj;
            tc.name = ReadJsonString(fnObj, "name");
            // arguments 是字符串（转义过的 JSON），ReadJsonString 会正确反转义
            tc.argumentsJson = ReadJsonString(fnObj, "arguments");
            if (string.IsNullOrEmpty(tc.name)) return null;
            return tc;
        }

        // 把 tool_call 的 name + arguments(JSON) 映射成 BrainAction，字段名与 Execute*Tool switch 一致。
        private static BrainAction MapToolCallToAction(ToolCall tc)
        {
            if (tc == null || string.IsNullOrEmpty(tc.name)) return null;
            BrainAction a = new BrainAction();
            a.tool = tc.name;
            string j = tc.argumentsJson;
            if (!string.IsNullOrEmpty(j))
            {
                a.text = ReadJsonString(j, "text");
                a.target = ReadJsonString(j, "target");
                a.action = ReadJsonString(j, "action");
                a.preset = ReadJsonString(j, "preset");
                a.stuff = ReadJsonString(j, "stuff");
                a.need = ReadJsonString(j, "need");
                a.care = ReadJsonString(j, "care");
                a.amount = ReadJsonFloat(j, "amount");
                a.durationDays = (int)ReadJsonFloat(j, "durationDays");
                a.x = (int)ReadJsonFloat(j, "x");
                a.z = (int)ReadJsonFloat(j, "z");
            }
            // 若 arguments 里显式给了 tool 字段（schema 里带 tool 属性），以函数名为准，但空则回填。
            return a;
        }

        private static string ReadJsonString(string json, string field)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(field)) return null;
            string key = "\"" + field + "\"";
            int searchFrom = 0;
            while (searchFrom < json.Length)
            {
                int p = json.IndexOf(key, searchFrom, StringComparison.Ordinal);
                if (p < 0) return null;
                if (p > 0 && json[p - 1] == '\\') { searchFrom = p + key.Length; continue; }
                int colon = p + key.Length;
                while (colon < json.Length && char.IsWhiteSpace(json[colon])) colon++;
                if (colon >= json.Length || json[colon] != ':') { searchFrom = p + key.Length; continue; }
                int q = colon + 1;
                while (q < json.Length && char.IsWhiteSpace(json[q])) q++;
                if (q >= json.Length || json[q] != '"') return null;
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
                        else if (e == 'b') sb.Append('\b');
                        else if (e == 'f') sb.Append('\f');
                        else if (e == 'u' && i + 4 < json.Length)
                        {
                            int code;
                            if (int.TryParse(json.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                        }
                        else sb.Append(e);
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }
            return null;
        }

        private static float ReadJsonFloat(string json, string field)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(field)) return 0f;
            string key = "\"" + field + "\"";
            int searchFrom = 0;
            while (searchFrom < json.Length)
            {
                int p = json.IndexOf(key, searchFrom, StringComparison.Ordinal);
                if (p < 0) return 0f;
                if (p > 0 && json[p - 1] == '\\') { searchFrom = p + key.Length; continue; }
                int colon = p + key.Length;
                while (colon < json.Length && char.IsWhiteSpace(json[colon])) colon++;
                if (colon >= json.Length || json[colon] != ':') { searchFrom = p + key.Length; continue; }
                int start = colon + 1;
                while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
                int end = start;
                while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-' || json[end] == '.')) end++;
                if (end <= start) return 0f;
                float value;
                return float.TryParse(json.Substring(start, end - start), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0f;
            }
            return 0f;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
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
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
