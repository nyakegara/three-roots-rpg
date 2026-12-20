using Game.Core.Combat;
using Game.Core.Geometry;
using Microsoft.Xna.Framework;

namespace Game.MonoGame;

/// <summary>Pointy axial projection shared by drawing and mouse picking.</summary>
internal sealed class HexLayout
{
    public const float Radius = 50;
    public const float ElevationStep = 13;
    private const float VerticalCompression = 0.60f;
    // Keep enlarged undead silhouettes inside the field and the complete bottom row
    // above the battle HUD, including stack badges and hover targets.
    private static readonly Vector2 Origin = new(134, 256);

    public Vector2 Center(BattleTile tile) => new(
        Origin.X + MathF.Sqrt(3) * Radius * (tile.Coordinate.Q + tile.Coordinate.R / 2f),
        Origin.Y + 1.5f * Radius * VerticalCompression * tile.Coordinate.R - tile.Height * ElevationStep);

    public Vector2[] Corners(BattleTile tile, float inset = 0)
    {
        var center = Center(tile);
        return Enumerable.Range(0, 6).Select(i =>
        {
            var angle = MathHelper.ToRadians(-90 + 60 * i);
            return center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * VerticalCompression) * (Radius - inset);
        }).ToArray();
    }

    public HexCoord? HitTest(Point point, IReadOnlyList<BattleTile> drawOrder)
    {
        // Front rows cover the hidden part of the slope behind them.
        var halfWidth = MathF.Sqrt(3) * Radius / 2;
        for (var index = drawOrder.Count - 1; index >= 0; index--)
        {
            var tile = drawOrder[index];
            var center = Center(tile);
            var dx = Math.Abs(point.X - center.X);
            if (dx > halfWidth) continue;

            // At the left and right corners the hex is half as tall as at its center.
            var halfHeight = Radius * VerticalCompression * (1 - dx / (2 * halfWidth));
            var dy = point.Y - center.Y;
            if (dy >= -halfHeight && dy <= halfHeight + tile.Height * ElevationStep)
                return tile.Coordinate;
        }
        return null;
    }
}
