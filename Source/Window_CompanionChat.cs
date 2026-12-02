using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    public class Window_CompanionChat : Window
    {
        private const string InputControlName = "RimCompanionChatInput";
        private string input = "";
        private Vector2 scroll = Vector2.zero;
        private bool inputFocused;
        private bool keepInputFocus = false;
        private bool scrollToBottom = true;
        private int lastChatCount = -1;
        private bool waiting;
        private string pendingReply;
        private BrainAction[] pendingActions;
        private bool pendingSkipActions;
        private string pendingError;
        private readonly object gate = new object();

        public Window_CompanionChat()
        {
            doWindowBackground = false;
            drawShadow = false;
            doCloseX = true;
            closeOnCancel = false;
            closeOnAccept = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
            // 默认不抢键盘/输入法焦点：开窗只显示，用户主动点输入框才进入中文输入。
            focusWhenOpened = false;
            resizeable = true;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(620f, 420f); }
        }

        // 窗口关闭/隐藏时彻底释放键盘与输入法，避免 IME 卡住“抢键”。
        public override void PostClose()
        {
            base.PostClose();
            ReleaseInputFocus();
        }

        public override void OnAcceptKeyPressed()
        {
            // 不因回车直接关闭窗口；回车用于发送。
        }

        public override void DoWindowContents(Rect inRect)
        {
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            try
            {
                // 用 RimWorld 自带的 Mouse.IsOver 判断鼠标是否在聊天窗口内（与 widget 同一 GUI 坐标，无需换算）。
                // 本帧按了鼠标 且 鼠标不在窗口内 => 用户点了窗口外 => 释放焦点+关输入法；否则（打字/点窗口内）不释放。
                try
                {
                    if (Input.GetMouseButtonDown(0) && !Mouse.IsOver(inRect)) ReleaseInputFocus();
                }
                catch { }
                HandleChatEnterKey();
                Widgets.DrawBoxSolid(inRect, new Color(0.04f, 0.06f, 0.08f, 0.58f));
                GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();

                Widgets.Label(new Rect(8f, 4f, inRect.width - 150f, 24f), "陪伴聊天");
                if (Widgets.ButtonText(new Rect(inRect.width - 150f, 2f, 76f, 22f), "释放输入"))
                    ReleaseInputFocus();
                if (Widgets.ButtonText(new Rect(inRect.width - 62f, 2f, 52f, 22f), "隐藏"))
                {
                    Close(true);
                    return;
                }
                Rect chatRect = new Rect(8f, 30f, inRect.width - 16f, inRect.height - 78f);
                DrawChat(chatRect, comp);

                float y = inRect.height - 38f;
                GUI.SetNextControlName(InputControlName);
                input = Widgets.TextField(new Rect(8f, y, inRect.width - 110f, 30f), input ?? "");
                inputFocused = GUI.GetNameOfFocusedControl() == InputControlName;
                // 只有输入框真正获得焦点时才开启输入法；否则关闭 IME，避免聊天窗一直“抢键”。
                try { Input.imeCompositionMode = inputFocused ? IMECompositionMode.Auto : IMECompositionMode.Off; } catch { }
                if (Widgets.ButtonText(new Rect(inRect.width - 96f, y, 88f, 30f), waiting ? "等待..." : "发送") && !waiting)
                {
                    SendChat(input);
                    input = "";
                    keepInputFocus = true;
                    scrollToBottom = true;
                }
                ApplyInputFocusIfNeeded();
            }
            finally
            {
                Text.Font = oldFont;
            }
        }

        private void HandleChatEnterKey()
        {
            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Escape)
            {
                ReleaseInputFocus();
                e.Use();
                return;
            }
            if (waiting) return;
            bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n' || e.character == '\r';
            if (!enter) return;
            if (!inputFocused && GUI.GetNameOfFocusedControl() != InputControlName) return;
            if (string.IsNullOrEmpty(input) || input.Trim().Length == 0) return;
            string text = input;
            input = "";
            SendChat(text);
            keepInputFocus = true;
            scrollToBottom = true;
            e.Use();
        }

        private void ApplyInputFocusIfNeeded()
        {
            if (!keepInputFocus) return;
            keepInputFocus = false;
            GUI.FocusControl(InputControlName);
        }

        private void ReleaseInputFocus()
        {
            keepInputFocus = false;
            inputFocused = false;
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
            try { Input.imeCompositionMode = IMECompositionMode.Off; } catch { }
        }

        private void DrawChat(Rect rect, GameComponent_Companion comp)
        {
            Rect inner = rect.ContractedBy(4f);
            float width = inner.width - 18f;
            string aiPrefix = (RimCompanionMod.Settings == null ? "陪伴" : RimCompanionMod.Settings.companionPawnName) + "：";
            int chatCount = comp == null || comp.chatLines == null ? 0 : comp.chatLines.Count;
            if (chatCount != lastChatCount)
            {
                lastChatCount = chatCount;
                scrollToBottom = true;
            }
            float contentHeight = 0f;
            if (comp != null && comp.chatLines != null)
            {
                foreach (string line in comp.chatLines)
                    contentHeight += Text.CalcHeight(line, width) + 6f;
            }
            Rect view = new Rect(0f, 0f, width, Mathf.Max(contentHeight, inner.height));
            if (scrollToBottom)
            {
                scroll.y = Mathf.Max(0f, view.height - inner.height);
                scrollToBottom = false;
            }
            Widgets.BeginScrollView(inner, ref scroll, view);
            float yy = 0f;
            if (comp != null && comp.chatLines != null)
            {
                foreach (string line in comp.chatLines)
                {
                    float h = Text.CalcHeight(line, width);
                    if (line.StartsWith("你：")) GUI.color = new Color(0.75f, 0.9f, 1f);
                    else if (line.StartsWith(aiPrefix)) GUI.color = new Color(1f, 0.92f, 0.75f);
                    else GUI.color = Color.white;
                    Widgets.Label(new Rect(0f, yy, width, h), line);
                    yy += h + 6f;
                }
            }
            GUI.color = Color.white;
            Widgets.EndScrollView();

            lock (gate)
            {
                if (pendingReply != null)
                {
                    if (comp != null)
                    {
                        if (!pendingSkipActions && pendingActions != null && pendingActions.Length > 0)
                        {
                            Log.Message("[RimCompanion] chat executing " + pendingActions.Length + " action(s)");
                            comp.ExecuteBrainActions(pendingActions);
                        }
                        pendingActions = null;
                        pendingSkipActions = false;
                        if (!string.IsNullOrEmpty(pendingReply))
                        {
                            comp.AddChat((RimCompanionMod.Settings == null ? "陪伴" : RimCompanionMod.Settings.companionPawnName) + (comp.ProtagonistIsGone ? "（自言自语）" : "") + "：" + pendingReply);
                            comp.ShowBubble(comp.GetCompanion(), pendingReply);
                        }
                    }
                    pendingReply = null;
                    waiting = false;
                }
                if (!string.IsNullOrEmpty(pendingError))
                {
                    if (comp != null) comp.AddChat("系统：" + pendingError);
                    pendingError = null;
                    waiting = false;
                }
            }
        }

        private void SendChat(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return;
            Pawn compPawn = comp.GetCompanion();
            Pawn protagonist = comp.GetProtagonist();
            // 主角已死：她仍可自言自语，放行，不弹“找不到主角”。
            bool ghost = comp.ProtagonistIsGone;
            if (compPawn == null)
            {
                comp.AddChat("系统：还没完成绑定——请到设置页选好 AI 小人再点「立即绑定」。");
                return;
            }
            if (protagonist == null && !ghost)
            {
                comp.AddChat("系统：AI 小人在，但主角没找到。请到设置页选好主角再点「立即绑定」。");
                return;
            }
            comp.AddChat("你：" + text);
            bool directHandled = comp.ExecuteDirectCommand(text);
            // 主角已死时：她可以继续陪着说话，但只是“自言自语”，不执行任何动作。
            if (ghost) directHandled = true; // 吞掉动作执行，只保留话语
            waiting = true;
            CompanionBrain.AskChatAsync(text, delegate(string content)
            {
                BrainReply reply = CompanionBrain.ParseReply(content);
                lock (gate)
                {
                    if (reply != null && (!string.IsNullOrEmpty(reply.reply) || (!ghost && reply.actions != null && reply.actions.Length > 0)))
                    {
                        pendingReply = reply.reply ?? "";
                        pendingActions = ghost ? null : reply.actions;
                        pendingSkipActions = ghost ? true : directHandled;
                    }
                    else
                    {
                        string fallback = string.IsNullOrEmpty(content) ? "(没有回复)" : content.Trim();
                        if (fallback.StartsWith("<<TOOLCALLS>>", StringComparison.Ordinal)) fallback = "(没有回复)";
                        pendingReply = fallback;
                        pendingActions = null;
                        pendingSkipActions = false;
                    }
                }
            }, delegate(string error)
            {
                lock (gate) pendingError = error;
            });
        }
    }
}
