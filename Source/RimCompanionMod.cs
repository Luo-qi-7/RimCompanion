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
        public static int SettingsTab = 0;

        public RimCompanionMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<CompanionSettings>();
        }

        public override string SettingsCategory()
        {
            return "陪伴";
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
            Rect view = new Rect(0f, 0f, inRect.width - 22f, SettingsTab == 0 ? 620f : 760f);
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
            y += 34f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI控制的殖民者（从已有殖民者中点选）");
            y += 28f;
            y = DrawPawnChoice(view, y, true);

            Widgets.Label(new Rect(0f, y, view.width, 24f), "主角殖民者（从已有殖民者中点选）");
            y += 28f;
            y = DrawPawnChoice(view, y, false);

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
            y += 38f;

            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI 头顶标记文字（默认「伴」）");
            y += 28f;
            Settings.aiMarkerText = Widgets.TextField(new Rect(0f, y, 160f, 30f), Settings.aiMarkerText ?? "");
            y += 36f;
            Widgets.Label(new Rect(0f, y, view.width, 24f), "AI 标记颜色（十六进制，如 #4FC3F7）");
            y += 28f;
            Settings.aiMarkerColor = Widgets.TextField(new Rect(0f, y, 160f, 30f), Settings.aiMarkerColor ?? "");
            y += 42f;

            if (Widgets.ButtonText(new Rect(0f, y, 180f, 32f), "立即绑定这两个小人"))
            {
                GameComponent_Companion.ApplyBindings(Settings.companionPawnName, Settings.protagonistPawnName);
                Messages.Message("陪伴：已尝试绑定 " + Settings.companionPawnName + " 和 " + Settings.protagonistPawnName, MessageTypeDefOf.TaskCompletion, false);
            }
            y += 44f;

            Widgets.Label(new Rect(0f, y, view.width, 24f),
                ChatBridge.HasRimTalk
                    ? "聊天显示：已检测到 RimTalk，气泡由 RimTalk 提供" + (ChatBridge.HasTts ? "；TTS 已接入" : "；未检测到 RimTalk TTS")
                    : "聊天显示：未检测到 RimTalk，使用陪伴自带气泡");
            y += 32f;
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
            Settings.apiKey = Widgets.TextField(new Rect(0f, y, view.width, 30f), Settings.apiKey ?? "");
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
            Settings.personaPrompt = Widgets.TextArea(new Rect(0f, y, view.width, 220f), Settings.personaPrompt ?? "");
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
                    GameComponent_Companion.ApplyBindings(Settings.companionPawnName, Settings.protagonistPawnName);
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
