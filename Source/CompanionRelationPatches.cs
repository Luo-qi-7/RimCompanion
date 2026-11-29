using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.OpinionOf))]
    public static class Patch_OpinionOf_Companion
    {
        public static void Postfix(Pawn_RelationsTracker __instance, Pawn other, ref int __result)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || __instance == null) return;
            Pawn self = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (comp.IsCompanion(self) && comp.IsProtagonist(other))
                __result = Mathf.Clamp(80 + Mathf.RoundToInt(comp.GetAffection(self) * 0.2f), 80, 100);
            else if (comp.IsCompanion(self) && !comp.IsProtagonist(other) && __result > 25)
                __result = 25;
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.SecondaryRomanceChanceFactor))]
    public static class Patch_SecondaryRomanceChanceFactor_Companion
    {
        public static void Postfix(Pawn_RelationsTracker __instance, Pawn otherPawn, ref float __result)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || __instance == null) return;
            Pawn self = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if ((comp.IsCompanion(self) && comp.IsProtagonist(otherPawn)) ||
                (comp.IsProtagonist(self) && comp.IsCompanion(otherPawn))) __result = 1f;
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.SecondaryLovinChanceFactor))]
    public static class Patch_SecondaryLovinChanceFactor_Companion
    {
        public static void Postfix(Pawn_RelationsTracker __instance, Pawn otherPawn, ref float __result)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || __instance == null) return;
            Pawn self = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if ((comp.IsCompanion(self) && comp.IsProtagonist(otherPawn)) ||
                (comp.IsProtagonist(self) && comp.IsCompanion(otherPawn))) __result = 1f;
        }
    }

    [HarmonyPatch(typeof(InteractionWorker_RomanceAttempt), nameof(InteractionWorker_RomanceAttempt.SuccessChance))]
    public static class Patch_RomanceSuccessChance_Companion
    {
        public static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return;
            if ((comp.IsCompanion(initiator) && comp.IsProtagonist(recipient)) ||
                (comp.IsProtagonist(initiator) && comp.IsCompanion(recipient))) __result = 1f;
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.AddDirectRelation))]
    public static class Patch_AddDirectRelation_Companion
    {
        public static bool Prefix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || __instance == null) return true;
            Pawn self = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (comp.IsCompanion(self) && !comp.IsProtagonist(otherPawn)) return false;
            if (comp.IsCompanion(otherPawn) && !comp.IsProtagonist(self)) return false;
            return true;
        }
    }
}
