using Game.Core.Campaigns;
using Game.Core.World;
using Game.Core.Geometry;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class NecropolisOverlay(PixelCanvas canvas, WorldMap map, AdventureMapProjection projection)
{
    public void Draw(Campaign? campaign, AdventureMapCamera camera)
    {
        if (map.Id != "undead-01" || campaign is null) return;
        if (campaign.CompletedEncounterIds.Contains("last-grove"))
        {
            var grove = ScreenPoint("last-grove");
            canvas.Line(new Vector2(grove.X - 14, grove.Y - 9), new Vector2(grove.X + 11, grove.Y + 7),
                new Color(135, 91, 68), 4);
            canvas.Line(new Vector2(grove.X - 11, grove.Y + 8), new Vector2(grove.X + 13, grove.Y - 8),
                new Color(135, 91, 68), 4);
        }
        if (campaign.SelectedChoiceIds.GetValueOrDefault("seed-cart") == "let-seeds-pass")
        {
            var seeds = ScreenPoint("seed-cart");
            canvas.Line(new Vector2(seeds.X, seeds.Y - 8), new Vector2(seeds.X, seeds.Y - 28),
                new Color(131, 146, 81), 3);
            canvas.Line(new Vector2(seeds.X, seeds.Y - 19), new Vector2(seeds.X - 10, seeds.Y - 24),
                new Color(148, 162, 94), 4);
            canvas.Line(new Vector2(seeds.X, seeds.Y - 15), new Vector2(seeds.X + 10, seeds.Y - 22),
                new Color(148, 162, 94), 4);
        }
        Vector2 ScreenPoint(string pointId)
        {
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == pointId);
            return camera.ToScreen(projection.ProjectPoint(point));
        }
    }
}
