using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    public static class CompanionOverlay
    {
        public static bool IsWorking(Pawn pawn)
        {
            if (pawn == null || pawn.jobs == null) return false;
            JobDef def = pawn.CurJobDef;
            if (def == null) return false;
            return def != JobDefOf.Wait
                && def != JobDefOf.Wait_Wander
                && def != JobDefOf.GotoWander
                && def != JobDefOf.Goto;
        }

        public static Color MarkerColor()
        {
            Color color;
            string hex = RimCompanionMod.Settings == null ? "" : RimCompanionMod.Settings.aiMarkerColor;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out color)) return color;
            return new Color(0.31f, 0.76f, 0.97f, 0.95f);
        }

        public static string MarkerText()
        {
            string text = RimCompanionMod.Settings == null ? "" : RimCompanionMod.Settings.aiMarkerText;
            return string.IsNullOrEmpty(text) ? "伴" : text;
        }

        public static void DrawBadge(Pawn pawn)
        {
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            try
            {
                Vector2 sp = GenMapUI.LabelDrawPosFor(pawn, -1.2f);
                Rect badge = new Rect(sp.x - 20f, sp.y - 16f, 40f, 22f);
                GUI.color = MarkerColor();
                Widgets.Label(badge, MarkerText());
                GUI.color = Color.white;
            }
            finally
            {
                Text.Font = oldFont;
            }
        }

        public static void DrawWorkingName(Pawn pawn)
        {
            if (pawn == null) return;
            DrawWorkingLabelAt(GenMapUI.LabelDrawPosFor(pawn, -1.55f), pawn.LabelShort);
        }

        public static void DrawWorkingLabelAt(Vector2 pos, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            try
            {
                Color outline = new Color(0.02f, 0.12f, 0.28f, 1f);
                Color blue = new Color(0.35f, 0.80f, 1f, 1f);
                GenMapUI.DrawThingLabel(new Vector2(pos.x - 1f, pos.y), name, outline);
                GenMapUI.DrawThingLabel(new Vector2(pos.x + 1f, pos.y), name, outline);
                GenMapUI.DrawThingLabel(new Vector2(pos.x, pos.y - 1f), name, outline);
                GenMapUI.DrawThingLabel(new Vector2(pos.x, pos.y + 1f), name, outline);
                GenMapUI.DrawThingLabel(pos, name, blue);
            }
            finally
            {
                Text.Font = oldFont;
            }
        }
    }
}
