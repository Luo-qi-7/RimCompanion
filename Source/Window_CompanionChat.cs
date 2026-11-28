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
        private bool waiting;
        private string pendingReply;
        private BrainAction[] pendingActions;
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
            focusWhenOpened = false;
            resizeable = true;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(620f, 420f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Widgets.DrawBoxSolid(inRect, new Color(0.04f, 0.06f, 0.08f, 0.58f));
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();

            Widgets.Label(new Rect(8f, 4f, inRect.width - 16f, 24f), "陪伴聊天");
            Rect chatRect = new Rect(8f, 30f, inRect.width - 16f, inRect.height - 78f);
            DrawChat(chatRect, comp);

            float y = inRect.height - 38f;
            GUI.SetNextControlName(InputControlName);
            input = Widgets.TextField(new Rect(8f, y, inRect.width - 110f, 30f), input ?? "");
            if (Widgets.ButtonText(new Rect(inRect.width - 96f, y, 88f, 30f), waiting ? "等待..." : "发送") && !waiting)
            {
                SendChat(input);
                input = "";
                ClearInputFocus();
            }
            if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && !waiting)
            {
                SendChat(input);
                input = "";
                ClearInputFocus();
                Event.current.Use();
            }
        }

        private void ClearInputFocus()
        {
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
        }

        private void DrawChat(Rect rect, GameComponent_Companion comp)
        {
            Rect inner = rect.ContractedBy(4f);
            float width = inner.width - 18f;
            string aiPrefix = (RimCompanionMod.Settings == null ? "陪伴" : RimCompanionMod.Settings.companionPawnName) + "：";
            float contentHeight = 0f;
            if (comp != null && comp.chatLines != null)
            {
                foreach (string line in comp.chatLines)
                    contentHeight += Text.CalcHeight(line, width) + 6f;
            }
            Rect view = new Rect(0f, 0f, width, Mathf.Max(contentHeight, inner.height));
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
                if (!string.IsNullOrEmpty(pendingReply))
                {
                    if (comp != null)
                    {
                        if (pendingActions != null && pendingActions.Length > 0)
                        {
                            Log.Message("[RimCompanion] chat executing " + pendingActions.Length + " action(s)");
                            comp.ExecuteBrainActions(pendingActions);
                            pendingActions = null;
                        }
                        comp.AddChat((RimCompanionMod.Settings == null ? "陪伴" : RimCompanionMod.Settings.companionPawnName) + "：" + pendingReply);
                        comp.ShowBubble(comp.GetCompanion(), pendingReply);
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
            if (comp != null)
            {
                if (comp.GetCompanion() == null || comp.GetProtagonist() == null)
                {
                    comp.SetBindings(RimCompanionMod.Settings.companionPawnName, RimCompanionMod.Settings.protagonistPawnName);
                }
                comp.AddChat("你：" + text);
                comp.ExecuteDirectCommand(text);
            }
            waiting = true;
            CompanionBrain.AskAsync(text, delegate(string content)
            {
                BrainReply reply = CompanionBrain.ParseReply(content);
                lock (gate)
                {
                    if (reply != null && !string.IsNullOrEmpty(reply.reply))
                    {
                        pendingReply = reply.reply;
                        pendingActions = reply.actions;
                    }
                    else
                    {
                        pendingReply = string.IsNullOrEmpty(content) ? "(没有回复)" : content.Trim();
                        pendingActions = null;
                    }
                }
            }, delegate(string error)
            {
                lock (gate) pendingError = error;
            });
        }
    }
}
