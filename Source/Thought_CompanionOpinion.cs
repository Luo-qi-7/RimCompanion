using RimWorld;
using Verse;

namespace RimCompanion
{
    public class Thought_CompanionOpinion : Thought_MemorySocial
    {
        public int customOpinionOffset;
        public string customLabel;

        public override float OpinionOffset()
        {
            return customOpinionOffset;
        }

        public override string LabelCap
        {
            get
            {
                string label = string.IsNullOrEmpty(customLabel) ? base.LabelCap : customLabel;
                Pawn protagonist = null;
                if (Current.Game != null)
                {
                    GameComponent_Companion comp = Current.Game.GetComponent<GameComponent_Companion>();
                    if (comp != null) protagonist = comp.GetProtagonist();
                }
                if (protagonist != null)
                    label = label.Replace("玩家", protagonist.LabelShort).Replace("主角", protagonist.LabelShort);
                return label;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref customOpinionOffset, "customOpinionOffset", 0);
            Scribe_Values.Look(ref customLabel, "customLabel");
        }
    }
}
