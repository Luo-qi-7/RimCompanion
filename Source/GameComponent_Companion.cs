using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    public partial class GameComponent_Companion : GameComponent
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
        private float lastAutoErrorShownAt = -9999f;
        private string lastAutoChatText;
        private int lastDangerRating = -1;
        private int nextAffectionTick;
        private bool autoTraceLogged;
        private int lastAutoRescueTick;
        private bool protagonistDeathHandled;
        private int protagonistLostLastTick = -1;
        private int lastDeathCheckTick;
        public List<string> whimHistory = new List<string>();
        public string activeGuide = "";
        public List<string> completedGuides = new List<string>();
        private bool whimBusy;
        private int nextWhimTick;
        private string whimError;
        private Pawn cachedCompanion;
        private Pawn cachedProtagonist;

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
            Scribe_Values.Look(ref protagonistDeathHandled, "protagonistDeathHandled", false);
            Scribe_Values.Look(ref protagonistLostLastTick, "protagonistLostLastTick", -1);
            Scribe_Values.Look(ref bindingLocked, "bindingLocked", false);
            Scribe_Collections.Look(ref aiPawnIds, "aiPawnIds", LookMode.Value);
            Scribe_Collections.Look(ref affectionIds, "affectionIds", LookMode.Value);
            Scribe_Collections.Look(ref affectionValues, "affectionValues", LookMode.Value);
            Scribe_Collections.Look(ref memories, "memories", LookMode.Value);
            Scribe_Collections.Look(ref chatLines, "chatLines", LookMode.Value);
            Scribe_Collections.Look(ref whimHistory, "whimHistory", LookMode.Value);
            Scribe_Values.Look(ref activeGuide, "activeGuide", "");
            Scribe_Collections.Look(ref completedGuides, "completedGuides", LookMode.Value);
            if (aiPawnIds == null) aiPawnIds = new List<int>();
            if (completedGuides == null) completedGuides = new List<string>();
            if (affectionIds == null) affectionIds = new List<int>();
            if (affectionValues == null) affectionValues = new List<float>();
            if (memories == null) memories = new List<string>();
            if (chatLines == null) chatLines = new List<string>();
            if (whimHistory == null) whimHistory = new List<string>();
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            followProtagonistId = -1;
            followUntilTick = 0;
            SanitizeChatLines();
            Log.Message("[RimCompanion] ChatBridge: RimTalk=" + ChatBridge.HasRimTalk + " TTS=" + ChatBridge.HasTts);
        }

        private void SanitizeChatLines()
        {
            if (chatLines == null) return;
            List<string> cleaned = new List<string>();
            string lastSpeaker = "";
            foreach (string line in chatLines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                int colon = line.IndexOf('：');
                string speaker = colon > 0 ? line.Substring(0, colon) : "";
                bool consecutiveAi = !string.IsNullOrEmpty(speaker) && speaker == lastSpeaker && speaker != "你" && speaker != "系统";
                bool duplicate = cleaned.Count > 0 && SimilarChatLine(cleaned[cleaned.Count - 1], line);
                if (consecutiveAi || duplicate) continue;
                cleaned.Add(line);
                lastSpeaker = speaker;
            }
            while (cleaned.Count > 80) cleaned.RemoveAt(0);
            chatLines = cleaned;
        }

        private static bool SimilarChatLine(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string x = a.Replace(" ", "").Replace("，", "").Replace("。", "").Replace("！", "").Replace("？", "");
            string y = b.Replace(" ", "").Replace("，", "").Replace("。", "").Replace("！", "").Replace("？", "");
            if (x == y) return true;
            if (x.Length >= 10 && y.Length >= 10 && (x.Contains(y) || y.Contains(x))) return true;
            return false;
        }

        public override void GameComponentOnGUI()
        {
            base.GameComponentOnGUI();
            if (Event.current != null && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F8)
            {
                RimCompanionMod.ToggleChatWindow();
                Event.current.Use();
            }
            if (Current.Game == null || Find.CurrentMap == null) return;
            // MapComponent_Companion normally draws this overlay. Some RimWorld
            // versions do not auto-instantiate MapComponents, so fall back here.
            if (Find.CurrentMap.GetComponent<MapComponent_Companion>() != null) return;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned || companion.Map != Find.CurrentMap) return;

            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            try
            {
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
            finally
            {
                Text.Font = oldFont;
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            int tick = Find.TickManager.TicksGame;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rimcompanion-selftest") >= 0)
                RunDlcSelfTest();

            if (tick % 30 == 0)
            {
                Pawn companion = GetCompanion();
                if (companion != null && IsAIControlled(companion) && companion.mindState != null)
                {
                    companion.mindState.canFleeIndividual = false;
                    if (companion.mindState.mentalStateHandler != null)
                    {
                        companion.mindState.mentalStateHandler.neverFleeIndividual = true;
                        if (companion.InMentalState && companion.MentalStateDef != null &&
                            (companion.MentalStateDef.defName == "PanicFlee" || companion.MentalStateDef.defName == "PanicFleeFire"))
                        {
                            try
                            {
                                Traverse.Create(companion.mindState.mentalStateHandler).Method("ClearMentalStateDirect").GetValue();
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }

            if (!autoTraceLogged && RimCompanionMod.Settings != null)
            {
                autoTraceLogged = true;
                Log.Message("[RimCompanion] GameComponentTick alive, autoMode=" + RimCompanionMod.Settings.autoMode + ", tick=" + tick);
            }
            if (tick % 600 == 0 && !pollInFlight)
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
                    if (!leader.Downed && !IsPlayerCareJob(follower) && follower.Position.DistanceTo(leader.Position) > 3f)
                    {
                        IntVec3 dest = CellFinder.RandomClosewalkCellNear(leader.Position, leader.Map, 2);
                        if (dest.IsValid) follower.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, dest), JobTag.Misc, false);
                    }
                }
            }
            if (tick % 60 == 0) { AutoRescueCheck(); AutoProtagonistDeathCheck(); }
            if (tick % 60 == 0) AutoNeedsCheck();
            if (tick % 120 == 0) AutoResearchCheck();
            if (tick % 30 == 0) AutoWhimCheck();
            if (tick % 60 == 0) AutoMentalStateTalk();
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
                if (companion != null && protagonist != null)
                {
                    EnsureOpinionMemory(companion, protagonist,
                        Mathf.Clamp(80 + Mathf.RoundToInt(GetAffection(companion) * 0.2f), 80, 100),
                        "对主角的好感");
                    if (companion.Map == protagonist.Map && companion.Position.DistanceTo(protagonist.Position) <= 8f && tick >= nextAffectionTick)
                    {
                        AddAffection(companion, 0.5f);
                        nextAffectionTick = tick + 15000;
                    }
                }
            }
            if (tick % 30 == 0 && RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode)
            {
                lock (autoLock)
                {
                    if (!string.IsNullOrEmpty(autoError))
                    {
                        Log.Warning("[RimCompanion] auto brain: " + autoError);
                        // 达到上限、密钥错误、连不上这类玩家需要知道的情况，在聊天里提示一次（10 分钟内不重复）。
                        if (Time.realtimeSinceStartup - lastAutoErrorShownAt > 600f)
                        {
                            lastAutoErrorShownAt = Time.realtimeSinceStartup;
                            AddChat("系统：自动思考失败——" + autoError);
                        }
                        autoError = null;
                    }
                }
                if (nextAutoTick == 0) nextAutoTick = tick + 1800;
                if (!autoBusy && tick >= nextAutoTick)
                {
                    int interval = Mathf.Clamp(RimCompanionMod.Settings.decisionIntervalSeconds, 10, 300) * 60;
                    nextAutoTick = tick + interval;
                    autoBusy = true;
                    // 思考时不打断“正在进行的工作”：只有发呆/游荡这类空闲 Job 才强制停下，
                    // 否则砍树/搬运/建造干到一半就被打断，会表现为“工作做一半跑去干别的”。
                    if (RimCompanionMod.Settings.pauseWhenThinking)
                    {
                        Pawn thinking = GetCompanion();
                        if (thinking != null && thinking.jobs != null && thinking.CurJob != null
                            && IsIdleJob(thinking.CurJobDef))
                        {
                            thinking.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                        }
                    }
                    Log.Message("[RimCompanion] auto brain request start, tick=" + tick + ", next=" + nextAutoTick);
                    CompanionBrain.AskAsync("当前状态已经在上下文里。不要每次调用 colonist_status，也不要重复问候或刷“在身边”；只有需要精确数值时才查状态。不要主动找树砍，也不要为了显得勤快去砍木头；只有玩家明确下达采集/建造/搬运/战斗任务、出现危险或生存必需时才动手。空闲时待在附近休息或偶尔自然闲聊，不要主动跟随玩家；只有玩家明确说“跟着我/跟随我”时才执行 follow_player。如果玩家确实交代了活，直接给出实际动作并执行，不要只回复要去。极重要：不要复读——如果你最近已经就同一件事（同一个计划/同一句话的意思）说过，就不要再提，除非状态发生了实质变化；不要反复汇报同一个未完成的计划，也不要连续说几句意思相同的话。", delegate(string content)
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
                    }, false, true);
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
                        bool hasRealAction = false;
                        if (actions != null)
                        {
                            foreach (BrainAction action in actions)
                            {
                                if (action != null && !string.IsNullOrEmpty(action.tool)
                                    && action.tool != "say" && action.tool != "no_action")
                                {
                                    hasRealAction = true;
                                    break;
                                }
                            }
                        }
                        if (companion != null)
                        {
                            ExecuteBrainActions(actions);
                            // 自动大脑只播报真正执行了动作的结果，避免无人操作时反复刷“晒太阳”式闲聊。
                            // 且抑制与上一条自动发言高度相似的内容，减少复读。
                            if (hasRealAction && !SimilarChatLine(lastAutoChatText, reply))
                            {
                                lastAutoChatText = reply;
                                AddChat(companion.LabelShort + "：" + reply);
                                ShowBubble(companion, reply);
                            }
                        }
                    }
                }
            }
            if (tick % 300 != 0) return;
            Pawn pawn = FindPawnById(boundCompanionId);
            if (pawn != null && !aiPawnIds.Contains(pawn.thingIDNumber))
            {
                aiPawnIds.Add(pawn.thingIDNumber);
            }
        }

        private static bool HasTendableInjury(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null) return false;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff != null && hediff.TendableNow()) return true;
            }
            return false;
        }

        private void AutoRescueCheck()
        {
            if (Current.Game == null || Find.CurrentMap == null) return;
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastAutoRescueTick < 300) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null || companion.Dead || protagonist.Dead) return;
            if (companion.Downed || companion.jobs == null) return;
            // 主角倒地/垂危可能和助手不在同一张图（被打退、传送、跨图），这里也要能去救。
            bool sameMap = protagonist.Spawned && companion.Spawned && companion.Map == protagonist.Map;
            bool downed = protagonist.Downed;
            float health = protagonist.health != null && protagonist.health.summaryHealth != null
                ? protagonist.health.summaryHealth.SummaryHealthPercent : 1f;
            bool critical = health <= 0.30f;
            bool injured = HasTendableInjury(protagonist);
            if (!downed && !critical && !injured) return;
            // 一旦倒地/垂危必须优先救：不再因“手头有活”或“正在照护别人”而跳过。
            bool urgent = downed || critical;
            if (!urgent && !sameMap) return;
            if (!urgent && companion.CurJobDef == JobDefOf.TendPatient) return;
            if (!urgent && companion.CurJobDef == JobDefOf.Rescue) return;
            if (!urgent && companion.CurJob != null && !IsIdleJob(companion.CurJobDef)) return;
            if (urgent && protagonist.Spawned && companion.Spawned && companion.Map == protagonist.Map
                && (companion.CurJobDef == JobDefOf.TendPatient || companion.CurJobDef == JobDefOf.Rescue)
                && IsPlayerCareJob(companion)) return;
            lastAutoRescueTick = tick;
            if (!sameMap)
            {
                // 跨图：直接把助手传送到主角身边，再按正常流程救援。
                if (protagonist.Spawned && protagonist.Map != null && companion.Spawned && companion.Map != null)
                {
                    try { companion.DeSpawn(); } catch { }
                    try { GenSpawn.Spawn(companion, CellFinder.RandomClosewalkCellNear(protagonist.Position, protagonist.Map, 3), protagonist.Map, WipeMode.Vanish); } catch { }
                    AddChat("系统：" + companion.LabelShort + " 赶到 " + protagonist.LabelShort + " 身边了。");
                    ShowBubble(companion, "我来了！撑住！");
                }
                return;
            }
            Thing medicine = HealthAIUtility.FindBestMedicine(companion, protagonist);
            if (downed)
            {
                Building_Bed bed = RestUtility.FindBedFor(protagonist, companion, false, false);
                if (bed == null) bed = RestUtility.FindBedFor(protagonist, companion, false, true);
                if (bed != null)
                {
                    Job rescueJob = JobMaker.MakeJob(JobDefOf.Rescue, protagonist, bed);
                    rescueJob.count = 1;
                    companion.jobs.TryTakeOrderedJob(rescueJob, JobTag.Misc, true);
                    ShowBubble(companion, "别怕，我马上来救你！");
                }
                else
                {
                    Job tendJob = medicine != null
                        ? JobMaker.MakeJob(JobDefOf.TendPatient, protagonist, medicine)
                        : JobMaker.MakeJob(JobDefOf.TendPatient, protagonist);
                    tendJob.count = 1;
                    companion.jobs.TryTakeOrderedJob(tendJob, JobTag.Misc, true);
                    ShowBubble(companion, "没找到床位，我先给你处理伤口。");
                }
            }
            else
            {
                Job tendJob = medicine != null
                    ? JobMaker.MakeJob(JobDefOf.TendPatient, protagonist, medicine)
                    : JobMaker.MakeJob(JobDefOf.TendPatient, protagonist);
                tendJob.count = 1;
                companion.jobs.TryTakeOrderedJob(tendJob, JobTag.Misc, urgent);
                ShowBubble(companion, medicine != null ? "你先别动，我拿药来给你处理伤口。" : "你先别动，我来给你处理伤口。");
            }
        }

        // 每 60 tick 检查主角是否死亡；一旦死亡触发告别与后续收尸。
        private void AutoProtagonistDeathCheck()
        {
            if (Current.Game == null || Find.Maps == null) return;
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (tick - lastDeathCheckTick < 60) return;
            lastDeathCheckTick = tick;
            if (protagonistDeathHandled) return;
            if (boundProtagonistId < 0) return;
            Pawn dead = GetDeadProtagonist();
            if (dead == null) return;
            Pawn companion = GetCompanion();
            OnProtagonistDied(dead, companion);
            if (companion != null && !companion.Dead && !companion.Downed)
                TryBuryProtagonist(companion);
        }

        // 去找已死亡的主角，处理后事（收尸进棺/坟/房间），并触发一次告别。
        private void TryBuryProtagonist(Pawn companion)
        {
            Pawn protagonist = GetDeadProtagonist();
            if (protagonist == null || companion == null || companion.Dead || companion.Downed) return;
            if (!companion.Spawned || companion.jobs == null) return;
            if (IsProtectedJob(companion)) return;
            Corpse corpse = protagonist.Corpse;
            if (corpse == null || corpse.Destroyed || !corpse.Spawned) return;
            Building building = null;
            try { building = corpse.Map.listerBuildings.allBuildingsColonist.FirstOrDefault(b => b is Building_CorpseCasket); } catch { }
            Job job;
            if (building != null)
                job = JobMaker.MakeJob(JobDefOf.HaulToContainer, corpse, building);
            else
                job = JobMaker.MakeJob(JobDefOf.HaulToCell, corpse, CellFinder.RandomClosewalkCellNear(corpse.Position, corpse.Map, 6));
            job.count = 1;
            companion.jobs.TryTakeOrderedJob(job, JobTag.Misc, false);
            ShowBubble(companion, "我带你回家……");
        }

        private Pawn GetDeadProtagonist()
        {
            if (protagonistDeathHandled) return null;
            if (boundProtagonistId < 0 || Find.Maps == null) return null;
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p != null && p.thingIDNumber == boundProtagonistId && p.Dead) return p;
                }
            }
            try
            {
                foreach (Pawn p in Find.WorldPawns.AllPawnsAliveOrDead)
                {
                    if (p != null && p.thingIDNumber == boundProtagonistId && p.Dead) return p;
                }
            }
            catch { }
            return null;
        }
        // 主角死亡：给AI助手留下永久记忆 + 长时间的心情打击 + 一次告别聊天。
        private void OnProtagonistDied(Pawn protagonist, Pawn companion)
        {
            protagonistDeathHandled = true;
            if (companion != null)
            {
                ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail("RimCompanion_ProtagonistDead");
                if (def != null)
                {
                    try { companion.needs.mood.thoughts.memories.TryGainMemory(def); } catch { }
                }
                AddMoodMemoryForHours(companion, -20f, 60f, "永远失去 " + protagonist.LabelShort);
                ShowBubble(companion, "……你先睡一觉，我在这。");
            }
            AddChat("系统：" + (companion == null ? "助手" : companion.LabelShort) + " 送走了 " + (protagonist == null ? "主角" : protagonist.LabelShort) + "，整个人空了下来。");
            AddMemory("永别：" + (protagonist == null ? "主角" : protagonist.LabelShort) + " 离开了。");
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
            if (bindingLocked && currentBound != null)
            {
                if (currentBound.LabelShort != companionName)
                {
                    Messages.Message("AI 小人已经绑定，不能更换。", MessageTypeDefOf.RejectInput, false);
                }
                return;
            }
            if (string.IsNullOrEmpty(companionName) || string.IsNullOrEmpty(protagonistName))
            {
                Messages.Message("请先选择 AI 小人和主角，再点「立即绑定」。", MessageTypeDefOf.RejectInput, false);
                return;
            }
            Pawn companion = FindPawnByName(companionName);
            Pawn protagonist = FindPawnByName(protagonistName);
            if (companion == null || protagonist == null)
            {
                Messages.Message("找不到绑定的 AI 小人或主角，请重新选择。", MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (companion != null && protagonist != null && companion == protagonist)
            {
                Messages.Message("AI 小人和主角不能是同一个殖民者。", MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (companion != null)
            {
                boundCompanionId = companion.thingIDNumber;
                cachedCompanion = companion;
                if (!aiPawnIds.Contains(boundCompanionId)) aiPawnIds.Add(boundCompanionId);
                StripRelations(companion);
                }
            if (protagonist != null)
            {
                boundProtagonistId = protagonist.thingIDNumber;
                cachedProtagonist = protagonist;
                UpdateThoughtLabels(protagonist.LabelShort);
            }
            if (companion != null && protagonist != null && companion != protagonist)
            {
                bindingLocked = true;
                EnsureOpinionMemory(companion, protagonist, 80, "对主角的好感");
                AddMemory("绑定：" + companion.LabelShort + " 对主角的好感很高。");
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
            if (companion == null || companion.relations == null) return;
            List<DirectPawnRelation> own = new List<DirectPawnRelation>(companion.relations.DirectRelations);
            foreach (DirectPawnRelation rel in own)
            {
                if (rel == null) continue;
                Pawn other = rel.otherPawn;
                if (other != null && other != companion && other.relations != null)
                {
                    List<DirectPawnRelation> theirs = new List<DirectPawnRelation>(other.relations.DirectRelations);
                    foreach (DirectPawnRelation reverse in theirs)
                    {
                        if (reverse != null && reverse.otherPawn == companion)
                        {
                            other.relations.RemoveDirectRelation(reverse);
                        }
                    }
                }
                companion.relations.RemoveDirectRelation(rel);
            }
        }

        public bool ProtagonistIsGone
        {
            get { return protagonistDeathHandled; }
        }

        public bool IsCompanion(Pawn p)
        {
            if (p == null) return false;
            if (p == cachedCompanion) return true;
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
            if (cachedProtagonist != null && cachedProtagonist.Spawned && !cachedProtagonist.Dead)
                return cachedProtagonist;
            Pawn p = FindPawnById(boundProtagonistId);
            if (p == null && RimCompanionMod.Settings != null && !string.IsNullOrEmpty(RimCompanionMod.Settings.protagonistPawnName))
                p = FindPawnByName(RimCompanionMod.Settings.protagonistPawnName);
            cachedProtagonist = p;
            return p;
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
            if (p == GetCompanion())
            {
                Pawn protagonist = GetProtagonist();
                if (protagonist != null)
                    EnsureOpinionMemory(p, protagonist, Mathf.Clamp(80 + Mathf.RoundToInt(affectionValues[idx] * 0.2f), 80, 100), "对主角的好感");
            }
        }

        public void AddMemory(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            memories.Add(line);
            while (memories.Count > 300) memories.RemoveAt(0);
        }

        public void AddMoodMemory(Pawn p, float amount, int durationDays, string label)
        {
            int days = durationDays < 1 ? 1 : (durationDays > 30 ? 30 : durationDays);
            AddMoodMemoryTicks(p, amount, days * 60000, label);
        }

        public void AddMoodMemoryForHours(Pawn p, float amount, float hours, string label)
        {
            int ticks = Mathf.Max(1, Mathf.RoundToInt(hours * 2500f));
            AddMoodMemoryTicks(p, amount, ticks, label);
        }

        private void EnsureOpinionMemory(Pawn p, Pawn other, int opinion, string label)
        {
            if (p == null || other == null || p.needs == null || p.needs.mood == null || p.needs.mood.thoughts == null) return;
            Thought_CompanionOpinion existing = null;
            foreach (Thought_Memory memory in p.needs.mood.thoughts.memories.Memories)
            {
                Thought_CompanionOpinion opinionMemory = memory as Thought_CompanionOpinion;
                if (opinionMemory != null && opinionMemory.OtherPawn() == other)
                {
                    existing = opinionMemory;
                    break;
                }
            }
            if (existing != null)
            {
                existing.customOpinionOffset = Mathf.Clamp(opinion, -100, 100);
                existing.customLabel = label;
                return;
            }
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail("RimCompanion_SocialOpinion");
            if (def == null)
            {
                Log.Warning("[RimCompanion] missing RimCompanion_SocialOpinion ThoughtDef");
                return;
            }
            Thought_CompanionOpinion memoryNew = ThoughtMaker.MakeThought(def) as Thought_CompanionOpinion;
            if (memoryNew == null) return;
            memoryNew.customOpinionOffset = Mathf.Clamp(opinion, -100, 100);
            memoryNew.customLabel = label;
            Traverse.Create(memoryNew).Field("durationTicksOverride").SetValue(360 * 60000);
            p.needs.mood.thoughts.memories.TryGainMemory(memoryNew, other);
        }

        private void AddMoodMemoryTicks(Pawn p, float amount, int durationTicks, string label)
        {
            if (p == null || p.needs == null || p.needs.mood == null) return;
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail("RimCompanion_ChatMood");
            if (def == null)
            {
                Log.Warning("[RimCompanion] missing RimCompanion_ChatMood ThoughtDef");
                return;
            }
            Thought_CompanionMood memory = ThoughtMaker.MakeThought(def) as Thought_CompanionMood;
            if (memory == null) return;
            memory.customMoodOffset = Mathf.Clamp(Mathf.RoundToInt(amount), -99, 99);
            Pawn protagonist = GetProtagonist();
            string who = protagonist == null ? "玩家" : protagonist.LabelShort;
            string cleanLabel = string.IsNullOrEmpty(label) ? "陪伴者的话" : label;
            memory.customLabel = cleanLabel.Replace("玩家", who).Replace("主角", who);
            Traverse.Create(memory).Field("durationTicksOverride").SetValue(Mathf.Max(1, durationTicks));
            p.needs.mood.thoughts.memories.TryGainMemory(memory);
            AddMemory("心情：" + memory.customLabel + "（" + memory.customMoodOffset + "，持续" + Mathf.Max(1, durationTicks / 2500f).ToString("0.#") + "小时）");
        }

        public void AddChat(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (chatLines == null) chatLines = new List<string>();
            // 轻量去重：只针对 AI/系统发言——若与最近 8 条中的任意一条高度相似，就跳过，避免 AI 反复刷同一句。
            // 玩家自己说的话（“你：”开头）永远保留，否则连说两次“好”第二句会像没发出去。
            if (!line.StartsWith("你："))
            {
                int checkStart = Mathf.Max(0, chatLines.Count - 8);
                for (int i = checkStart; i < chatLines.Count; i++)
                {
                    if (chatLines[i] != null && chatLines[i].StartsWith("你：")) continue;
                    if (SimilarChatLine(chatLines[i], line)) return;
                }
            }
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
            if (cachedCompanion != null && cachedCompanion.Spawned && !cachedCompanion.Dead)
                return cachedCompanion;
            Pawn p = FindPawnById(boundCompanionId);
            if (p == null && RimCompanionMod.Settings != null && !string.IsNullOrEmpty(RimCompanionMod.Settings.companionPawnName))
                p = FindPawnByName(RimCompanionMod.Settings.companionPawnName);
            cachedCompanion = p;
            return p;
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
                int colonists = map.mapPawns == null ? 0 : map.mapPawns.FreeColonistsSpawnedCount;
                int prisoners = map.mapPawns == null ? 0 : map.mapPawns.PrisonersOfColonyCount;
                int animals = 0;
                if (map.mapPawns != null)
                {
                    foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                        if (p != null && !p.Dead && p.RaceProps != null && p.RaceProps.Animal && p.Faction == Faction.OfPlayer) animals++;
                }
                ResearchProjectDef research = Find.ResearchManager == null ? null : Find.ResearchManager.GetProject();
                sb.AppendLine("地图：天气=" + (map.weatherManager == null ? "?" : map.weatherManager.curWeather.label) +
                              " 危险=" + (map.dangerWatcher == null ? "?" : map.dangerWatcher.DangerRating.ToString()) +
                              " 敌人=" + enemies + " 殖民者=" + colonists + " 囚犯=" + prisoners + " 动物=" + animals +
                              " 科研=" + (research == null ? "无" : research.label));
                sb.AppendLine(comp.GuideProgressText());
            }
            if (comp.memories != null && comp.memories.Count > 0)
            {
                sb.AppendLine("最近记忆：");
                int start = Math.Max(0, comp.memories.Count - 12);
                for (int i = start; i < comp.memories.Count; i++) sb.AppendLine("- " + comp.memories[i]);
            }
            string recentChat = BuildRecentChatText(12);
            if (!string.IsNullOrEmpty(recentChat))
            {
                sb.AppendLine("最近的聊天（不要原样重复，接着聊新内容）：");
                sb.AppendLine(recentChat);
            }
            return sb.ToString();
        }

        public static string BuildChatStateText()
        {
            if (Current.Game == null) return "";
            GameComponent_Companion comp = Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return "";
            Pawn companion = comp.GetCompanion();
            Pawn protagonist = comp.GetProtagonist();
            StringBuilder sb = new StringBuilder();
            AppendChatPawnState(sb, "你", companion);
            AppendChatPawnState(sb, "主角", protagonist);
            if (Find.CurrentMap != null && Find.ResearchManager != null)
            {
                ResearchProjectDef research = Find.ResearchManager.GetProject();
                sb.AppendLine("当前科研：" + (research == null ? "无" : research.label));
            }
            sb.AppendLine(comp.GuideProgressText());
            if (comp.memories != null && comp.memories.Count > 0)
            {
                sb.AppendLine("最近记得的事：");
                int start = Math.Max(0, comp.memories.Count - 3);
                for (int i = start; i < comp.memories.Count; i++) sb.AppendLine("- " + comp.memories[i]);
            }
            string recent = BuildRecentChatText(12);
            if (!string.IsNullOrEmpty(recent)) sb.AppendLine("最近聊天：\n" + recent);
            return sb.ToString();
        }

        private static void AppendChatPawnState(StringBuilder sb, string label, Pawn p)
        {
            if (p == null) { sb.AppendLine(label + "：未找到"); return; }
            string mood = p.needs != null && p.needs.mood != null ? (p.needs.mood.CurLevelPercentage * 100f).ToString("0") : "?";
            string food = p.needs != null && p.needs.food != null ? (p.needs.food.CurLevelPercentage * 100f).ToString("0") : "?";
            string rest = p.needs != null && p.needs.rest != null ? (p.needs.rest.CurLevelPercentage * 100f).ToString("0") : "?";
            string job = p.CurJobDef == null ? "没在忙" : p.CurJobDef.label;
            sb.AppendLine(label + "：" + p.LabelShort + "，心情" + mood + "，饱食" + food + "，休息" + rest + "，正在" + job + "。");
        }

        public static string BuildRecentChatText(int maxLines)
        {
            if (Current.Game == null) return "";
            GameComponent_Companion comp = Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || comp.chatLines == null || comp.chatLines.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            int start = Math.Max(0, comp.chatLines.Count - maxLines);
            List<string> included = new List<string>();
            for (int i = start; i < comp.chatLines.Count; i++)
            {
                string line = comp.chatLines[i];
                if (string.IsNullOrEmpty(line)) continue;
                bool dup = false;
                for (int j = 0; j < included.Count; j++)
                {
                    if (SimilarChatLine(included[j], line)) { dup = true; break; }
                }
                if (dup) continue;
                sb.AppendLine("- " + line);
                included.Add(line);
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
            string comfort = p.needs != null && p.needs.comfort != null ? (p.needs.comfort.CurLevelPercentage * 100f).ToString("0") : "?";
            string joy = p.needs != null && p.needs.joy != null ? (p.needs.joy.CurLevelPercentage * 100f).ToString("0") : "?";
            string equip = p.equipment != null && p.equipment.Primary != null && p.equipment.Primary.def != null ? p.equipment.Primary.def.label : "空手";
            int nearby = 0;
            if (p.Map != null && p.Map.mapPawns != null)
            {
                foreach (Pawn other in p.Map.mapPawns.AllPawnsSpawned)
                {
                    if (other != null && other != p && !other.Dead && other.Faction == Faction.OfPlayer &&
                        other.Position.DistanceTo(p.Position) <= 10f) nearby++;
                }
            }
            int health = p.health != null ? (int)(p.health.summaryHealth.SummaryHealthPercent * 100f) : 100;
            string background = "";
            if (p.story != null)
            {
                if (p.story.Childhood != null && !string.IsNullOrEmpty(p.story.Childhood.title))
                    background += " 童年=" + p.story.Childhood.title;
                if (p.story.Adulthood != null && !string.IsNullOrEmpty(p.story.Adulthood.title))
                    background += " 成年=" + p.story.Adulthood.title;
                if (p.story.traits != null && p.story.traits.allTraits != null && p.story.traits.allTraits.Count > 0)
                {
                    List<string> traits = new List<string>();
                    foreach (Trait t in p.story.traits.allTraits)
                        if (t != null && t.Label != null) traits.Add(t.Label);
                    if (traits.Count > 0) background += " 特质=" + string.Join("、", traits.ToArray());
                }
            }
            if (p.ideo != null && p.ideo.Ideo != null && !string.IsNullOrEmpty(p.ideo.Ideo.name))
                background += " 文化=" + p.ideo.Ideo.name;
            sb.AppendLine(label + "：" + p.LabelShort + background + " 位置=" + p.Position.x + ":" + p.Position.z +
                          " 健康=" + health + " 心情=" + mood + " 食物=" + food + " 休息=" + rest +
                          " 舒适=" + comfort + " 娱乐=" + joy + " 装备=" + equip +
                          " 附近同伴=" + nearby +
                          " 状态=" + (p.kindDef == null ? "" : p.kindDef.label) + (p.Downed ? " 倒地" : "") + (p.Dead ? " 死亡" : "") +
                          " 当前工作=" + (p.CurJobDef == null ? "无" : p.CurJobDef.label));

            if (p.records != null)
            {
                List<string> log = new List<string>();
                int kills = p.records.GetAsInt(RecordDefOf.Kills);
                int downed = p.records.GetAsInt(RecordDefOf.PawnsDowned);
                int damage = p.records.GetAsInt(RecordDefOf.DamageTaken);
                int built = p.records.GetAsInt(RecordDefOf.ThingsConstructed);
                int planted = p.records.GetAsInt(RecordDefOf.PlantsSown);
                int harvested = p.records.GetAsInt(RecordDefOf.PlantsHarvested);
                int tended = p.records.GetAsInt(RecordDefOf.TimesTendedTo);
                if (kills > 0) log.Add("击杀" + kills);
                if (downed > 0) log.Add("击倒" + downed);
                if (damage > 0) log.Add("受伤" + damage);
                if (built > 0) log.Add("建造" + built);
                if (planted > 0) log.Add("播种" + planted);
                if (harvested > 0) log.Add("收获" + harvested);
                if (tended > 0) log.Add("被治疗" + tended);
                if (log.Count > 0) sb.AppendLine(label + "的经历：" + string.Join("，", log.ToArray()));
            }
            if (p.needs != null && p.needs.mood != null && p.needs.mood.thoughts != null && p.needs.mood.thoughts.memories != null)
            {
                List<string> memories = new List<string>();
                foreach (Thought_Memory memory in p.needs.mood.thoughts.memories.Memories)
                {
                    if (memory != null && memory.def != null && !string.IsNullOrEmpty(memory.def.label)) memories.Add(memory.def.label);
                    if (memories.Count >= 5) break;
                }
                if (memories.Count > 0) sb.AppendLine(label + "最近的心情记忆：" + string.Join("、", memories.ToArray()));
            }
        }

        // “撤销/撤回/取消 + 蓝图/刚才”这类说法才算撤销，单独一个“取消”不算（避免误伤“取消跟随”等）。
        private static bool IsUndoBlueprintCommand(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            bool verb = ContainsAny(text, "撤销", "撤回", "取消", "删掉", "删除", "不要了", "拆掉");
            bool target = ContainsAny(text, "蓝图", "刚才", "刚刚", "上一次", "上次");
            return verb && target;
        }

        public bool ExecuteDirectCommand(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            Pawn companion = GetCompanion();
            if (companion == null || !companion.Spawned) return false;
            if (IsUndoBlueprintCommand(text))
            {
                string undoMessage;
                UndoLastBlueprints(out undoMessage);
                ShowBubble(companion, undoMessage);
                AddChat("系统：" + undoMessage);
                return true;
            }
            string presetName = MatchPresetName(text);
            // 若这句话里点明了建材，拍蓝图时就用它（RunWithBlueprintStuff 保证用完一定清空）。
            string stuffName = ResolveBlueprintStuffName(text);
            if (!string.IsNullOrEmpty(presetName))
            {
                string presetMessage = null;
                RunWithBlueprintStuff(stuffName, () => PlanPresetRoom(presetName, out presetMessage));
                if (!string.IsNullOrEmpty(presetMessage)) ShowBubble(companion, presetMessage);
                return true;
            }
            if (text.Contains("开发者模式") || text.Contains("作弊模式") || text.Contains("开开发者"))
            {
                Prefs.DevMode = true;
                ShowBubble(companion, "开发者模式打开了。");
                return true;
            }
            if (text.Contains("全部研究") || text.Contains("研究全开") || text.Contains("科技全开"))
            {
                DevResearchAll();
                return true;
            }
            if (text.Contains("和我谈恋爱") || text.Contains("跟我谈恋爱") || text.Contains("做我女朋友") ||
                text.Contains("做我的女朋友") || text.Contains("和我交往") || text.Contains("做我老婆") ||
                text.Contains("嫁给我") || text.Contains("向我表白") || text.Contains("做我伴侣"))
            {
                Pawn protagonist = GetProtagonist();
                if (protagonist != null)
                {
                    if (!LovePartnerRelationUtility.LovePartnerRelationExists(companion, protagonist))
                        companion.relations.AddDirectRelation(PawnRelationDefOf.Lover, protagonist);
                    EnsureOpinionMemory(companion, protagonist, 100, "对" + protagonist.LabelShort + "的好感");
                    AddMemory("关系：" + companion.LabelShort + " 成为了 " + protagonist.LabelShort + " 的恋人。");
                    ShowBubble(companion, "那……我就当真了，你可不许反悔。");
                    return true;
                }
            }
            bool wantsBase = text.Contains("蓝图") ||
                             text.Contains("基地") ||
                             (text.Contains("房子") && (text.Contains("盖") || text.Contains("建") || text.Contains("造"))) ||
                             text.Contains("盖房") || text.Contains("建家") || text.Contains("建屋") || text.Contains("造房");
            if (wantsBase)
            {
                string planMessage = null;
                RunWithBlueprintStuff(stuffName, () => PlanStarterBase(out planMessage));
                if (!string.IsNullOrEmpty(planMessage)) ShowBubble(companion, planMessage);
                return true;
            }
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
            int moodAmount;
            int moodDays;
            string moodLabel;
            if (TryParseMoodCommand(text, out moodAmount, out moodDays, out moodLabel))
            {
                AddMoodMemory(companion, moodAmount, moodDays, moodLabel);
                ShowBubble(companion, moodAmount >= 0 ? "嗯……这句话我记住了，心里暖烘烘的。" : "你这话有点扎心……我会记住的。");
                return true;
            }
            if (text.Contains("夸") || text.Contains("漂亮") || text.Contains("可爱") || text.Contains("乖") || text.Contains("喜欢你") || text.Contains("爱你") || text.Contains("厉害") || text.Contains("真棒"))
            {
                AddMoodMemoryForHours(companion, 5f, 2f, "被（玩家）夸了");
                AddAffection(companion, 1f);
                ShowBubble(companion, "嘿嘿……你夸我，我记着呢。");
                return true;
            }
            if (text.Contains("摸") || text.Contains("揉") || text.Contains("贴贴"))
            {
                AddMoodMemoryForHours(companion, 4f, 2f, "被（玩家）摸了摸");
                AddAffection(companion, 1f);
                ShowBubble(companion, "唔……别、别摸太久啦。");
                return true;
            }
            if (text.Contains("哄") || text.Contains("安慰") || text.Contains("抱抱") || text.Contains("亲亲") || text.Contains("别难过"))
            {
                AddMoodMemoryForHours(companion, 8f, 2f, "被（玩家）哄开心了");
                AddAffection(companion, 2f);
                ShowBubble(companion, "被你一哄，心里好受多了。");
                return true;
            }
            if (text.Contains("治疗") || text.Contains("救我") || text.Contains("受伤"))
            {
                RescueProtagonist(companion);
                return true;
            }
            if (text.Contains("搬") || text.Contains("搬运") || text.Contains("收东西"))
            {
                if (TryHaulNearest(companion)) ShowBubble(companion, "好，我把东西收进仓库。");
                else ShowBubble(companion, "附近没有能搬的东西。");
                return true;
            }
            return false;
        }

        private static string ResolveBlueprintStuffForAction(BrainAction a)
        {
            if (a == null) return null;
            if (!string.IsNullOrEmpty(a.stuff))
            {
                // AI 的 stuff 字段按提示词常写成单字（木/钢/石），这里先精确匹配短写法。
                string shortName = ResolveShortStuffToken(a.stuff.Trim());
                if (!string.IsNullOrEmpty(shortName)) return shortName;
                string s = ResolveBlueprintStuffName(a.stuff);
                if (!string.IsNullOrEmpty(s)) return s;
                // 也允许直接给 defName
                if (DefDatabase<ThingDef>.GetNamedSilentFail(a.stuff) != null) return a.stuff;
            }
            return null;
        }

        // 给 AI 派发“工作类”指令：允许打断之前的工作（旧 Job）。
        // 但如果正在吃饭/睡觉/救援/治疗则保护、不打断（这些优先级更高）。
        // 为了确保真的能切换，先显式结束当前 Job，再接受新 Job（避免轮到站岗/等待等旧 Job 卡住）。
        // 注意：TryTakeOrderedJob 的第三个参数是 requestQueueing（是否“排队”），不是 canOverride。
        //   requestQueueing=false → 立刻执行（打断当前 Job）；true → 排到当前 Job 之后。
        // 所以：正在做受保护的事（吃饭/睡觉/治疗/救援/逃跑/灭火/战斗）时把新工作排队，做完再干；
        //       其余情况立刻切换到新工作。
        private static void TakeWorkJob(Pawn pawn, Job job)
        {
            if (pawn == null || job == null || pawn.jobs == null) return;
            bool protectedJob = IsProtectedJob(pawn);
            if (protectedJob)
            {
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, requestQueueing: true);
                return;
            }
            if (pawn.CurJob != null && !pawn.Drafted)
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
            }
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, requestQueueing: false);
        }

        // 当前是否在做不该被普通工作指令打断的事。
        private static bool IsProtectedJob(Pawn pawn)
        {
            if (pawn == null) return false;
            if (pawn.Downed || pawn.InMentalState) return true;
            JobDef cur = pawn.CurJobDef;
            if (cur == null) return false;
            return cur == JobDefOf.Ingest || cur == JobDefOf.LayDown
                || cur == JobDefOf.TendPatient || cur == JobDefOf.Rescue
                || cur == JobDefOf.Wait_Asleep || cur == JobDefOf.Wait_Downed
                || cur == JobDefOf.Flee || cur == JobDefOf.FleeAndCower
                || cur == JobDefOf.BeatFire || cur == JobDefOf.ExtinguishSelf
                || cur == JobDefOf.AttackMelee || cur == JobDefOf.AttackStatic
                || cur == JobDefOf.Vomit;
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
                                TakeWorkJob(companion, JobMaker.MakeJob(JobDefOf.Goto, CellFinder.RandomClosewalkCellNear(leader.Position, leader.Map, 2)));
                            }
                            break;
                        case "move_to":
                            TakeWorkJob(companion, JobMaker.MakeJob(JobDefOf.Goto, new IntVec3(a.x, 0, a.z)));
                            break;
                        case "chop_nearest_tree":
                            DesignateNearestPlant(companion, true, DesignationDefOf.CutPlant);
                            break;
                        case "harvest_nearest_berry":
                            DesignateNearestPlant(companion, false, DesignationDefOf.HarvestPlant);
                            break;
                        case "haul_nearest":
                            if (!TryHaulNearest(companion)) ShowBubble(companion, "附近没有能搬的东西。");
                            break;
                        case "treat_player":
                            Pawn patient = GetProtagonist();
                            if (patient != null)
                            {
                                Thing med = HealthAIUtility.FindBestMedicine(companion, patient);
                                Job tend = med != null
                                    ? JobMaker.MakeJob(JobDefOf.TendPatient, patient, med)
                                    : JobMaker.MakeJob(JobDefOf.TendPatient, patient);
                                TakeWorkJob(companion, tend);
                            }
                            break;
                        case "rescue_player":
                            RescueProtagonist(companion);
                            break;
                        case "set_need":
                            ApplyNeed(companion, a.need, a.amount);
                            break;
                        case "add_mood":
                            AddMoodMemory(companion, a.amount, a.durationDays, string.IsNullOrEmpty(a.text) ? a.need : a.text);
                            ShowBubble(companion, a.amount >= 0f ? "嗯……心里暖了一下。" : "心里有点堵。");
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
                        case "undo_blueprints":
                        {
                            string undoMessage;
                            UndoLastBlueprints(out undoMessage);
                            AddChat("系统：" + undoMessage);
                            break;
                        }
                        case "plan_starter_base":
                        {
                            string planMessage = null;
                            if (!RunWithBlueprintStuff(ResolveBlueprintStuffForAction(a), () => PlanStarterBase(out planMessage))
                                && !string.IsNullOrEmpty(planMessage))
                            {
                                ShowBubble(companion, planMessage);
                                AddChat("系统：" + planMessage);
                            }
                            break;
                        }
                        case "plan_preset_room":
                        {
                            string presetMessage = null;
                            if (!RunWithBlueprintStuff(ResolveBlueprintStuffForAction(a), () => PlanPresetRoom(a.preset, out presetMessage))
                                && !string.IsNullOrEmpty(presetMessage))
                            {
                                ShowBubble(companion, presetMessage);
                                AddChat("系统：" + presetMessage);
                            }
                            break;
                        }
                        default:
                            if (!ExecuteDevTool(a, companion) && !ExecuteGuideTool(a, companion) && !ExecuteColonyTool(a, companion))
                                Log.Warning("[RimCompanion] unknown colony tool: " + a.tool);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning("[RimCompanion] action " + a.tool + " failed: " + ex.Message);
                }
            }
        }

        private static bool DesignateNearestPlant(Pawn pawn, bool tree, DesignationDef def)
        {
            if (pawn == null || pawn.Map == null) return false;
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
                TakeWorkJob(pawn, JobMaker.MakeJob(tree ? JobDefOf.CutPlant : JobDefOf.Harvest, best));
                return true;
            }
            return false;
        }

        private void RescueProtagonist(Pawn companion)
        {
            Pawn protagonist = GetProtagonist();
            if (protagonist == null || companion == null) return;
            Thing medicine = HealthAIUtility.FindBestMedicine(companion, protagonist);
            if (protagonist.Downed)
            {
                Building_Bed bed = RestUtility.FindBedFor(protagonist, companion, false, false);
                if (bed == null) bed = RestUtility.FindBedFor(protagonist, companion, false, true);
                Job rescue;
                if (bed != null) rescue = JobMaker.MakeJob(JobDefOf.Rescue, protagonist, bed);
                else rescue = medicine != null
                    ? JobMaker.MakeJob(JobDefOf.TendPatient, protagonist, medicine)
                    : JobMaker.MakeJob(JobDefOf.TendPatient, protagonist);
                rescue.count = 1;
                companion.jobs.TryTakeOrderedJob(rescue, JobTag.Misc, false);
                ShowBubble(companion, bed != null ? "别怕，我马上把你抱到床上！" : "没找到床位，我先给你处理伤口。");
            }
            else
            {
                Job tend = medicine != null
                    ? JobMaker.MakeJob(JobDefOf.TendPatient, protagonist, medicine)
                    : JobMaker.MakeJob(JobDefOf.TendPatient, protagonist);
                tend.count = 1;
                companion.jobs.TryTakeOrderedJob(tend, JobTag.Misc, false);
                ShowBubble(companion, medicine != null ? "别动，我拿药来给你处理伤口。" : "别动，我来给你处理伤口。");
            }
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

        private static bool TryParseMoodCommand(string text, out int amount, out int days, out string label)
        {
            amount = 0;
            days = 1;
            label = "";
            if (string.IsNullOrEmpty(text)) return false;
            if (!(text.Contains("心情") || text.Contains("开心") || text.Contains("难过"))) return false;
            Match m = Regex.Match(text, @"([+-]?\d{1,3})\s*(?:点|心情)?");
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out amount)) return false;
            amount = Mathf.Clamp(amount, -99, 99);
            Match d = Regex.Match(text, @"持续\s*(\d{1,2})\s*天");
            if (d.Success) int.TryParse(d.Groups[1].Value, out days);
            if (days < 1) days = 1;
            if (days > 30) days = 30;
            label = amount >= 0 ? "被主角的话哄开心了" : "被主角的话弄难过了";
            return true;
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
