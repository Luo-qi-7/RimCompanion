using UnityEngine;
using Verse;

namespace RimCompanion
{
    public class MapComponent_Companion : MapComponent
    {
        public MapComponent_Companion(Map map) : base(map)
        {
        }

        public override void MapComponentOnGUI()
        {
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            try
            {
                if (Find.CurrentMap != map || Find.CameraDriver == null) return;
                GameComponent_Companion comp = Current.Game == null ? null : Current.Game.GetComponent<GameComponent_Companion>();
                if (comp == null) return;

                Pawn drawnCompanion = comp.GetCompanion();
                if (drawnCompanion != null && drawnCompanion.Spawned && drawnCompanion.Map == map && comp.IsAIControlled(drawnCompanion))
                {
                    CompanionOverlay.DrawBadge(drawnCompanion);
                    CompanionOverlay.DrawWorkingName(drawnCompanion);
                }

                // If RimTalk is not installed, draw our own lightweight speech bubble.
                if (!ChatBridge.HasRimTalk && comp.lastBubbleText != null && !string.IsNullOrEmpty(comp.lastBubbleText))
                {
                    if (Find.TickManager != null && Find.TickManager.TicksGame - comp.lastBubbleTick <= 600)
                    {
                        Pawn companion = comp.GetCompanion();
                        if (companion != null && companion.Spawned && companion.Map == map)
                        {
                            Vector2 sp = GenMapUI.LabelDrawPosFor(companion, -1.55f);
                            float width = 300f;
                            float height = Text.CalcHeight(comp.lastBubbleText, width - 24f) + 22f;
                            Rect rect = new Rect(sp.x - width / 2f, sp.y - height, width, height);
                            GUI.color = new Color(0f, 0f, 0f, 0.35f);
                            GUI.DrawTexture(new Rect(rect.x + 3f, rect.y + 3f, rect.width, rect.height), BaseContent.WhiteTex);
                            GUI.color = new Color(0.04f, 0.10f, 0.17f, 0.94f);
                            GUI.DrawTexture(rect, BaseContent.WhiteTex);
                            GUI.color = new Color(0.36f, 0.78f, 1f, 0.9f);
                            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1f), BaseContent.WhiteTex);
                            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), BaseContent.WhiteTex);
                            GUI.DrawTexture(new Rect(rect.x, rect.y, 1f, rect.height), BaseContent.WhiteTex);
                            GUI.DrawTexture(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), BaseContent.WhiteTex);
                            GUI.color = new Color(0.92f, 0.97f, 1f, 1f);
                            Widgets.Label(rect.ContractedBy(12f), comp.lastBubbleText);
                        }
                    }
                }
            }
            finally
            {
                Text.Font = oldFont;
            }
        }
    }
}
