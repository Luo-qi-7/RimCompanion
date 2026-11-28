using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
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
            if (comp.IsCompanion(self) && !comp.IsProtagonist(other) && __result > 25) __result = 25;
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
