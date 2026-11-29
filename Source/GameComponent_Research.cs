using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private int nextAutoResearchTick;

        private void AutoResearchCheck()
        {
            if (RimCompanionMod.Settings == null || !RimCompanionMod.Settings.autoMode || !RimCompanionMod.Settings.allowColonyTools) return;
            if (Find.TickManager == null || Find.TickManager.TicksGame < nextAutoResearchTick) return;
            nextAutoResearchTick = Find.TickManager.TicksGame + 1800;
            ResearchManager rm = Find.ResearchManager;
            if (rm == null || rm.GetProject() != null) return;
            List<ResearchProjectDef> candidates = DefDatabase<ResearchProjectDef>.AllDefs
                .Where(d => d != null && !d.IsFinished && d.CanStartNow)
                .OrderBy(d => d.Cost)
                .ToList();
            if (candidates.Count == 0) return;
            ResearchProjectDef next = candidates[0];
            rm.SetCurrentProject(next);
            AddMemory("自动科研：没有进行中的项目，开始研究「" + next.label + "」。");
            Pawn companion = GetCompanion();
            if (companion != null && companion.Spawned) ShowBubble(companion, "我先推进一下研究：" + next.label);
        }
    }
}
