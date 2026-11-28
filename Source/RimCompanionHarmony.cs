using HarmonyLib;
using Verse;

namespace RimCompanion
{
    [StaticConstructorOnStartup]
    public static class RimCompanionHarmony
    {
        static RimCompanionHarmony()
        {
            var harmony = new Harmony("local.rimcompanion");
            harmony.PatchAll();
            Log.Message("[RimCompanion] Harmony patches applied.");
        }
    }
}
