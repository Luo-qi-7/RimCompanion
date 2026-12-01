using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    public class RimCompanionMod : Mod
    {
        public static CompanionSettings Settings;
        public static Vector2 SettingsScroll = Vector2.zero;
        public static Vector2 PersonaScroll = Vector2.zero;
        public static int SettingsTab = 0;
        public static bool ShowApiKey = false;

        public RimCompanionMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<CompanionSettings>();
        }

        public override string SettingsCategory()
        {
            return "陪伴";
        }

        public static bool IsChatWindowOpen()
        {
            if (Find.WindowStack == null) return false;
            return Find.WindowStack.Windows.Any(w => w is Window_CompanionChat);
        }

        public static void ToggleChatWindow(bool closeMainTab = false)
        {
            if (Find.WindowStack == null) return;
            bool found = false;
            foreach (Window window in new List<Window>(Find.WindowStack.Windows))
            {
                if (window is Window_CompanionChat)
                {
                    window.Close(true);
                    found = true;
                }
            }
            if (found) return;
            Find.WindowStack.Add(new Window_CompanionChat());
            if (closeMainTab && Find.MainTabsRoot != null)
                Find.MainTabsRoot.EscapeCurrentTab(false);
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            DrawSettingsContents(inRect);
        }

        public static void DrawSettingsContents(Rect inRect)
        {
            float tabWidth = (inRect.width - 8f) / 2f;
            if (Widgets.ButtonText(new Rect(0f, 0f, tabWidth, 30f), SettingsTab == 0 ? "基础设置  ✓" : "基础设置"))
                SettingsTab = 0;
            if (Widgets.ButtonText(new Rect(tabWidth + 8f, 0f, tabWidth, 30f), SettingsTab == 1 ? "接口与人格  ✓" : "接口与人格"))
                SettingsTab = 1;

            Rect scrollRect = new Rect(0f, 38f, inRect.width, inRect.height - 38f);
            Rect view = new Rect(0f, 0f, inRect.width - 22f, SettingsTab == 0 ? 1220f : 820f);
            Widgets.BeginScrollView(scrollRect, ref SettingsScroll, view);
            float y = 0f;
            if (SettingsTab == 0) DrawBasicTab(view, ref y);
            else DrawApiTab(view, ref y);
            Widgets.EndScrollView();
        }

        private static void DrawBasicTab(Rect view, ref float y)
        {
            Widgets.Label(new Rect(0f, y, view.width, 24f), "使用步骤：进入存档地图 → 选助手和主角 → 点「立即绑定」。");
            y += 26f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "第一次用，只看这一页就够了；接口和人格在右边「接口与人格」页。");
            y += 26f;
            bool chatOpen = IsChatWindowOpen();
            if (Widgets.ButtonText(new Rect(0f, y, 260f, 32f), chatOpen ? "隐藏陪伴聊天对话框" : "打开陪伴聊天对话框"))
                ToggleChatWindow();
            Widgets.Label(new Rect(270f, y + 6f, 360f, 22f), "也可以按 F8 随时打开或隐藏。");
            y += 42f;

            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            bool companionLocked = comp != null && comp.bindingLocked && comp.GetCompanion() != null;

            DrawBindButton(view, ref y, companionLocked);
            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI控制的殖民者（从已有殖民者中点选）");
            y += 28f;
            if (companionLocked)
            {
                Widgets.Label(new Rect(0f, y, view.width, 24f), "已绑定：" + (Settings.companionPawnName ?? "") + "（要换人请先点最下面的「解除 AI 小人绑定」）");
                y += 40f;
            }
            else
            {
                y = DrawPawnChoice(view, y, true);
            }

            Widgets.Label(new Rect(0f, y, view.width, 24f), "主角殖民者（从已有殖民者中点选）");
            y += 28f;
            bool protagonistLocked = comp != null && comp.bindingLocked && comp.boundProtagonistId >= 0
                && !comp.ProtagonistIsGone;
            if (protagonistLocked)
            {
                Widgets.Label(new Rect(0f, y, view.width, 24f), "已绑定：" + (Settings.protagonistPawnName ?? "") + "（主角已绑定不可更换；除非主角死亡且她守丧结束后才会解锁）");
                y += 40f;
            }
            else if (comp != null && comp.ProtagonistIsGone)
            {
                Widgets.Label(new Rect(0f, y, view.width, 24f), "主角已离世，她会一直自言自语地陪着；想换主角请先点最下面的「解除 AI 小人绑定」，再重新绑定新主角。");
                y += 40f;
            }
            else
            {
                y = DrawPawnChoice(view, y, false);
            }

            Widgets.Label(new Rect(0f, y, view.width, 24f), "当前：AI=" + (Settings.companionPawnName ?? "") + " / 主角=" + (Settings.protagonistPawnName ?? ""));
            y += 32f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "陪伴程度（话多话少）");
            y += 28f;
            string[] chatLabels = new string[] { "话少", "正常", "话多" };
            for (int i = 0; i < chatLabels.Length; i++)
            {
                string label = chatLabels[i] + (Settings.chattiness == i ? "  ✓" : "");
                if (Widgets.ButtonText(new Rect(i * 110f, y, 100f, 30f), label))
                    Settings.chattiness = i;
            }
            y += 40f;

            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "自动陪伴（让她自己找事做、主动说话）", ref Settings.autoMode);
            y += 34f;
            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "允许AI管理殖民地（工作/科研/生产）", ref Settings.allowColonyTools);
            y += 32f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "决策间隔：" + Settings.decisionIntervalSeconds + " 秒");
            y += 26f;
            float decisionInterval = Settings.decisionIntervalSeconds;
            decisionInterval = Widgets.HorizontalSlider(new Rect(0f, y, view.width, 24f), decisionInterval, 10f, 300f, true, null, "10秒", "300秒");
            Settings.decisionIntervalSeconds = Mathf.RoundToInt(decisionInterval);
            y += 32f;
            string limitLabel = Settings.maxAutoCallsPerHour <= 0 ? "不限制" : Settings.maxAutoCallsPerHour + " 次";
            Widgets.Label(new Rect(0f, y, view.width, 24f), "每小时自动调用上限：" + limitLabel + "（本小时已用 " + CompanionBrain.AutoCallsInLastHour() + " 次；只限自动思考和奇思妙想，你主动聊天不受限）");
            y += 26f;
            float callLimit = Settings.maxAutoCallsPerHour;
            callLimit = Widgets.HorizontalSlider(new Rect(0f, y, view.width, 24f), callLimit, 0f, 300f, true, null, "不限制", "300次");
            Settings.maxAutoCallsPerHour = Mathf.RoundToInt(callLimit / 10f) * 10;
            y += 32f;
            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "思考时暂停当前动作（避免边想边乱跑）", ref Settings.pauseWhenThinking);
            y += 32f;
            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "允许奇思妙想（偶尔自己冒小念头、小剧场）", ref Settings.enableWhims);
            y += 32f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "奇思妙想频率");
            y += 28f;
            string[] whimLabels = new string[] { "少", "正常", "多" };
            for (int i = 0; i < whimLabels.Length; i++)
            {
                string label = whimLabels[i] + (Settings.whimFrequency == i ? "  ✓" : "");
                if (Widgets.ButtonText(new Rect(i * 100f, y, 90f, 28f), label))
                    Settings.whimFrequency = i;
            }
            y += 38f;

            // 关系起步值
            Widgets.Label(new Rect(0f, y, view.width, 24f), "初始好感（新建 AI 小人时对主角的基础好感）：" + Mathf.RoundToInt(Settings.initialAffection));
            y += 26f;
            Settings.initialAffection = Widgets.HorizontalSlider(new Rect(0f, y, view.width, 24f), Settings.initialAffection, 0f, 100f, true, null, "0", "100");
            y += 32f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "绑定好感（绑定时一次性给的社交好感）：" + Mathf.RoundToInt(Settings.bindOpinion));
            y += 26f;
            Settings.bindOpinion = Widgets.HorizontalSlider(new Rect(0f, y, view.width, 24f), Settings.bindOpinion, 0f, 100f, true, null, "0", "100");
            y += 32f;
            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "启用吃醋（预留，后续生效）", ref Settings.enableJealousy);
            y += 32f;
            Widgets.CheckboxLabeled(new Rect(0f, y, view.width, 26f), "启用闹别扭（预留，后续生效）", ref Settings.enableSulk);
            y += 32f;

            // 调用频率（现实时间刻，与游戏倍速无关）
            Widgets.Label(new Rect(0f, y, view.width, 24f), "调用频率：调得越慢越省钱（反应也越慢），调得越快越灵敏越费 token。当前：每 " + Settings.callIntervalMultiplier + " 倍间隔（约 " + (60 * Settings.callIntervalMultiplier) + " 秒抽查一次）");
            y += 26f;
            Settings.callIntervalMultiplier = Mathf.RoundToInt(Widgets.HorizontalSlider(new Rect(0f, y, view.width, 24f), Settings.callIntervalMultiplier, 1f, 20f, true, null, "1（灵敏/费）", "20（省/迟钝）"));
            y += 26f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "按现实秒计时，3/4 倍速下也不会更频繁；玩家主动找她聊天不受这个限制。");
            y += 36f;

            string currentBasePreset = string.IsNullOrEmpty(Settings.basePresetName) ? "自动轮换" : Settings.basePresetName;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "基地默认蓝图（点按钮选一套，自动轮换会按顺序换着用）");
            y += 28f;
            if (Widgets.ButtonText(new Rect(0f, y, 300f, 30f), currentBasePreset + "  ▾"))
            {
                OpenBasePresetPicker();
            }
            y += 38f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI 头顶标记文字（默认「伴」）");
            y += 28f;
            Settings.aiMarkerText = Widgets.TextField(new Rect(0f, y, 160f, 30f), Settings.aiMarkerText ?? "");
            y += 36f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI 标记颜色（十六进制，如 #4FC3F7）");
            y += 28f;
            Settings.aiMarkerColor = Widgets.TextField(new Rect(0f, y, 160f, 30f), Settings.aiMarkerColor ?? "");
            y += 42f;

            Widgets.Label(new Rect(0f, y, view.width, 24f),
                ChatBridge.HasRimTalk
                    ? "聊天显示：已检测到 RimTalk，气泡由 RimTalk 提供" + (ChatBridge.HasTts ? "；TTS 已接入" : "；未检测到 RimTalk TTS")
                    : "聊天显示：未检测到 RimTalk，使用陪伴自带气泡");
            y += 32f;

            DrawUnbindButton(view, ref y, comp);
        }

        private static void DrawBindButton(Rect view, ref float y, bool companionLocked)
        {
            Rect bindRect = new Rect(0f, y, 300f, 40f);
            Color oldColor = GUI.color;
            if (!companionLocked)
            {
                Widgets.DrawBoxSolid(bindRect.ExpandedBy(2f), new Color(1f, 0.75f, 0.1f));
                GUI.color = new Color(0.55f, 1f, 0.45f);
            }
            else
            {
                GUI.color = new Color(0.7f, 0.7f, 0.7f);
            }
            Text.Font = GameFont.Medium;
            bool clicked = Widgets.ButtonText(bindRect, companionLocked ? "已绑定（不可更换）" : "★ 立即绑定这两个小人");
            Text.Font = GameFont.Small;
            GUI.color = oldColor;
            if (!companionLocked)
                Widgets.Label(new Rect(312f, y + 10f, view.width - 312f, 24f), "先在下面选好 AI 小人和主角，再点这里。");
            if (clicked)
            {
                if (companionLocked)
                {
                    Messages.Message("AI 小人已经绑定，不能更换。", MessageTypeDefOf.RejectInput, false);
                }
                else if (string.IsNullOrEmpty(Settings.companionPawnName) || string.IsNullOrEmpty(Settings.protagonistPawnName))
                {
                    Messages.Message("请先选择 AI 小人和主角小人。", MessageTypeDefOf.RejectInput, false);
                }
                else if (Settings.companionPawnName == Settings.protagonistPawnName)
                {
                    Messages.Message("AI 小人和主角不能是同一个殖民者。", MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    string companionName = Settings.companionPawnName;
                    string protagonistName = Settings.protagonistPawnName;
                    Find.WindowStack.Add(new Dialog_MessageBox(
                        "确定要绑定吗？\n\nAI 小人绑定后不可更换；绑定会清除该 AI 小人之前的全部关系（包括情人、朋友和家人）。",
                        "确认绑定",
                        delegate
                        {
                            GameComponent_Companion.ApplyBindings(companionName, protagonistName);
                            Messages.Message("陪伴：已绑定 " + companionName + " 和 " + protagonistName, MessageTypeDefOf.TaskCompletion, false);
                        },
                        "取消",
                        null,
                        "确认陪伴绑定"));
                }
            }
            y += 52f;
        }

        private static void DrawUnbindButton(Rect view, ref float y, GameComponent_Companion comp)
        {
            bool hasBinding = (comp != null && (comp.bindingLocked || comp.boundCompanionId >= 0))
                || !string.IsNullOrEmpty(Settings.companionPawnName) || !string.IsNullOrEmpty(Settings.protagonistPawnName);
            Widgets.DrawLineHorizontal(0f, y, view.width);
            y += 10f;
            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 0.45f, 0.45f);
            bool clicked = Widgets.ButtonText(new Rect(0f, y, 220f, 32f), "解除 AI 小人绑定");
            GUI.color = oldColor;
            Widgets.Label(new Rect(230f, y + 6f, view.width - 230f, 24f), "解除后可重新选择 AI 小人；已清除的关系不会恢复。");
            if (clicked)
            {
                if (!hasBinding)
                {
                    Messages.Message("当前没有绑定的 AI 小人。", MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    Find.WindowStack.Add(new Dialog_MessageBox(
                        "确定要解除 AI 小人绑定吗？\n\n解除后她会交回玩家控制，可以重新选择 AI 小人和主角。\n之前被清除的关系不会恢复，记忆和聊天记录会保留。",
                        "确认解除",
                        delegate
                        {
                            GameComponent_Companion.ClearBindings();
                            Messages.Message("陪伴：已解除 AI 小人绑定。", MessageTypeDefOf.TaskCompletion, false);
                        },
                        "取消",
                        null,
                        "解除陪伴绑定",
                        true));
                }
            }
            y += 42f;
        }

        private static void OpenBasePresetPicker()
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            options.Add(new FloatMenuOption("自动轮换（按顺序换着用）", delegate
            {
                Settings.basePresetName = "自动轮换";
            }));
            foreach (string presetName in GameComponent_Companion.GetBasePresetNames())
            {
                string captured = presetName;
                options.Add(new FloatMenuOption(captured, delegate
                {
                    Settings.basePresetName = captured;
                }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        // Waylith 内核没有 Widgets.TextAreaScrollable，这里自己套一层滚动视图：
        // 外层 220 高，内层按行数估高度，超出即可滚轮下滑。
        private static string DrawScrollableTextArea(Rect outer, string text, ref Vector2 scroll)
        {
            text = text ?? "";
            // 估算内层高度：每行约 22px，至少留 10 行。
            int lineCount = 1;
            for (int i = 0; i < text.Length; i++) if (text[i] == '\n') lineCount++;
            float innerHeight = Mathf.Max(outer.height, lineCount * 22f + 24f);
            Rect viewRect = new Rect(0f, 0f, outer.width - 16f, innerHeight);
            Widgets.BeginScrollView(outer, ref scroll, viewRect);
            string edited = GUI.TextArea(new Rect(0f, 0f, viewRect.width, innerHeight), text);
            Widgets.EndScrollView();
            return edited;
        }

        private static void DrawApiTab(Rect view, ref float y)
        {
            Widgets.Label(new Rect(0f, y, view.width, 24f), "接口地址（就是 API 地址，填到 /v1 为止）");
            y += 28f;
            Settings.apiBaseUrl = Widgets.TextField(new Rect(0f, y, view.width, 30f), Settings.apiBaseUrl ?? "");
            y += 34f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "例：http://127.0.0.1:3425/v1（本机网关） 或 https://api.deepseek.com/v1（DeepSeek）。不要填 /chat/completions。");
            y += 42f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "接口密钥（只保存在本机，不会上传）");
            y += 28f;
            // 默认打码显示，点“显示”才露出明文，避免截图/直播时泄露。
            Rect keyRect = new Rect(0f, y, view.width - 90f, 30f);
            if (ShowApiKey)
                Settings.apiKey = Widgets.TextField(keyRect, Settings.apiKey ?? "");
            else
                Settings.apiKey = GUI.PasswordField(keyRect, Settings.apiKey ?? "", '*');
            if (Widgets.ButtonText(new Rect(view.width - 84f, y, 84f, 30f), ShowApiKey ? "隐藏" : "显示"))
                ShowApiKey = !ShowApiKey;
            y += 34f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "服务商控制台生成的 API Key。本机 http://127.0.0.1:3425/v1 通常不用填。");
            y += 42f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "模型名（按服务商文档原样填写）");
            y += 28f;
            Settings.apiModel = Widgets.TextField(new Rect(0f, y, view.width, 30f), Settings.apiModel ?? "");
            y += 34f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "例：auto/deepseek-v4.1-flash、deepseek-chat、gpt-4o-mini。");
            y += 42f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "人格提示词（可用 {助手名} / {主角名} 占位符；留空使用默认模板）");
            y += 28f;
            Rect personaRect = new Rect(0f, y, view.width, 220f);
            Settings.personaPrompt = DrawScrollableTextArea(personaRect, Settings.personaPrompt ?? "", ref PersonaScroll);
            y += 228f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "这里写她是谁、怎么说话、和你的关系；{助手名} / {主角名} 会自动替换成上面选中的小人。");
            y += 30f;

            if (Widgets.ButtonText(new Rect(0f, y, 180f, 32f), "恢复默认人格模板"))
                Settings.personaPrompt = CompanionSettings.DefaultPersonaPrompt;
            y += 42f;
        }

        private static float DrawPawnChoice(Rect view, float y, bool forCompanion)
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Widgets.Label(new Rect(0f, y, view.width, 24f), "进入游戏并载入地图后，这里会列出殖民者。");
                return y + 32f;
            }
            List<Pawn> pawns = map.mapPawns.FreeColonists.ToList();
            string current = forCompanion ? Settings.companionPawnName : Settings.protagonistPawnName;
            float x = 0f;
            float w = 150f;
            foreach (Pawn p in pawns)
            {
                string name = p.LabelShort;
                string label = name + (current == name ? "  ✓" : "");
                if (Widgets.ButtonText(new Rect(x, y, w, 30f), label))
                {
                    if (forCompanion) Settings.companionPawnName = name;
                    else Settings.protagonistPawnName = name;
                }
                x += w + 6f;
                if (x + w > view.width)
                {
                    x = 0f;
                    y += 36f;
                }
            }
            if (pawns.Count == 0)
                Widgets.Label(new Rect(0f, y, view.width, 24f), "当前地图没有可选殖民者。");
            return y + 40f;
        }
    }
}
