using RimWorld;
using Verse;

namespace RimCompanion
{
    public class ThoughtWorker_CompanionNear : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
            if (comp == null || !comp.IsCompanion(p) || !comp.IsAIControlled(p)) return ThoughtState.Inactive;

            string defName = def == null ? "" : def.defName;

            Pawn protagonist = comp.GetProtagonist();
            if (protagonist == null)
            {
                // 主角已死亡时 GetProtagonist() 会返回 null，这里单独把“主角死亡”这条持久心情托住。
                if (defName == "RimCompanion_ProtagonistDead" && comp.ProtagonistIsGone)
                    return ThoughtState.ActiveAtStage(0);
                return ThoughtState.Inactive;
            }

            if (protagonist.Dead)
                return defName == "RimCompanion_ProtagonistDead" ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;

            float distance = -1f;
            if (protagonist.Map != null && protagonist.Map == p.Map && p.Spawned)
                distance = p.Position.DistanceTo(protagonist.Position);

            switch (defName)
            {
                case "RimCompanion_NearProtagonist":
                    return distance >= 0f && distance <= 8f ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistFar":
                    return distance < 0f || distance > 20f ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistDowned":
                    return protagonist.Downed ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistInjured":
                    return protagonist.Downed || (protagonist.health != null && protagonist.health.summaryHealth != null && protagonist.health.summaryHealth.SummaryHealthPercent < 0.65f)
                        ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistHungry":
                    return protagonist.needs != null && protagonist.needs.food != null && protagonist.needs.food.CurLevelPercentage < 0.25f
                        ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistTired":
                    return protagonist.needs != null && protagonist.needs.rest != null && protagonist.needs.rest.CurLevelPercentage < 0.25f
                        ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistSad":
                    return protagonist.needs != null && protagonist.needs.mood != null && protagonist.needs.mood.CurLevelPercentage < 0.30f
                        ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
                case "RimCompanion_ProtagonistHappy":
                    return protagonist.needs != null && protagonist.needs.mood != null && protagonist.needs.mood.CurLevelPercentage > 0.80f
                        ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
            }
            return ThoughtState.Inactive;
        }
    }
}
