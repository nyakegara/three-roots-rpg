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
    private readonly BattleLandscape _landscape;
    private readonly Dictionary<HexCoord, BattlefieldPropKind> _propsByCoordinate;
    private static readonly int[] SharedEdgeByNeighbor = [1, 0, 5, 4, 3, 2];

    public HexLayout Layout { get; }
    public IReadOnlyList<BattleTile> DrawOrder { get; }

    public BattlefieldRenderer(PixelCanvas canvas, AssetCatalog assets, BattleMap map,
        IReadOnlyList<BattlefieldProp> props, BattlefieldTerrain terrain = BattlefieldTerrain.Forest)
    {
        _canvas = canvas;
        _assets = assets;
        _map = map;
        _landscape = new BattleLandscape(terrain);
        Layout = new HexLayout();
        _propsByCoordinate = props.ToDictionary(prop => prop.Coordinate, prop => prop.Kind);
        DrawOrder = map.Tiles.OrderBy(tile => tile.Coordinate.R)
            .ThenBy(tile => tile.Coordinate.Q).ToArray();
        foreach (var tile in DrawOrder)
            _surfaceMarks.Add(tile.Coordinate, SurfaceMarks(tile));
    }

    public HexCoord? HitTest(Point point) => Layout.HitTest(point, DrawOrder);

    public void DrawTerrain(bool showGrid, float nightBlend, float time = 0)
    {
        _landscape.Draw(_canvas, _assets, nightBlend, time);

        using (_canvas.PushTint(BattleLighting.AmbientTint(nightBlend)))
            DrawTerraces(showGrid);
    }

    public void DrawProps(float nightBlend, Func<HexCoord, bool> occupied)
    {
        // Terrain props receive the full ambient night tint.
        using (_canvas.PushTint(BattleLighting.ForegroundTint(nightBlend)))
        foreach (var tile in DrawOrder)
        {
            var center = Layout.Center(tile);
            var x = (int)center.X;
            var y = (int)center.Y;
            if (!_propsByCoordinate.TryGetValue(tile.Coordinate, out var kind))
            {
                if (tile.IsPassable) continue;
                kind = BattlefieldPropKind.Rock;
            }
            if (kind == BattlefieldPropKind.Shrub && tile.IsPassable && occupied(tile.Coordinate)) continue;
            BattlefieldPropArt.Draw(_canvas, _assets, kind, x, y);
        }

    }

    // Called inside the unit's lighting scope, before its status and count badge.
    public void DrawCover(HexCoord position)
    {
        if (_propsByCoordinate.TryGetValue(position, out var kind) &&
            kind == BattlefieldPropKind.Shrub && _map.GetTile(position) is { IsPassable: true } tile)
        {
            var center = Layout.Center(tile);
            BattlefieldPropArt.Draw(_canvas, _assets, kind, (int)center.X, (int)center.Y);
        }
    }

    private Color Soil => _landscape.Earth;
    private Color Grass => _landscape.Rim;
    private Color Slope => _landscape.Ground;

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
                var drop = new Vector2(0, levels * HexLayout.ElevationStep);
                _canvas.Polygon([a, b, b + drop, a + drop], Soil * (edge == 2 ? .98f : .84f));
                for (var k = 1; k < 14; k += _landscape.Masonry ? 4 : 1)
                {
                    var p = Vector2.Lerp(a, b, k / 14f);
                    var n = Math.Abs(tile.Coordinate.Q * 17 + k * 13 + tile.Coordinate.R * 5);
                    _canvas.Line(p, p + drop * (.28f + n % 8 * .09f), Slope * .52f, _landscape.Masonry ? 6 : 1 + n % 4);
                }
                _canvas.Line(a + drop, b + drop, Color.Black * .5f, 2);
            }

            var tint = tile.Height switch { 0 => Soil, 1 => Grass, _ => Color.Lerp(Grass, Color.White, .35f) };
            _canvas.Polygon(corners, tint * (tile.Height == 0 ? .16f : tile.Height == 1 ? .23f : .45f));
            foreach (var mark in _surfaceMarks[tile.Coordinate])
                _canvas.Rect(mark.X, mark.Y, mark.Width, mark.Height, mark.Tint);
            if (showGrid) _canvas.Outline(corners, Grass * .24f, 1);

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
    private readonly Dictionary<HexCoord, Mark[]> _surfaceMarks = new();

    private Mark[] SurfaceMarks(BattleTile tile)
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
}
