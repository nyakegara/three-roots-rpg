using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class BattleCommanderRenderer(PixelCanvas canvas, AssetCatalog assets, PixelFont font,
    BattlefieldRenderer field, CampaignBattle? session)
{

    public void DrawMorwenTargetPreview(Battle battle, bool targeting)
    {
        if (!targeting || session is null) return;
        foreach (var option in session.GetMorwenRaiseOptions())
        {
            var unit = battle.Units.FirstOrDefault(candidate => candidate.Id == option.BattleUnitId);
            if (unit is null) continue;
            var corners = field.Layout.Corners(battle.Map.GetTile(unit.Position)!, 6);
            canvas.Polygon(corners, new Color(163, 194, 139) * 0.28f);
            canvas.Outline(corners, new Color(196, 218, 154), 2);
            var center = field.Layout.Center(battle.Map.GetTile(unit.Position)!);
            font.Draw("+" + option.Count, (int)center.X + 13, (int)center.Y - 23,
                new Color(220, 234, 178), 2);
        }
    }

    public void DrawVolley(Battle battle, float seconds, float remaining)
    {
        if (battle.VolleyTarget is { } origin)
        foreach (var mark in battle.VolleyArea(origin))
        {
            var tile = battle.Map.GetTile(mark)!;
            var center = field.Layout.Center(tile);
            var border = field.Layout.Corners(tile, 3);
            var color = Color.Lerp(Color.OrangeRed, Color.Gold, .35f + .3f * MathF.Sin(6 * seconds));
            canvas.Polygon(border, Color.Red * .18f);
            canvas.Outline(border, color, 4);
            if (mark != origin) continue;
            canvas.Outline(field.Layout.Corners(tile, 9), Color.OrangeRed, 2);
            int x = (int)center.X, y = (int)center.Y - 86;
            canvas.Rect(x - 21, y, 42, 19, new Color(90, 22, 16));
            canvas.Frame(x - 21, y, 42, 19, color, 1);
            font.Draw("-50", x - 18, y + 2, Color.Wheat, 2);
            canvas.Polygon([new(x-6,y+19), new(x+6,y+19), new(x,y+26)], color);
        }
        if (remaining <= 0 || battle.VolleyImpact is not { } impact) return;
        foreach (var hit in battle.VolleyArea(impact))
            DrawArrows(field.Layout.Center(battle.Map.GetTile(hit)!), remaining);
    }

    private void DrawArrows(Vector2 aim, float remaining)
    {
        for (int i = 0; i < 9; i++)
        {
            float t = Math.Clamp((.9f - remaining - i * .026f) / .4f, 0, 1);
            if (t <= 0) continue;
            var tip = aim + new Vector2(i * 23 % 57 - 28 + i % 9, i * 11 % 31 - 17)
                + new Vector2(94, -310) * (1 - t);
            var shaft = new Vector2(7, -23);
            var fade = Math.Min(1, remaining * 6);
            canvas.Line(tip, tip + shaft, Color.Black * fade, 4);
            canvas.Line(tip, tip + shaft, Color.Wheat * fade, 2);
            canvas.Line(tip + shaft, tip + shaft + new Vector2(4, -5), Color.Red * fade, 3);
            canvas.Polygon([tip + new Vector2(-1,5), tip + new Vector2(-3,-5),
                tip + new Vector2(5,-3)], Color.Silver * fade);
        }
    }

    public void DrawLiaraRoots(Battle battle)
    {
        if (session is null || session.LastLiaraMarkedCells.Count == 0) return;
        var pending = battle.PendingRoots;
        var active = battle.ActiveRoots;
        foreach (var coordinate in pending.Union(active))
        {
            var tile = battle.Map.GetTile(coordinate);
            if (tile is null) continue;
            var corners = field.Layout.Corners(tile, 4);
            if (active.Contains(coordinate))
            {
                canvas.Polygon(corners, BattleHud.RootActive * 0.22f);
                canvas.Outline(corners, BattleHud.RootActive, 2);
                DrawRoots(field.Layout.Center(tile));
            }
            if (pending.Contains(coordinate))
                canvas.Outline(field.Layout.Corners(tile, 8), BattleHud.RootPending, 2);
        }
    }

    private void DrawRoots(Vector2 center)
    {
        // Keep the centre clear for the stack and its counter.
        foreach (var side in new[] { -1, 1 })
        {
            Vector2 Point(int x, int y) => center + new Vector2(side * x, y);
            void Root(Vector2 a, Vector2 b, int width)
            {
                canvas.Line(a, b, new Color(51, 30, 45), width + 2);
                canvas.Line(a, b, new Color(169, 105, 61), width);
                canvas.Line(a, b, new Color(255, 202, 111), 1);
            }
            Root(Point(1, 15), Point(12, 12), 4);
            Root(Point(12, 12), Point(19, 5), 3);
            Root(Point(19, 5), Point(17, -4), 2);
            Root(Point(17, -4), Point(21, -9), 1);
            Root(Point(12, 12), Point(24, 11), 1);
            canvas.Line(Point(18, 2), Point(24, -2), new Color(44, 69, 35), 5);
            canvas.Line(Point(18, 1), Point(24, -3), new Color(182, 221, 88), 3);
        }
    }

    public void DrawBattleCommanders(float seconds, float flashSeconds)
    {
        if (session is not { } campaignBattle) return;
        DrawCommander(AssetCatalog.HeroKey(campaignBattle.HeroId), new Rectangle(32, 438, 62, 92), false);
        if (campaignBattle.Encounter.Id == "last-grove")
            DrawCommander(AssetCatalog.HeroKey("flora"), new Rectangle(1184, 438, 62, 92), true);
        else if (campaignBattle.Encounter.Id == "edric-stand")
            DrawCommander(AssetCatalog.HeroKey("human"), new Rectangle(1184, 438, 62, 92), true);

        void DrawCommander(string key, Rectangle bounds, bool faceLeft)
        {
            var bob = (int)MathF.Round(MathF.Sin(seconds * 2.4f) * 1.2f);
            bounds.Offset(0, bob);
            if (flashSeconds > 0f && !faceLeft)
            {
                var pulse = 0.25f + 0.35f * MathF.Sin(flashSeconds * 14f);
                var glow = new Color(165, 190, 130) * pulse;
                canvas.Rect(bounds.X - 8, bounds.Bottom - 14, bounds.Width + 16, 2, glow);
                canvas.Rect(bounds.X - 4, bounds.Bottom - 18, bounds.Width + 8, 2, glow * 0.7f);
            }
            if (!assets.TryDrawIdle(canvas, key, bounds, (int)(seconds * 2f) % 4, out _) &&
                !assets.TryDrawCropped(canvas, key, bounds, faceLeft))
            {
                canvas.Polygon([new Vector2(bounds.Center.X - 18, bounds.Bottom - 38),
                    new Vector2(bounds.Center.X + 14, bounds.Bottom - 38),
                    new Vector2(bounds.Center.X + 25, bounds.Bottom),
                    new Vector2(bounds.Center.X - 25, bounds.Bottom)],
                    faceLeft ? new Color(58, 91, 47) : new Color(72, 54, 75));
            }
        }
    }
}
