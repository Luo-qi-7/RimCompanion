using HarmonyLib;
using RimWorld;
using Verse;

namespace RimCompanion
{
    // The AI pawn keeps its visible skill progression, but every skill counts as at least 10
    // when the game asks for its effective level.
    [HarmonyPatch(typeof(SkillRecord), "Level", MethodType.Getter)]
    public static class Patch_SkillRecord_Level
    {
        public static void Postfix(SkillRecord __instance, ref int __result)
        {
            if (__result >= 10) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return;
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null && comp.IsCompanion(pawn)) __result = 10;
        }
    }

    // The AI pawn ignores childhood/backstory work-type and work-tag restrictions.
    [HarmonyPatch(typeof(Pawn), "WorkTagIsDisabled")]
    public static class Patch_Pawn_WorkTagIsDisabled
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (!__result) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp != null && comp.IsCompanion(__instance)) __result = false;
        }
    }

    [HarmonyPatch(typeof(Pawn), "WorkTypeIsDisabled")]
    public static class Patch_Pawn_WorkTypeIsDisabled
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (!__result) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp != null && comp.IsCompanion(__instance)) __result = false;
        }
    }
}
