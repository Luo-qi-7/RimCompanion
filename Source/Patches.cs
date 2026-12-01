using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimCompanion
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos
    {
        public static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || !comp.IsCompanion(__instance)) return;
            List<Gizmo> list = __result == null ? new List<Gizmo>() : __result.ToList();
            list.Add(new Command_Action
            {
                defaultLabel = comp.IsAIControlled(__instance) ? "交回AI" : "接管控制",
                defaultDesc = "切换这个殖民者由AI控制还是由玩家控制。",
                action = delegate { comp.ToggleAIControl(__instance); }
            });
            // 跨存档的她：手动导出她的核心数据（调试/玩家主动触发口）。
            list.Add(new Command_Action
            {
                defaultLabel = "导出她的记忆",
                defaultDesc = "把她的名字/性格/好感/长期记忆导出成 profile 文件，带到别的存档里她还会想起来。",
                action = delegate
                {
                    bool ok = comp.ExportCompanionProfile();
                    Messages.Message(ok ? "已导出她的记忆到 profile 文件。" : "导出失败：没有可导出的她，或文件写不进。",
                        ok ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput, false);
                }
            });
            __result = list;
        }
    }

    [HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
    public static class Patch_DraftController_Drafted
    {
        public static bool Prefix(Pawn_DraftController __instance, bool value)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (value && comp != null && comp.IsAIControlled(__instance.pawn) && !GameComponent_Companion.AllowAIDraft)
            {
                Messages.Message(__instance.pawn.LabelShort + " 由AI控制，先点「接管控制」再操作。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), "PostApplyDamage")]
    public static class Patch_Pawn_HealthTracker_PostApplyDamage
    {
        public static void Postfix(Pawn_HealthTracker __instance, DamageInfo dinfo, float totalDamageDealt)
        {
            if (__instance == null || totalDamageDealt <= 0f) return;
            Pawn victim = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (victim == null) return;
            Pawn attacker = dinfo.Instigator as Pawn;
            if (attacker == null) return;

            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || !comp.IsCompanion(victim) || !comp.IsAIControlled(victim)) return;
            if (comp.GetProtagonist() != attacker) return;

            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RimCompanion_ProtagonistHurtMe");
            if (thought != null && victim.needs != null && victim.needs.mood != null && victim.needs.mood.thoughts != null)
            {
                victim.needs.mood.thoughts.memories.TryGainMemory(thought);
            }
            comp.ShowBubble(victim, "好疼……你为什么打我？");
            comp.AddChat("系统：" + victim.LabelShort + " 被主角攻击了，心情 -8。");
        }
    }

    [HarmonyPatch(typeof(GenMapUI), "DrawPawnLabel", new Type[]
    {
        typeof(Pawn), typeof(Vector2), typeof(float), typeof(float),
        typeof(Dictionary<string, string>), typeof(GameFont), typeof(bool), typeof(bool)
    })]
    public static class Patch_GenMapUI_DrawPawnLabel_Vector
    {
        public static bool Prefix(Pawn pawn)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            return comp == null || !comp.IsAIControlled(pawn);
        }
    }

    [HarmonyPatch(typeof(GenMapUI), "DrawPawnLabel", new Type[]
    {
        typeof(Pawn), typeof(Rect), typeof(float), typeof(float),
        typeof(Dictionary<string, string>), typeof(GameFont), typeof(bool), typeof(bool)
    })]
    public static class Patch_GenMapUI_DrawPawnLabel_Rect
    {
        public static bool Prefix(Pawn pawn)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            return comp == null || !comp.IsAIControlled(pawn);
        }
    }

    [HarmonyPatch(typeof(MentalStateHandler), "TryStartMentalState")]
    public static class Patch_MentalStateHandler_TryStartMentalState
    {
        public static bool Prefix(MentalStateHandler __instance, MentalStateDef stateDef, ref bool __result)
        {
            if (__instance == null || stateDef == null) return true;
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn == null) return true;
            string name = stateDef.defName ?? "";
            if (name.IndexOf("PanicFlee", System.StringComparison.OrdinalIgnoreCase) < 0) return true;

            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp != null && comp.IsAIControlled(pawn))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }
}
