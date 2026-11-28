using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

    [HarmonyPatch]
    public static class Patch_GenMapUI_DrawPawnLabel
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(GenMapUI).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(m => m.Name == "DrawPawnLabel");
        }

        public static void Postfix(object[] __args)
        {
            if (__args == null || __args.Length < 2) return;
            Pawn pawn = __args[0] as Pawn;
            if (pawn == null || !(__args[1] is Vector2)) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || !comp.IsAIControlled(pawn) || !CompanionOverlay.IsWorking(pawn)) return;
            CompanionOverlay.DrawWorkingLabelAt((Vector2)__args[1], pawn.LabelShort);
        }
    }
}
