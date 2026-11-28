using RimWorld;
using Verse;

namespace RimCompanion
{
    public class Thought_CompanionMemory : Thought_Memory
    {
        public override string LabelCap
        {
            get
            {
                string text = base.LabelCap;
                GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
                Pawn protagonist = comp == null ? null : comp.GetProtagonist();
                if (protagonist != null && !string.IsNullOrEmpty(protagonist.LabelShort))
                {
                    text = text.Replace("主角", protagonist.LabelShort);
                }
                return text;
            }
        }
    }
}
