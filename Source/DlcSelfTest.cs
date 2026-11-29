using System;
using System.Collections.Generic;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private bool dlcSelfTestDone;

        public void RunDlcSelfTest()
        {
            if (dlcSelfTestDone) return;
            dlcSelfTestDone = true;
            if (Find.CurrentMap == null)
            {
                Log.Message("[RimCompanion][SelfTest] no current map");
                return;
            }

            Pawn pawn = GetCompanion();
            if (pawn == null)
            {
                foreach (Pawn p in Find.CurrentMap.mapPawns.FreeColonistsSpawned)
                {
                    pawn = p;
                    break;
                }
            }
            if (pawn == null)
            {
                Log.Message("[RimCompanion][SelfTest] no pawn available");
                return;
            }

            int ok = 0;
            int failed = 0;
            List<string> names = new List<string>();
            foreach (CompanionToolCatalog.ToolDef def in CompanionToolCatalog.All)
            {
                if (def == null || def.category != "dlc") continue;
                names.Add(def.name);
            }

            foreach (string name in names)
            {
                BrainAction action = new BrainAction();
                action.tool = name;
                try
                {
                    bool result = ExecuteDlcTool(action, pawn);
                    if (result) ok++; else failed++;
                    Log.Message("[RimCompanion][SelfTest] " + name + " => " + (result ? "OK" : "SKIP"));
                }
                catch (Exception ex)
                {
                    failed++;
                    Log.Error("[RimCompanion][SelfTest] " + name + " => FAIL: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            Log.Message("[RimCompanion][SelfTest] done total=" + names.Count + " ok=" + ok + " skipOrFail=" + failed);
        }
    }
}
