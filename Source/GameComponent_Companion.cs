using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public class GameComponent_Companion : GameComponent
    {
        public static bool AllowAIDraft = false;

        public int boundCompanionId = -1;
        public int boundProtagonistId = -1;
        public bool bindingLocked;
        public List<int> aiPawnIds = new List<int>();
        public List<int> affectionIds = new List<int>();
        public List<float> affectionValues = new List<float>();
        public List<string> memories = new List<string>();
        public List<string> chatLines = new List<string>();
        public string lastBubbleText = "";
        public int lastBubbleTick = -99999;
        private bool boundOnce;
        private bool pollInFlight;
        private readonly object pollLock = new object();
        private string polledReply = "";
        private int polledReplySeq;
        private int lastReplySeq;
        private int followProtagonistId = -1;
        private int followUntilTick;
        private readonly object autoLock = new object();
        private bool autoBusy;
        private int nextAutoTick;
        private string autoReply;
        private BrainAction[] autoActions;
        private string autoError;
        private int lastDangerRating = -1;
        private int nextAffectionTick;
        private bool autoTraceLogged;
        private int lastAutoRescueTick;

        public GameComponent_Companion() : base()
        {
        }

        public GameComponent_Companion(Game game) : this()
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref boundCompanionId, "boundCompanionId", -1);
            Scribe_Values.Look(ref boundProtagonistId, "boundProtagonistId", -1);
            Scribe_Values.Look(ref bindingLocked, "bindingLocked", false);
            Scribe_Collections.Look(ref aiPawnIds, "aiPawnIds", LookMode.Value);
            Scribe_Collections.Look(ref affectionIds, "affectionIds", LookMode.Value);
            Scribe_Collections.Look(ref affectionValues, "affectionValues", LookMode.Value);
            Scribe_Collections.Look(ref memories, "memories", LookMode.Value);
            Scribe_Collections.Look(ref chatLines, "chatLines", LookMode.Value);
            if (aiPawnIds == null) aiPawnIds = new List<int>();
            if (affectionIds == null) affectionIds = new List<int>();
            if (affectionValues == null) affectionValues = new List<float>();
            if (memories == null) memories = new List<string>();
            if (chatLines == null) chatLines = new List<string>();
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            Log.Message("[RimCompanion] ChatBridge: RimTalk=" + ChatBridge.HasRimTalk + " TTS=" + ChatBridge.HasTts);
            if (!boundOnce)
            {
                boundOnce = true;
                if (RimCompanionMod.Settings != null)
                {
                    SetBindings(RimCompanionMod.Settings.companionPawnName, RimCompanionMod.Settings.protagonistPawnName);
                }
            }
        }

        public override void GameComponentOnGUI()
        {
            base.GameComponentOnGUI();
            if (Current.Game == null || Find.CurrentMap == null) return;
            // MapComponent_Companion normally draws this overlay. Some RimWorld
            // versions do not auto-instantiate MapComponents, so fall back here.
            if (Find.CurrentMap.GetComponent<MapComponent_Companion>() != null) return;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Map != Find.CurrentMap) return;

            if (IsAIControlled(companion))
            {
                CompanionOverlay.DrawBadge(companion);
                CompanionOverlay.DrawWorkingName(companion);
            }
            if (!ChatBridge.HasRimTalk && !string.IsNullOrEmpty(lastBubbleText)
                && Find.TickManager != null && Find.TickManager.TicksGame - lastBubbleTick <= 600)
            {
                Vector2 bp = GenMapUI.LabelDrawPosFor(companion, -1.55f);
                float width = 260f;
                float height = Text.CalcHeight(lastBubbleText, width - 16f) + 14f;
                Rect rect = new Rect(bp.x - width / 2f, bp.y - height, width, height);
                GUI.color = new Color(0.08f, 0.13f, 0.2f, 0.9f);
                GUI.DrawTexture(rect, BaseContent.WhiteTex);
                GUI.color = Color.white;
                Widgets.Label(rect.ContractedBy(8f), lastBubbleText);
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            int tick = Find.TickManager.TicksGame;
            if (!autoTraceLogged && RimCompanionMod.Settings != null)
            {
                autoTraceLogged = true;
                Log.Message("[RimCompanion] GameComponentTick alive, autoMode=" + RimCompanionMod.Settings.autoMode + ", tick=" + tick);
            }
            if (tick % 120 == 0 && !pollInFlight)
            {
                PollServer();
            }
            lock (pollLock)
            {
                if (polledReplySeq > lastReplySeq && !string.IsNullOrEmpty(polledReply))
                {
                    lastReplySeq = polledReplySeq;
                    string reply = polledReply;
                    polledReply = "";
                    Pawn companion = GetCompanion();
                    if (companion != null)
                    {
                        AddChat(companion.LabelShort + "：" + reply);
                        ShowBubble(companion, reply);
                    }
                }
            }
            if (tick % 60 == 0 && followProtagonistId >= 0 && tick < followUntilTick)
            {
                Pawn follower = GetCompanion();
                Pawn leader = FindPawnById(followProtagonistId);
                if (follower != null && leader != null && follower.Spawned && leader.Spawned && follower.Map == leader.Map)
                {
                    if (follower.Position.DistanceTo(leader.Position) > 3f)
                    {
                        IntVec3 dest = CellFinder.RandomClosewalkCellNear(leader.Position, leader.Map, 2);
                        if (dest.IsValid) follower.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, dest), JobTag.Misc, false);
                    }
                }
            }
            if (tick % 60 == 0) AutoRescueCheck();
            if (tick % 300 == 0 && RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode)
            {
                Pawn companion = GetCompanion();
                Pawn protagonist = GetProtagonist();
                Map map = Find.CurrentMap;
                if (map != null && companion != null)
                {
                    int danger = (int)map.dangerWatcher.DangerRating;
                    if (lastDangerRating >= 0 && danger != lastDangerRating)
                    {
                        if (danger > lastDangerRating) AdjustNeed(companion, "mood", -3f);
                        else if (danger < lastDangerRating) AdjustNeed(companion, "mood", 2f);
                    }
                    lastDangerRating = danger;
                }
                if (companion != null && protagonist != null && companion.Map == protagonist.Map &&
                    companion.Position.DistanceTo(protagonist.Position) <= 8f && tick >= nextAffectionTick)
                {
                    AddAffection(companion, 0.5f);
                    nextAffectionTick = tick + 15000;
                }
            }
            if (tick % 30 == 0 && RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode)
            {
                lock (autoLock)
                {
                    if (!string.IsNullOrEmpty(autoError))
                    {
                        Log.Warning("[RimCompanion] auto brain: " + autoError);
                        autoError = null;
                    }
                }
                if (nextAutoTick == 0) nextAutoTick = tick + 1800;
                if (!autoBusy && tick >= nextAutoTick)
                {
                    int interval = RimCompanionMod.Settings.chattiness <= 0 ? 7200 : (RimCompanionMod.Settings.chattiness >= 2 ? 1800 : 3600);
                    nextAutoTick = tick + interval;
                    autoBusy = true;
                    Log.Message("[RimCompanion] auto brain request start, tick=" + tick + ", next=" + nextAutoTick);
                    CompanionBrain.AskAsync("先检查当前状态和助手技能。只有存在实际任务（砍树、采集、建造、治疗、救援、搬运等）、发现危险/资源，或距上次对话很久时才回复；否则必须返回空 reply 和空 actions，不要重复问候、不要刷“在身边/出去转转”。如果决定干活，直接给出实际动作并按技能优先级选择工作。", delegate(string content)
                    {
                        BrainReply reply = CompanionBrain.ParseReply(content);
                        lock (autoLock)
                        {
                            if (reply != null && !string.IsNullOrEmpty(reply.reply))
                            {
                                autoReply = reply.reply;
                                autoActions = reply.actions;
                            }
                            autoBusy = false;
                        }
                    }, delegate(string error)
                    {
                        lock (autoLock) { autoError = error; autoBusy = false; }
                    });
                }
                lock (autoLock)
                {
                    if (!string.IsNullOrEmpty(autoReply))
                    {
                        string reply = autoReply;
                        BrainAction[] actions = autoActions;
                        autoReply = null;
                        autoActions = null;
                        Pawn companion = GetCompanion();
                        if (companion != null)
                        {
                            ExecuteBrainActions(actions);
                            AddChat(companion.LabelShort + "：" + reply);
                            ShowBubble(companion, reply);
                        }
                    }
                }
            }
            if (tick % 300 != 0) return;
            if (RimCompanionMod.Settings != null)
            {
                Pawn boundCompanion = GetCompanion();
                Pawn boundProtagonist = GetProtagonist();
                bool nameMismatch =
                    (boundCompanion == null || boundCompanion.LabelShort != RimCompanionMod.Settings.companionPawnName) ||
                    (boundProtagonist == null || boundProtagonist.LabelShort != RimCompanionMod.Settings.protagonistPawnName);
                if (boundCompanionId < 0 || nameMismatch)
                {
                    SetBindings(RimCompanionMod.Settings.companionPawnName, RimCompanionMod.Settings.protagonistPawnName);
                }
            }
            Pawn pawn = FindPawnById(boundCompanionId);
            if (pawn != null && !aiPawnIds.Contains(pawn.thingIDNumber))
            {
                aiPawnIds.Add(pawn.thingIDNumber);
            }
        }

        private void AutoRescueCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null) return;
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastAutoRescueTick < 300) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null || companion.Dead || protagonist.Dead) return;
            if (!companion.Spawned || !protagonist.Spawned || companion.Map != protagonist.Map) return;
            if (companion.Downed || companion.jobs == null) return;
            bool downed = protagonist.Downed;
            float health = protagonist.health != null && protagonist.health.summaryHealth != null
                ? protagonist.health.summaryHealth.SummaryHealthPercent : 1f;
            bool critical = health <= 0.30f;
            if (!downed && !critical) return;
            lastAutoRescueTick = tick;
            if (downed)
            {
                companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Rescue, protagonist), JobTag.Misc, false);
                ShowBubble(companion, "别怕，我马上来救你！");
            }
            else
            {
                companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.TendPatient, protagonist), JobTag.Misc, false);
                ShowBubble(companion, "你先别动，我来给你处理伤口。");
            }
        }

        private void PollServer()
        {
            if (RimCompanionMod.Settings == null || string.IsNullOrEmpty(RimCompanionMod.Settings.serverUrl)) return;
            string url = RimCompanionMod.Settings.serverUrl.TrimEnd('/') + "/api/status";
            pollInFlight = true;
            Task.Run(delegate
            {
                try
                {
                    using (WebClient client = new WebClient())
                    {
                        client.Encoding = Encoding.UTF8;
                        string json = client.DownloadString(url);
                        string reply = ExtractJsonString(json, "last_reply");
                        int seq = ExtractJsonInt(json, "last_reply_seq");
                        lock (pollLock)
                        {
                            polledReply = reply;
                            polledReplySeq = seq;
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    pollInFlight = false;
                }
            });
        }

        private static string ExtractJsonString(string json, string key)
        {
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
                if (c == '"') return sb.ToString();
                if (c == '\\' && i < json.Length)
                {
                    char e = json[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else sb.Append(e);
                }
                else
                {
                    sb.Append(c);
                }
            }
            return null;
        }

        private static int ExtractJsonInt(string json, string key)
        {
            string marker = "\"" + key + "\":";
            int i = json.IndexOf(marker, StringComparison.Ordinal);
            if (i < 0) return 0;
            i += marker.Length;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            int start = i;
            while (i < json.Length && char.IsDigit(json[i])) i++;
            int value;
            return int.TryParse(json.Substring(start, i - start), out value) ? value : 0;
        }

        public static void ApplyBindings(string companionName, string protagonistName)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp != null) comp.SetBindings(companionName, protagonistName);
        }

        public void SetBindings(string companionName, string protagonistName)
        {
            Pawn currentBound = FindPawnById(boundCompanionId);
            if (bindingLocked && currentBound != null && currentBound.LabelShort == companionName)
            {
                return;
            }
            Pawn companion = FindPawnByName(companionName);
            Pawn protagonist = FindPawnByName(protagonistName);
            if (Find.CurrentMap != null)
            {
                List<Pawn> free = Find.CurrentMap.mapPawns.FreeColonistsSpawned.OrderBy(p => p.thingIDNumber).ToList();
                if (companion == null && free.Count > 0)
                {
                    companion = free[0];
                    if (RimCompanionMod.Settings != null) RimCompanionMod.Settings.companionPawnName = companion.LabelShort;
                }
                if (protagonist == null && free.Count > 1)
                {
                    protagonist = free[1];
                    if (RimCompanionMod.Settings != null) RimCompanionMod.Settings.protagonistPawnName = protagonist.LabelShort;
                }
            }
            if (companion != null)
            {
                boundCompanionId = companion.thingIDNumber;
                if (!aiPawnIds.Contains(boundCompanionId)) aiPawnIds.Add(boundCompanionId);
                StripRelations(companion);
            }
            if (protagonist != null)
            {
                boundProtagonistId = protagonist.thingIDNumber;
                UpdateThoughtLabels(protagonist.LabelShort);
            }
            if (companion != null && protagonist != null && companion != protagonist)
            {
                bindingLocked = true;
            }
        }

        private static readonly Dictionary<string, string> ThoughtLabelBase = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> ThoughtDescriptionBase = new Dictionary<string, string>();

        private static void UpdateThoughtLabels(string protagonistName)
        {
            if (string.IsNullOrEmpty(protagonistName)) return;
            foreach (ThoughtDef def in DefDatabase<ThoughtDef>.AllDefs)
            {
                if (def == null || def.defName == null || !def.defName.StartsWith("RimCompanion_") || def.stages == null) continue;
                for (int i = 0; i < def.stages.Count; i++)
                {
                    ThoughtStage stage = def.stages[i];
                    if (stage == null) continue;
                    string key = def.defName + "#" + i;
                    if (!ThoughtLabelBase.ContainsKey(key)) ThoughtLabelBase[key] = stage.label;
                    if (!ThoughtDescriptionBase.ContainsKey(key)) ThoughtDescriptionBase[key] = stage.description;
                    stage.label = ThoughtLabelBase[key].Replace("主角", protagonistName);
                    stage.description = ThoughtDescriptionBase[key].Replace("主角", protagonistName);
                }
            }
        }

        private void StripRelations(Pawn companion)
        {
            if (companion == null || Find.Maps == null) return;
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn other in map.mapPawns.AllPawnsSpawned)
                {
                    if (other == null || other == companion || other.Dead) continue;
                    List<DirectPawnRelation> own = new List<DirectPawnRelation>(companion.relations.DirectRelations);
                    foreach (DirectPawnRelation rel in own)
                    {
                        if (rel.otherPawn == other) companion.relations.RemoveDirectRelation(rel);
                    }
                    List<DirectPawnRelation> theirs = new List<DirectPawnRelation>(other.relations.DirectRelations);
                    foreach (DirectPawnRelation rel in theirs)
                    {
                        if (rel.otherPawn == companion) other.relations.RemoveDirectRelation(rel);
                    }
                }
            }
        }

        public bool IsCompanion(Pawn p)
        {
            if (p == null) return false;
            if (p.thingIDNumber == boundCompanionId) return true;
            return RimCompanionMod.Settings != null && p.LabelShort == RimCompanionMod.Settings.companionPawnName;
        }

        public bool IsProtagonist(Pawn p)
        {
            return p != null && p.thingIDNumber == boundProtagonistId;
        }

        public bool IsAIControlled(Pawn p)
        {
            return p != null && IsCompanion(p) && aiPawnIds.Contains(p.thingIDNumber);
        }

        public void ToggleAIControl(Pawn p)
        {
            if (p == null) return;
            if (aiPawnIds.Contains(p.thingIDNumber))
            {
                aiPawnIds.Remove(p.thingIDNumber);
                Messages.Message(p.LabelShort + "：已交回玩家控制。", MessageTypeDefOf.TaskCompletion, false);
            }
            else
            {
                aiPawnIds.Add(p.thingIDNumber);
                Messages.Message(p.LabelShort + "：已交给AI控制。", MessageTypeDefOf.TaskCompletion, false);
            }
        }

        public Pawn GetProtagonist()
        {
            Pawn p = FindPawnById(boundProtagonistId);
            if (p != null) return p;
            if (RimCompanionMod.Settings != null && !string.IsNullOrEmpty(RimCompanionMod.Settings.protagonistPawnName))
            {
                p = FindPawnByName(RimCompanionMod.Settings.protagonistPawnName);
                if (p != null) return p;
            }
            if (Find.CurrentMap != null)
            {
                List<Pawn> free = Find.CurrentMap.mapPawns.FreeColonistsSpawned.OrderBy(x => x.thingIDNumber).ToList();
                if (free.Count > 1)
                {
                    boundProtagonistId = free[1].thingIDNumber;
                    if (RimCompanionMod.Settings != null) RimCompanionMod.Settings.protagonistPawnName = free[1].LabelShort;
                    return free[1];
                }
            }
            return null;
        }

        public float GetAffection(Pawn p)
        {
            if (p == null) return 0f;
            int idx = affectionIds.IndexOf(p.thingIDNumber);
            if (idx < 0 || idx >= affectionValues.Count) return 50f;
            return affectionValues[idx];
        }

        public void AddAffection(Pawn p, float delta)
        {
            if (p == null) return;
            int idx = affectionIds.IndexOf(p.thingIDNumber);
            if (idx < 0)
            {
                affectionIds.Add(p.thingIDNumber);
                affectionValues.Add(50f);
                idx = affectionIds.Count - 1;
            }
            float v = affectionValues[idx] + delta;
            affectionValues[idx] = v < 0f ? 0f : (v > 100f ? 100f : v);
        }

        public void AddMemory(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            memories.Add(line);
            while (memories.Count > 30) memories.RemoveAt(0);
        }

        public void AddChat(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            chatLines.Add(line);
            while (chatLines.Count > 80) chatLines.RemoveAt(0);
        }

        public void ShowBubble(Pawn speaker, string text)
        {
            if (speaker == null || string.IsNullOrEmpty(text)) return;
            lastBubbleText = text;
            lastBubbleTick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            ChatBridge.PushLine(speaker, text);
        }

        public Pawn GetCompanion()
        {
            Pawn p = FindPawnById(boundCompanionId);
            if (p != null) return p;
            if (RimCompanionMod.Settings != null && !string.IsNullOrEmpty(RimCompanionMod.Settings.companionPawnName))
            {
                p = FindPawnByName(RimCompanionMod.Settings.companionPawnName);
                if (p != null) return p;
            }
            if (Find.CurrentMap != null)
            {
                List<Pawn> free = Find.CurrentMap.mapPawns.FreeColonistsSpawned.OrderBy(x => x.thingIDNumber).ToList();
                if (free.Count > 0)
                {
                    boundCompanionId = free[0].thingIDNumber;
                    if (!aiPawnIds.Contains(boundCompanionId)) aiPawnIds.Add(boundCompanionId);
                    if (RimCompanionMod.Settings != null) RimCompanionMod.Settings.companionPawnName = free[0].LabelShort;
                    return free[0];
                }
            }
            return null;
        }

        private static Pawn FindPawnById(int id)
        {
            if (id < 0 || Find.Maps == null) return null;
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p != null && p.thingIDNumber == id && !p.Dead) return p;
                }
            }
            return null;
        }

        public static Pawn FindPawnByName(string name)
        {
            if (string.IsNullOrEmpty(name) || Find.Maps == null) return null;
            string want = name.Trim();
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == null || p.Dead || !p.RaceProps.Humanlike) continue;
                    if (p.LabelShort == want || p.Label == want || (p.Name != null && (p.Name.ToStringShort == want || p.Name.ToStringFull == want)))
                        return p;
                }
            }
            return null;
        }

        public static string BuildStateText()
        {
            if (Current.Game == null || Find.CurrentMap == null) return "当前没有进入地图。";
            GameComponent_Companion comp = Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return "当前没有陪伴组件。";
            Pawn companion = comp.GetCompanion();
            Pawn protagonist = comp.GetProtagonist();
            StringBuilder sb = new StringBuilder();
            AppendPawnState(sb, "助手", companion);
            AppendPawnState(sb, "主角", protagonist);
            Map map = Find.CurrentMap;
            if (map != null)
            {
                int enemies = 0;
                if (map.mapPawns != null)
                {
                    foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                    {
                        if (p != null && !p.Dead && p.HostileTo(Faction.OfPlayer)) enemies++;
                    }
                }
                sb.AppendLine("地图：天气=" + (map.weatherManager == null ? "?" : map.weatherManager.curWeather.label) +
                              " 危险=" + (map.dangerWatcher == null ? "?" : map.dangerWatcher.DangerRating.ToString()) +
                              " 敌人=" + enemies);
            }
            if (comp.memories != null && comp.memories.Count > 0)
            {
                sb.AppendLine("最近记忆：");
                int start = Math.Max(0, comp.memories.Count - 5);
                for (int i = start; i < comp.memories.Count; i++) sb.AppendLine("- " + comp.memories[i]);
            }
            return sb.ToString();
        }

        private static void AppendPawnState(StringBuilder sb, string label, Pawn p)
        {
            if (p == null)
            {
                sb.AppendLine(label + "：未找到");
                return;
            }
            string mood = p.needs != null && p.needs.mood != null ? (p.needs.mood.CurLevelPercentage * 100f).ToString("0") : "?";
            string food = p.needs != null && p.needs.food != null ? (p.needs.food.CurLevelPercentage * 100f).ToString("0") : "?";
            string rest = p.needs != null && p.needs.rest != null ? (p.needs.rest.CurLevelPercentage * 100f).ToString("0") : "?";
            int health = p.health != null ? (int)(p.health.summaryHealth.SummaryHealthPercent * 100f) : 100;
            sb.AppendLine(label + "：" + p.LabelShort + " 位置=" + p.Position.x + ":" + p.Position.z +
                          " 健康=" + health + " 心情=" + mood + " 食物=" + food + " 休息=" + rest +
                          " 状态=" + (p.kindDef == null ? "" : p.kindDef.label) + (p.Downed ? " 倒地" : "") + (p.Dead ? " 死亡" : "") +
                          " 当前工作=" + (p.CurJobDef == null ? "无" : p.CurJobDef.label));
            if (p.skills != null && p.skills.skills != null)
            {
                List<SkillRecord> skills = new List<SkillRecord>();
                foreach (SkillRecord sr in p.skills.skills)
                {
                    if (sr != null && sr.def != null && sr.Level > 0) skills.Add(sr);
                }
                skills.Sort(delegate(SkillRecord a, SkillRecord b) { return b.Level.CompareTo(a.Level); });
                sb.Append(label + " 技能：");
                int count = Math.Min(8, skills.Count);
                for (int i = 0; i < count; i++)
                {
                    if (i > 0) sb.Append("，");
                    sb.Append(skills[i].def.label + "=" + skills[i].Level);
                }
                sb.AppendLine();
            }
        }

        public bool ExecuteDirectCommand(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned) return false;
            if (text.Contains("砍树") || text.Contains("木头") || text.Contains("找棵树"))
            {
                DesignateNearestPlant(companion, true, DesignationDefOf.CutPlant);
                ShowBubble(companion, "好，我这就去砍树。");
                return true;
            }
            if (text.Contains("跟着我") || text.Contains("跟我") || text.Contains("过来"))
            {
                Pawn leader = GetProtagonist();
                if (leader != null)
                {
                    followProtagonistId = leader.thingIDNumber;
                    followUntilTick = Find.TickManager.TicksGame + 1800;
                    companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, CellFinder.RandomClosewalkCellNear(leader.Position, leader.Map, 2)), JobTag.Misc, false);
                    ShowBubble(companion, "好，我跟着你。");
                    return true;
                }
            }
            if (text.Contains("治疗") || text.Contains("救我") || text.Contains("受伤"))
            {
                RescueProtagonist(companion);
                return true;
            }
            return false;
        }

        public void ExecuteBrainActions(BrainAction[] actions)
        {
            if (actions == null || actions.Length == 0) return;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned) return;
            for (int i = 0; i < actions.Length; i++)
            {
                BrainAction a = actions[i];
                if (a == null || string.IsNullOrEmpty(a.tool)) continue;
                try
                {
                    Log.Message("[RimCompanion] executing action " + a.tool + " for " + companion.LabelShort);
                    switch (a.tool)
                    {
                        case "say":
                            if (!string.IsNullOrEmpty(a.text)) ShowBubble(companion, a.text);
                            break;
                        case "follow_player":
                            Pawn leader = GetProtagonist();
                            if (leader != null)
                            {
                                followProtagonistId = leader.thingIDNumber;
                                followUntilTick = Find.TickManager.TicksGame + 1800;
                                companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, CellFinder.RandomClosewalkCellNear(leader.Position, leader.Map, 2)), JobTag.Misc, false);
                            }
                            break;
                        case "move_to":
                            companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, new IntVec3(a.x, 0, a.z)), JobTag.Misc, false);
                            break;
                        case "chop_nearest_tree":
                            DesignateNearestPlant(companion, true, DesignationDefOf.CutPlant);
                            break;
                        case "harvest_nearest_berry":
                            DesignateNearestPlant(companion, false, DesignationDefOf.HarvestPlant);
                            break;
                        case "treat_player":
                            Pawn patient = GetProtagonist();
                            if (patient != null) companion.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.TendPatient, patient), JobTag.Misc, false);
                            break;
                        case "rescue_player":
                            RescueProtagonist(companion);
                            break;
                        case "set_need":
                            ApplyNeed(companion, a.need, a.amount);
                            break;
                        case "add_affection":
                            AddAffection(companion, a.amount);
                            break;
                        case "draft":
                            if (companion.drafter != null)
                            {
                                bool oldAllow = AllowAIDraft;
                                AllowAIDraft = true;
                                try { companion.drafter.Drafted = true; }
                                finally { AllowAIDraft = oldAllow; }
                            }
                            break;
                        case "attack_all":
                            AttackNearestEnemy(companion);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning("[RimCompanion] action " + a.tool + " failed: " + ex.Message);
                }
            }
        }

        private static void DesignateNearestPlant(Pawn pawn, bool tree, DesignationDef def)
        {
            if (pawn == null || pawn.Map == null) return;
            Plant best = null;
            float dist = float.MaxValue;
            foreach (Thing t in pawn.Map.listerThings.AllThings)
            {
                Plant p = t as Plant;
                if (p == null || !p.Spawned || p.Destroyed) continue;
                if (p.def.plant == null || p.def.plant.IsTree != tree) continue;
                if (!p.HarvestableNow) continue;
                float d = p.Position.DistanceTo(pawn.Position);
                if (d < dist) { dist = d; best = p; }
            }
            if (best != null)
            {
                if (pawn.Map.designationManager.DesignationOn(best, def) == null)
                {
                    pawn.Map.designationManager.AddDesignation(new Designation(best, def));
                }
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(tree ? JobDefOf.CutPlant : JobDefOf.Harvest, best), JobTag.Misc, false);
            }
        }

        private void RescueProtagonist(Pawn companion)
        {
            Pawn protagonist = GetProtagonist();
            if (protagonist == null) return;
            if (protagonist.health != null)
            {
                foreach (Hediff h in protagonist.health.hediffSet.hediffs.ToList())
                {
                    if (h is Hediff_Injury) protagonist.health.RemoveHediff(h);
                }
            }
            if (protagonist.Downed || protagonist.Position.DistanceTo(companion.Position) > 20f)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(companion.Position, companion.Map, 2);
                if (cell.IsValid) protagonist.Position = cell;
            }
            ShowBubble(companion, "别怕，我在。先把你从危险里拉出来。");
        }

        private static void ApplyNeed(Pawn pawn, string need, float amount)
        {
            if (pawn == null || pawn.needs == null) return;
            Need target = null;
            if (need == "mood") target = pawn.needs.mood;
            else if (need == "food") target = pawn.needs.food;
            else if (need == "rest") target = pawn.needs.rest;
            else if (need == "joy") target = pawn.needs.joy;
            if (target != null) target.CurLevelPercentage = Mathf.Clamp01(amount / 100f);
        }

        private static void AdjustNeed(Pawn pawn, string need, float deltaPercent)
        {
            if (pawn == null || pawn.needs == null) return;
            Need target = null;
            if (need == "mood") target = pawn.needs.mood;
            else if (need == "food") target = pawn.needs.food;
            else if (need == "rest") target = pawn.needs.rest;
            else if (need == "joy") target = pawn.needs.joy;
            if (target != null) target.CurLevelPercentage = Mathf.Clamp01(target.CurLevelPercentage + deltaPercent / 100f);
        }

        private static void AttackNearestEnemy(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return;
            Pawn enemy = null;
            float dist = float.MaxValue;
            foreach (Pawn p in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (p == null || p.Dead || !p.HostileTo(Faction.OfPlayer)) continue;
                float d = p.Position.DistanceTo(pawn.Position);
                if (d < dist) { dist = d; enemy = p; }
            }
            if (enemy != null)
            {
                if (pawn.drafter != null)
                {
                    bool oldAllow = AllowAIDraft;
                    AllowAIDraft = true;
                    try { pawn.drafter.Drafted = true; }
                    finally { AllowAIDraft = oldAllow; }
                }
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.AttackMelee, enemy), JobTag.Misc, false);
            }
        }
    }
}
