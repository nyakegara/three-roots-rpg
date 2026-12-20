using Game.Core.Campaigns;
using Game.Core.World;
using Game.Core.Geometry;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class NecropolisOverlay(PixelCanvas canvas, PixelFont font, WorldMap map, AdventureMapProjection projection)
{
    public void Draw(Campaign? campaign, AdventureMapCamera camera)
    {
        if (map.Id != "undead-01" || campaign is null) return;
        var choices = campaign.SelectedChoiceIds;
        if (choices.GetValueOrDefault("root-vault") is { } rootChoice)
        {
            var vault = ScreenPoint("root-vault");
            if (rootChoice == "seal-path")
            {
                canvas.Rect((int)vault.X - 15, (int)vault.Y - 19, 30, 17, new Color(83, 75, 63));
                canvas.Frame((int)vault.X - 15, (int)vault.Y - 19, 30, 17, new Color(199, 183, 142), 2);
                DrawWorldLabel("НИЖНИЙ ХОД ЗАКРЫТ", vault, new Color(91, 83, 67));
            }
            else
            {
                var fields = ScreenPoint("seed-cart");
                var roots = new Color(118, 133, 73);
                var previous = vault;
                for (var i = 1; i <= 16; i++)
                {
                    var next = Vector2.Lerp(vault, fields, i / 16f);
                    next.X += MathF.Sin(i * 1.8f) * 11;
                    canvas.Line(previous, next, roots, i < 8 ? 4 : 2);
                    canvas.Line(next, next + new Vector2(i % 2 == 0 ? 17 : -19, 13), roots, 2);
                    previous = next;
                }
                DrawWorldLabel("КОРНИ ОТВЕДЕНЫ К ПОЛЯМ", fields, new Color(74, 84, 55));
            }
        }
        if (choices.GetValueOrDefault("name-garden") is { } namesChoice)
        {
            var garden = ScreenPoint("name-garden");
            var copies = namesChoice == "share-copy";
            var cardWidth = copies ? 7 : 12;
            var cardX = (int)garden.X - (copies ? 9 : 6);
            var cardY = (int)garden.Y - 24;
            canvas.Rect(cardX, cardY, cardWidth, 14, new Color(205, 190, 145));
            canvas.Frame(cardX, cardY, cardWidth, 14, new Color(83, 65, 45), 1);
            if (copies)
            {
                canvas.Rect(cardX + 10, cardY + 2, 7, 14, new Color(218, 202, 158));
                canvas.Frame(cardX + 10, cardY + 2, 7, 14, new Color(83, 65, 45), 1);
            }
            DrawWorldLabel(copies ? "КОПИИ У СЕМЕЙ" : "ОПИСЬ У МОРВЕН", garden,
                copies ? new Color(91, 82, 61) : new Color(70, 61, 48));
        }
        if (campaign.CompletedEncounterIds.Contains("last-grove"))
        {
            var grove = ScreenPoint("last-grove");
            canvas.Line(new Vector2(grove.X - 14, grove.Y - 9), new Vector2(grove.X + 11, grove.Y + 7),
                new Color(135, 91, 68), 4);
            canvas.Line(new Vector2(grove.X - 11, grove.Y + 8), new Vector2(grove.X + 13, grove.Y - 8),
                new Color(135, 91, 68), 4);
            DrawWorldLabel("РОЩА ПОСЛЕ ОСАДЫ", grove, new Color(73, 52, 43));
        }
        if (choices.GetValueOrDefault("seed-cart") == "let-seeds-pass")
        {
            var seeds = ScreenPoint("seed-cart");
            canvas.Line(new Vector2(seeds.X, seeds.Y - 8), new Vector2(seeds.X, seeds.Y - 28),
                new Color(131, 146, 81), 3);
            canvas.Line(new Vector2(seeds.X, seeds.Y - 19), new Vector2(seeds.X - 10, seeds.Y - 24),
                new Color(148, 162, 94), 4);
            canvas.Line(new Vector2(seeds.X, seeds.Y - 15), new Vector2(seeds.X + 10, seeds.Y - 22),
                new Color(148, 162, 94), 4);
        }
        if (campaign.IsUnlocked("ferryman-shortcut"))
            DrawWorldLabel("ПРОТОКА ОТКРЫТА", ScreenPoint("ferryman"), new Color(67, 83, 80));
        if (campaign.IsUnlocked("gardener-shortcut"))
            DrawWorldLabel("ПУТЬ КО ДВОРУ ОТКРЫТ", ScreenPoint("seed-cart"), new Color(74, 84, 55));

        Vector2 ScreenPoint(string pointId)
        {
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == pointId);
            return camera.ToScreen(projection.ProjectPoint(point));
        }

        void DrawWorldLabel(string text, Vector2 anchor, Color fill)
        {
            var width = text.Length * 6 + 12;
            var x = Math.Clamp((int)anchor.X - width / 2, 8, 1272 - width);
            var y = Math.Clamp((int)anchor.Y - 48, 76, 550);
            canvas.Rect(x, y, width, 18, fill * .9f);
            font.Draw(text, x + 6, y + 5, new Color(235, 222, 188), 1);
        }
    }
}
