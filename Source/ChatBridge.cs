using System;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace RimCompanion
{
    /// <summary>
    /// Optional bridge to RimTalk / RimTalk TTS.
    /// Everything here is reflection-only so RimCompanion can load without RimTalk installed.
    /// </summary>
    public static class ChatBridge
    {
        private static Type bubbleDrawerType;
        private static MethodInfo addBubbleMethod;
        private static Type interactionTypeType;
        private static Type talkTypeType;
        private static Type cacheType;
        private static MethodInfo cacheGetMethod;
        private static MethodInfo cacheRefreshMethod;
        private static Type ttsRuntimeType;
        private static PropertyInfo ttsCurrentProperty;
        private static PropertyInfo ttsIsReadyProperty;
        private static PropertyInfo ttsPipelineProperty;
        private static MethodInfo ttsRequestMethod;
        private static bool initialized;

        public static bool HasRimTalk
        {
            get
            {
                Init();
                return bubbleDrawerType != null && addBubbleMethod != null;
            }
        }

        public static bool HasTts
        {
            get
            {
                Init();
                return ttsRuntimeType != null && ttsRequestMethod != null;
            }
        }

        private static void Init()
        {
            if (initialized) return;
            try
            {
                Assembly rimTalk = FindAssembly("RimTalk");
                if (rimTalk != null)
                {
                    bubbleDrawerType = rimTalk.GetType("RimTalk.UI.SpeechBubbleDrawer", false);
                    interactionTypeType = rimTalk.GetType("RimTalk.Source.Data.InteractionType", false);
                    talkTypeType = rimTalk.GetType("RimTalk.Source.Data.TalkType", false);
                    cacheType = rimTalk.GetType("RimTalk.Data.Cache", false);
                    if (cacheType != null)
                    {
                        cacheGetMethod = cacheType.GetMethod("Get", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(Pawn) }, null);
                        cacheRefreshMethod = cacheType.GetMethod("Refresh", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    }
                    if (bubbleDrawerType != null)
                    {
                        addBubbleMethod = bubbleDrawerType
                            .GetMethods(BindingFlags.Public | BindingFlags.Static)
                            .FirstOrDefault(m =>
                            {
                                if (m.Name != "AddBubble") return false;
                                ParameterInfo[] ps = m.GetParameters();
                                return ps.Length == 5
                                    && ps[0].ParameterType == typeof(Pawn)
                                    && ps[1].ParameterType == typeof(string)
                                    && ps[2].ParameterType == typeof(int);
                            });
                    }
                }

                Assembly tts = FindAssembly("RimTalk.TTS");
                if (tts != null)
                {
                    ttsRuntimeType = tts.GetType("RimTalk.TTS.TtsRuntime", false);
                    if (ttsRuntimeType != null)
                    {
                        ttsCurrentProperty = ttsRuntimeType.GetProperty("Current", BindingFlags.Public | BindingFlags.Static);
                        ttsIsReadyProperty = ttsRuntimeType.GetProperty("IsReady", BindingFlags.Public | BindingFlags.Static);
                        ttsPipelineProperty = ttsRuntimeType.GetProperty("Pipeline", BindingFlags.Public | BindingFlags.Instance);
                        Type pipelineType = tts.GetType("RimTalk.TTS.Pipeline.DialoguePipeline", false);
                        if (pipelineType != null)
                        {
                            ttsRequestMethod = pipelineType
                                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                                .FirstOrDefault(m =>
                                {
                                    if (m.Name != "Request") return false;
                                    ParameterInfo[] ps = m.GetParameters();
                                    return ps.Length == 4
                                        && ps[0].ParameterType == typeof(string)
                                        && ps[1].ParameterType == typeof(Guid)
                                        && ps[2].ParameterType == typeof(Pawn)
                                        && ps[3].ParameterType == typeof(bool);
                                });
                        }
                    }
                }
                if (bubbleDrawerType != null || ttsRuntimeType != null)
                {
                    initialized = true;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] ChatBridge init failed: " + ex.Message);
            }
        }

        private static Assembly FindAssembly(string simpleName)
        {
            try
            {
                return AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a != null && a.GetName().Name == simpleName);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Show a RimTalk-style bubble if RimTalk is loaded. Returns true if handled.</summary>
        public static bool ShowRimTalkBubble(Pawn pawn, string text)
        {
            Init();
            if (pawn == null || string.IsNullOrEmpty(text) || addBubbleMethod == null) return false;
            try
            {
                if (cacheRefreshMethod != null)
                {
                    try { cacheRefreshMethod.Invoke(null, null); } catch { }
                }
                else if (cacheGetMethod != null)
                {
                    try { cacheGetMethod.Invoke(null, new object[] { pawn }); } catch { }
                }
                object interaction = interactionTypeType == null ? null : Enum.Parse(interactionTypeType, "Chat");
                object talk = talkTypeType == null ? null : Enum.Parse(talkTypeType, "Chitchat");
                addBubbleMethod.Invoke(null, new object[] { pawn, text, 10, interaction, talk });
                Log.Message("[RimCompanion] RimTalk bubble invoked for " + pawn.LabelShort);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] RimTalk bubble failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>Ask RimTalk TTS to speak a line. Returns true if a TTS request started.</summary>
        public static bool TrySpeak(Pawn pawn, string text)
        {
            Init();
            if (pawn == null || string.IsNullOrEmpty(text) || ttsRuntimeType == null || ttsRequestMethod == null) return false;
            try
            {
                object runtime = ttsCurrentProperty == null ? null : ttsCurrentProperty.GetValue(null, null);
                if (runtime == null) return false;
                object ready = ttsIsReadyProperty == null ? null : ttsIsReadyProperty.GetValue(null, null);
                if (ready is bool && !(bool)ready) return false;
                object pipeline = ttsPipelineProperty == null ? null : ttsPipelineProperty.GetValue(runtime, null);
                if (pipeline == null) return false;
                object result = ttsRequestMethod.Invoke(pipeline, new object[] { text, Guid.NewGuid(), pawn, false });
                return result is bool && (bool)result;
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] RimTalk TTS failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>Notify both systems, letting RimTalk own the visual when available.</summary>
        public static void PushLine(Pawn pawn, string text)
        {
            if (pawn == null || string.IsNullOrEmpty(text)) return;
            bool rimTalkBubble = ShowRimTalkBubble(pawn, text);
            if (!rimTalkBubble)
            {
                // Our own bubble is drawn by MapComponent_Companion.
            }
            TrySpeak(pawn, text);
        }
    }
}
