using Game.Core.Combat;
using Game.Core.Combat.Generation;
using Game.Core.Geometry;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

/// <summary>Shared field layers and projection for preview and playable combat.</summary>
internal sealed class BattlefieldRenderer
{
    private readonly PixelCanvas _canvas;
    private readonly AssetCatalog _assets;
    private readonly BattleMap _map;
    private readonly bool _mountain;
    private readonly Dictionary<HexCoord, BattlefieldPropKind> _propsByCoordinate;
    private static readonly int[] SharedEdgeByNeighbor = [1, 0, 5, 4, 3, 2];

    public HexLayout Layout { get; }
    public IReadOnlyList<BattleTile> DrawOrder { get; }

    public BattlefieldRenderer(PixelCanvas canvas, AssetCatalog assets, BattleMap map,
        IReadOnlyList<BattlefieldProp> props, bool mountain = false)
    {
        _canvas = canvas;
        _assets = assets;
        _map = map;
        _mountain = mountain;
        Layout = new HexLayout { ElevationStep = mountain ? 13 : 2 };
        _propsByCoordinate = props.ToDictionary(prop => prop.Coordinate, prop => prop.Kind);
        DrawOrder = map.Tiles.OrderBy(tile => tile.Coordinate.R)
            .ThenBy(tile => tile.Coordinate.Q).ToArray();
        if (mountain)
            foreach (var tile in DrawOrder)
                _grassMarks.Add(tile.Coordinate, GrassMarks(tile));
    }

    public HexCoord? HitTest(Point point) => Layout.HitTest(point, DrawOrder);

    public void DrawTerrain(bool showGrid, float nightBlend)
    {
        BattlefieldBackdrop.Draw(_canvas, _assets, nightBlend);

        if (_mountain)
        {
            using (_canvas.PushTint(BattleLighting.AmbientTint(nightBlend)))
                DrawTerraces(showGrid);
            return;
        }

        if (showGrid)
        {
            using (_canvas.PushTint(BattleLighting.AmbientTint(nightBlend)))
                DrawElevationSurface();
        }

        // Height walls remain visible even when the tactical grid is hidden.
        DrawElevationEdges();

        if (showGrid)
            foreach (var tile in DrawOrder)
                _canvas.Outline(Layout.Corners(tile, 1), Translucent(188, 193, 133, 85), 1);

    }

    public void DrawProps(float nightBlend)
    {
        // Terrain props receive the full ambient night tint.
        using (_canvas.PushTint(BattleLighting.ForegroundTint(nightBlend)))
        foreach (var tile in DrawOrder)
        {
            var center = Layout.Center(tile);
            var x = (int)center.X;
            var y = (int)center.Y;
            if (_propsByCoordinate.TryGetValue(tile.Coordinate, out var kind))
                BattlefieldPropArt.Draw(_canvas, kind, x, y);
            else if (!tile.IsPassable)
                DrawRock(x, y);
        }

    }

    private void DrawElevationSurface()
    {
        foreach (var tile in DrawOrder)
        {
            var tint = tile.Height switch
            {
                0 => Translucent(62, 91, 54, 34),
                1 => Translucent(176, 143, 68, 78),
                _ => Translucent(239, 184, 75, 110)
            };
            _canvas.Polygon(Layout.Corners(tile, 4), tint);
        }
    }

    private static readonly Color Soil = new(76, 48, 33);
    private static readonly Color Grass = new(192, 203, 96);
    private static readonly Color Slope = new(101, 120, 50);

