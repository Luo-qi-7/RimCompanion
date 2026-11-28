using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    public class MainTabWindow_Companion : MainTabWindow
    {
        private string input = "";
        private Vector2 scroll = Vector2.zero;
        private bool waiting;
        private string pendingReply;
        private BrainAction[] pendingActions;
        private string pendingError;
        private readonly object gate = new object();
        private string editCompanion;
        private string editProtagonist;

        public override Vector2 RequestedTabSize
        {
            get { return new Vector2(700f, 760f); }
        }

        public override void PreOpen()
        {
            base.PreOpen();
            if (RimCompanionMod.Settings != null)
            {
                editCompanion = RimCompanionMod.Settings.companionPawnName;
                editProtagonist = RimCompanionMod.Settings.protagonistPawnName;
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (Widgets.ButtonText(new Rect(0f, 0f, 170f, 30f), "打开聊天窗口"))
            {
                OpenChatWindow();
            }
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp != null && RimCompanionMod.Settings != null)
            {
                Pawn companion = GameComponent_Companion.FindPawnByName(RimCompanionMod.Settings.companionPawnName);
                Pawn protagonist = GameComponent_Companion.FindPawnByName(RimCompanionMod.Settings.protagonistPawnName);
                string line = "状态：";
                line += companion == null ? "AI小人未找到" : ("AI=" + companion.LabelShort + (comp.IsAIControlled(companion) ? "（AI控制中）" : "（已交回玩家）"));
                line += "  |  ";
                line += protagonist == null ? "主角未找到" : ("主角=" + protagonist.LabelShort + "  好感 " + Mathf.RoundToInt(comp.GetAffection(companion)).ToString());
                Widgets.Label(new Rect(180f, 5f, inRect.width - 180f, 24f), line);
            }
            RimCompanionMod.DrawSettingsContents(new Rect(0f, 38f, inRect.width, inRect.height - 38f));
        }

        private void OpenChatWindow()
        {
            List<Window> windows = new List<Window>(Find.WindowStack.Windows);
            foreach (Window window in windows)
            {
                if (window is Window_CompanionChat)
                {
                    window.Close(true);
                }
            }
            Find.WindowStack.Add(new Window_CompanionChat());
            Find.MainTabsRoot.EscapeCurrentTab(false);
        }

        private void OpenPawnMenu(bool forCompanion)
        {
            Map map = Find.CurrentMap;
            if (map == null) return;
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (Pawn p in map.mapPawns.FreeColonists)
            {
                string name = p.LabelShort;
                options.Add(new FloatMenuOption(name, delegate
                {
                    if (RimCompanionMod.Settings != null)
                    {
                        if (forCompanion) RimCompanionMod.Settings.companionPawnName = name;
                        else RimCompanionMod.Settings.protagonistPawnName = name;
                        GameComponent_Companion.ApplyBindings(RimCompanionMod.Settings.companionPawnName, RimCompanionMod.Settings.protagonistPawnName);
                    }
                }));
            }
            if (options.Count == 0) options.Add(new FloatMenuOption("当前地图没有殖民者", null));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void DrawChat(Rect rect, GameComponent_Companion comp)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(6f);
            float width = inner.width - 18f;
            string aiPrefix = (RimCompanionMod.Settings == null ? "陪伴" : RimCompanionMod.Settings.companionPawnName) + "：";
            float contentHeight = 0f;
            if (comp != null && comp.chatLines != null)
            {
                foreach (string line in comp.chatLines)
                {
                    contentHeight += Text.CalcHeight(line, width) + 6f;
                }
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
            if (comp != null) comp.AddChat("你：" + text);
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

        private static string EscapeJson(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        }

        private static string ExtractJsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string marker = "\"" + key + "\":";
            int i = json.IndexOf(marker, StringComparison.Ordinal);
            if (i < 0) return null;
            i += marker.Length;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] != '"') return null;
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < json.Length)
            {
                char c = json[i++];
                if (c == '"') break;
                if (c == '\\' && i < json.Length)
                {
                    char n = json[i++];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 'r') sb.Append('\r');
                    else if (n == 't') sb.Append('\t');
                    else sb.Append(n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
