using HarmonyLib;
using RimWorld;
using Verse;

namespace RimCompanion
{
    // Keep stat calculations (ConstructionSpeed, ConstructionSuccessChance, etc.) valid for the AI pawn.
    [HarmonyPatch(typeof(SkillRecord), "TotallyDisabled", MethodType.Getter)]
    public static class Patch_SkillRecord_TotallyDisabled
    {
        public static void Postfix(SkillRecord __instance, ref bool __result)
        {
            if (!__result) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null) return;
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null && comp.IsCompanion(pawn)) __result = false;
        }
    }

    // The AI pawn ignores all vanilla work-type/work-tag restrictions.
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

    // Even when the player leaves a work type unchecked or at priority 0,
    // the AI companion should still consider every work type available.
    [HarmonyPatch(typeof(Pawn_WorkSettings), "GetPriority")]
    public static class Patch_Pawn_WorkSettings_GetPriority
    {
        public static void Postfix(Pawn_WorkSettings __instance, WorkTypeDef w, ref int __result)
        {
            if (__result > 0) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (comp != null && pawn != null && comp.IsCompanion(pawn)) __result = 1;
        }
    }

    [HarmonyPatch(typeof(Pawn_WorkSettings), "WorkIsActive")]
    public static class Patch_Pawn_WorkSettings_WorkIsActive
    {
        public static void Postfix(Pawn_WorkSettings __instance, WorkTypeDef w, ref bool __result)
        {
            if (__result) return;
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (comp != null && pawn != null && comp.IsCompanion(pawn)) __result = true;
        }
    }
}