    private void DrawTerraces(bool showGrid)
    {
        foreach (var tile in DrawOrder)
        {
            var corners = Layout.Corners(tile);
            var neighbors = tile.Coordinate.GetNeighbors();
            var center = Layout.Center(tile);
            // Only the two edges facing the camera have visible vertical faces.
            foreach (var direction in FrontNeighbors)
            {
                var other = _map.GetTile(neighbors[direction]);
                var levels = tile.Height - (other?.Height ?? 0);
                if (levels <= 0) continue;
                var edge = SharedEdgeByNeighbor[direction];
                var a = corners[edge];
                var b = corners[edge + 1];
                var drop = new Vector2(0, levels * Layout.ElevationStep);
                _canvas.Polygon([a, b, b + drop, a + drop], Soil * (edge == 2 ? .98f : .84f));
                for (var k = 1; k < 14; k++)
                {
                    var p = Vector2.Lerp(a, b, k / 14f);
                    var n = Math.Abs(tile.Coordinate.Q * 17 + k * 13 + tile.Coordinate.R * 5);
                    _canvas.Line(p, p + drop * (.28f + n % 8 * .09f), Slope * .52f, 1 + n % 4);
                }
                _canvas.Line(a + drop, b + drop, Color.Black * .5f, 2);
            }

            var tint = tile.Height switch { 0 => new Color(33, 71, 37), 1 => Slope, _ => new Color(169, 187, 81) };
            _canvas.Polygon(corners, tint * .45f);
            foreach (var mark in _grassMarks[tile.Coordinate])
                _canvas.Rect(mark.X, mark.Y, mark.Width, mark.Height, mark.Tint);
            if (showGrid) _canvas.Outline(corners, Grass * (36f / 255), 1);

            for (var k = 0; k < neighbors.Count; k++)
            {
                var other = _map.GetTile(neighbors[k]);
                if (other is null || other.Height >= tile.Height) continue;
                var edge = SharedEdgeByNeighbor[k];
                var a = corners[edge];
                var b = corners[(edge + 1) % 6];
                var inset = Vector2.Normalize(center - (a + b) / 2) * 2;
                _canvas.Line(a, b, Soil, 3);
                _canvas.Line(a + inset, b + inset, Grass, 2);
            }
        }
    }

    private static readonly int[] FrontNeighbors = [5, 4];
    private readonly record struct Mark(int X, int Y, int Width, int Height, Color Tint);
    private readonly Dictionary<HexCoord, Mark[]> _grassMarks = new();

    private Mark[] GrassMarks(BattleTile tile)
    {
        var center = Layout.Center(tile);
        var random = new Random(tile.Coordinate.Q * 751 + tile.Coordinate.R * 101);
        var marks = new List<Mark>(52);
        for (var k = 0; k < 52; k++)
        {
            var x = random.Next(-37, 38);
            var y = random.Next(-23, 24);
            if (Math.Abs(y) + Math.Abs(x) * .35f > 26) continue;
            marks.Add(new Mark((int)center.X + x, (int)center.Y + y, random.Next(1, 7),
                random.Next(1, 3), k % 2 == 0 ? Grass * .17f : Soil * .22f));
        }
        return marks.ToArray();
    }

    private void DrawElevationEdges()
    {
        foreach (var tile in DrawOrder)
        {
            var corners = Layout.Corners(tile);
            var neighbors = tile.Coordinate.GetNeighbors();
            for (var direction = 0; direction < neighbors.Count; direction++)
            {
                var neighbor = _map.GetTile(neighbors[direction]);
                if (neighbor is null || tile.Height <= neighbor.Height)
                    continue;

                var edge = SharedEdgeByNeighbor[direction];
                var first = corners[edge];
                var second = corners[(edge + 1) % corners.Length];
                var difference = tile.Height - neighbor.Height;
                var midpoint = (first + second) / 2;
                var inward = Vector2.Normalize(Layout.Center(tile) - midpoint);

                // A dark earthen face with a thin grass rim marks only actual level changes.
                _canvas.Line(first, second, Translucent(83, 56, 36, 238), 3 + difference);
                _canvas.Line(first + inward * 2, second + inward * 2,
                    Translucent(163, 171, 94, 215), 1);
            }
        }
    }

    private void DrawRock(int x, int y)
    {
        if (!_assets.TryDraw(_canvas, AssetCatalog.Rock, new Rectangle(x - 28, y - 28, 56, 48)))
            FantasyArt.DrawRock(_canvas, x, y);
    }

    private static Color Translucent(int red, int green, int blue, int alpha) =>
        new Color(red, green, blue) * (alpha / 255f);
}
