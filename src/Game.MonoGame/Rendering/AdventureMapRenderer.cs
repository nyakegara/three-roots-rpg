using System.Numerics;
using Game.Core.Geometry;
using Game.Core.World;
using Game.Core.Navigation;
using Microsoft.Xna.Framework;
using WorldVector2 = System.Numerics.Vector2;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Game.MonoGame.Rendering;

/// <summary>Paints the campaign landscape without exposing the route graph's hex topology.</summary>
internal sealed class AdventureMapRenderer(PixelCanvas canvas, AssetCatalog assets)
{
    public float MapRatio { get; set; } = 1;
    private int MapViewportHeight => (int)MathF.Ceiling(596 * MapRatio);
    private int MapWidth => (int)MathF.Ceiling(1280 * MapRatio);
    private static readonly Color Grass = new(91, 117, 51);
    private static readonly Color GrassLight = new(112, 133, 61);
    private static readonly Color Water = new(54, 91, 105);
    private static readonly Color Ink = new(39, 40, 23);
    private bool _compactMap;
    private string _heroId = "flora";
    private IReadOnlySet<string>? _activeQuestPoints;

    internal static WorldVector2 IdleActorOffset(string pointId) =>
        pointId == "guide-dialogue" ? new WorldVector2(-56, 5) : WorldVector2.Zero;

    internal static Rectangle IdleActorBounds(WorldVector2 ground, bool compact, string? key = null) => !compact && key is "unit.undead.nachzehrer.idle" or "unit.human.inquisitor.idle"
        ? new Rectangle((int)ground.X - 36, (int)ground.Y - 80, 72, 88)
        : compact || key != null
        ? new Rectangle((int)ground.X - 32, (int)ground.Y - 72, 64, 80)
        : new Rectangle((int)ground.X - 40, (int)ground.Y - 82, 80, 100);

    internal static bool IsIdleActorHit(WorldVector2 pointer, WorldVector2 ground, bool compact, bool questMarker, string? key = null)
    {
        var bounds = IdleActorBounds(ground, compact, key);
        if (questMarker) bounds = new(bounds.X, bounds.Y - 22, bounds.Width, bounds.Height + 22);
        return bounds.Contains((int)pointer.X, (int)pointer.Y);
    }

    internal static bool IsPointVisible(WorldPointOfInterest point, bool compactMap,
        IReadOnlyDictionary<string, string> idleActors, IReadOnlySet<string>? activeQuestPoints,
        IReadOnlySet<string>? activeEncounterPoints = null,
        IReadOnlySet<string>? activeRecruitmentPoints = null)
    {
        if (point.Type.Equals("gate", StringComparison.OrdinalIgnoreCase)) return false;
        if (point.Type.Equals("encounter", StringComparison.OrdinalIgnoreCase) &&
            activeEncounterPoints is not null && !activeEncounterPoints.Contains(point.Id)) return false;
        if (point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) &&
            activeRecruitmentPoints is not null && !activeRecruitmentPoints.Contains(point.Id)) return false;
        if (compactMap && point.Type.Equals("encounter", StringComparison.OrdinalIgnoreCase))
            return idleActors.ContainsKey(point.Id);
        if (point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase) && activeQuestPoints is not null)
            return activeQuestPoints.Contains(point.Id) || idleActors.ContainsKey(point.Id);
        return true;
    }

    public void Draw(WorldMap map, AdventureMapProjection projection, AdventureMapCamera camera,
        HexCoord heroPosition, IReadOnlyList<HexCoord> route, HexCoord? hoveredTile,
        IReadOnlyDictionary<string, string> idleActors, float idleSeconds, bool drawHero = true,
        AdventureTravel? travel = null, MapPosition? hoverPosition = null, bool showNavigation = false,
        IReadOnlySet<string>? activeQuestPoints = null,
        IReadOnlySet<string>? activeEncounterPoints = null,
        IReadOnlySet<string>? activeRecruitmentPoints = null, AdventurePath? hoverRoute = null, bool detailedTerrain = false, bool cryptResolved = false)
    {
        _compactMap = map.Id == "flora-01";
        _heroId = map.Id switch { "human-01" => "edric", "undead-01" => "morven", _ => "flora" };
        _activeQuestPoints = activeQuestPoints;
        var viewport = new Rectangle(0, 0, MapWidth, (int)MathF.Ceiling(600 * MapRatio));
        using var clip = canvas.PushClip(viewport);
        var mapScale = canvas.UiScale / MapRatio;
        canvas.SwitchLayer(mapScale, smooth: true);
        var hasScenicGround = DrawGround(map, projection, camera);
        canvas.SwitchLayer(mapScale);
        if (!hasScenicGround) DrawWater(map, projection, camera);
        // Authored landscapes already contain their main trails.
        // The graph stays invisible so it cannot draw straight lines across the art.
        if (map.Id != "undead-01" && map.Id != "flora-01" && (map.Id != "human-01" || !assets.HasAsset(AssetCatalog.HumanBorderGround)))
            DrawRoadNetwork(map, projection, camera);
        if (travel is null) DrawRoute(map, projection, camera, route);
        else DrawFreeRoute(projection, camera, travel, hoverRoute);
        if (showNavigation && map.Navigation is { } navigation)
        {
            foreach (var region in navigation.WalkableAreas)
                _canvasOutline(region.Points, new Color(235, 199, 105));
            foreach (var hole in navigation.BlockedAreas)
                _canvasOutline(hole.Points, new Color(231, 104, 80));
            void _canvasOutline(IReadOnlyList<MapPosition> points, Color color) => canvas.Outline(points
                .Select(p => camera.ToScreen(projection.FromArt(p)))
                .Select(p => new XnaVector2(p.X, p.Y)).ToArray(), color, 2);
        }

        if (_compactMap && travel != null)
            foreach (var gate in travel.Surface.Definition.Gates)
                if (gate.UnlockId == "north-gate" && travel.Surface.IsClosed(gate))
                {
                    var a = camera.ToScreen(projection.FromArt(gate.Points[3]));
                    var b = camera.ToScreen(projection.FromArt(gate.Points[2]));
                    DrawPalisade(new(a.X, a.Y), new(b.X, b.Y));
                }

        // Keep sprite sizes in UI pixels, but sort by the original ground position.
        void DrawSprite(Action draw)
        {
            canvas.SwitchLayer(canvas.UiScale);
            using (canvas.SoftenNight(0.55f)) draw();
            canvas.SwitchLayer(mapScale);
        }

        var objects = new List<(float Depth, Action Draw)>();
        foreach (var tile in map.Tiles)
        {
            var screen = camera.ToScreen(projection.Project(tile.Coordinate, tile.Height));
            if (screen.X < -120 || screen.X > viewport.Width + 120 || screen.Y < -160 || screen.Y > viewport.Height + 100)
                continue;
            if (map.Navigation is null && tile.TerrainId == "rock") objects.Add((screen.Y, () => DrawRock(screen)));
        }

        foreach (var point in map.PointsOfInterest)
        {
            if (map.GetTile(point.Coordinate) is not { } tile) continue;
            if (!IsPointVisible(point, _compactMap, idleActors, activeQuestPoints,
                    activeEncounterPoints, activeRecruitmentPoints)) continue;
            var screen = camera.ToScreen(projection.ProjectPoint(point));
            if (point.Id == "root-vault")
            {
                var anchor = screen / MapRatio;
                objects.Add((screen.Y, () => DrawSprite(() =>
                    DrawCryptEntrance(canvas, (int)anchor.X, (int)anchor.Y, !cryptResolved))));
            }
            else if (idleActors.TryGetValue(point.Id, out var idleKey))
            {
                var anchor = (screen + IdleActorOffset(point.Id)) / MapRatio;
                objects.Add((screen.Y, () => DrawSprite(() => DrawIdleActor(point, idleKey, anchor, idleSeconds))));
            }
            else if (point.Type == "quest" && HumanLocationArt.GetAssetKey(point.Id) is null)
                objects.Add((screen.Y, () => DrawSprite(() => DrawPoint(point, tile, screen / MapRatio))));
            else objects.Add((screen.Y, () => DrawPoint(point, tile, screen)));
        }
        if (drawHero && travel is not null)
        {
            var screen = camera.ToScreen(projection.FromArt(travel.Position));
            objects.Add((screen.Y, () => DrawSprite(() => DrawWalkingHero(screen / MapRatio, travel))));
        }
        else if (drawHero && map.GetTile(heroPosition) is { } heroTile)
        {
            var screen = camera.ToScreen(projection.Project(heroPosition, heroTile.Height));
            objects.Add((screen.Y, () => DrawHero(screen)));
        }

        foreach (var item in objects.OrderBy(item => item.Depth)) item.Draw();
        if (travel is not null && hoverPosition is { } cursor)
            DrawTerrainHint(projection, camera, travel.Surface, cursor, detailedTerrain, hoverRoute);
        if (travel is null && hoveredTile is { } hovered && map.GetTile(hovered) is { } hoveredWorldTile)
        {
            var marker = camera.ToScreen(projection.Project(hovered, hoveredWorldTile.Height));
            canvas.Frame((int)marker.X - 23, (int)marker.Y - 17, 46, 34, new Color(236, 211, 139) * 0.85f, 2);
        }
    }

    internal static void DrawCryptEntrance(PixelCanvas canvas, int x, int y, bool quest, int scale = 2)
    {
        var stone = new Color(195, 189, 173);
        var dark = new Color(32, 25, 43);
        void Block(int left, int top, int width, int height, Color color) =>
            canvas.Rect(x + left * scale, y + top * scale, width * scale, height * scale, color);
        Block(-8, -12, 16, 13, dark);
        Block(-6, -15, 12, 4, dark);
        Block(-4, -16, 8, 3, dark);
        Block(-6, -11, 12, 10, stone);
        Block(-5, -13, 10, 4, stone);
        Block(-3, -15, 6, 4, stone);
        Block(-4, -9, 8, 8, dark);
        Block(-2, -11, 4, 3, dark);
        for (var i = 0; i < 3; i++)
            Block(-2 - i, -5 + i * 2, 4 + 2 * i, 1, new Color(151, 215, 210));
        if (quest) QuestPin.Draw(canvas, x + 7 * scale, y - 10 * scale, 1);
    }

    private void DrawPalisade(XnaVector2 left, XnaVector2 right)
    {
        int count = Math.Max(2, (int)((right.X - left.X) / 11));
        for (int i = 0; i <= count; i++)
        {
            var p = XnaVector2.Lerp(left, right, i / (float)count);
            int x = (int)p.X, y = (int)p.Y, h = 25 + i * 7 % 11;
            canvas.Rect(x - 6, y - 3, 17, 7, Ink * .55f);
            canvas.Rect(x - 5, y - h, 11, h, Ink);
            canvas.Rect(x - 4, y - h, 8, h - 2, new Color(109, 57, 34));
            canvas.Rect(x - 4, y - h, 3, h - 2, new Color(186, 121, 61));
            canvas.Polygon([new(x-5,y-h), new(x,y-h-8), new(x+5,y-h)], new Color(238, 195, 115));
        }
        foreach (int offset in new[] { 6, 20 })
        {
            var up = new XnaVector2(0, offset);
            canvas.Line(left - up, right - up, Ink, 6);
            canvas.Line(left - up, right - up, new Color(165, 100, 54), 3);
        }
    }

    private void DrawTerrainHint(AdventureMapProjection projection, AdventureMapCamera camera,
        AdventureSurface surface, MapPosition cursor, bool detailed, AdventurePath? route)
    {
        // Anchor samples to the landscape so the dots stay still as the pointer moves.
        int step = _compactMap ? 13 : 18;
        int radius = _compactMap ? (detailed ? 156 : 56) : 100;
        int cells = (radius + step - 1) / step;
        var center = projection.FromArt(cursor);
        var origin = new WorldVector2(MathF.Round(center.X / step), MathF.Round(center.Y / step)) * step;
        for (int y = -cells; (detailed || _compactMap) && y <= cells; y++)
        for (int x = -cells; x <= cells; x++)
        {
            var sample = origin + new WorldVector2(x, y) * step;
            var distance = WorldVector2.Distance(center, sample);
            if (distance >= radius || distance < 16) continue;
            var p = camera.ToScreen(sample);
            var alpha = Math.Min(1f, (radius - distance) / 42);
            if (!surface.IsWalkable(projection.ToArt(sample)))
            {
                if (_compactMap && detailed &&
                    (surface.IsWalkable(projection.ToArt(sample + new WorldVector2(step, 0))) ||
                     surface.IsWalkable(projection.ToArt(sample - new WorldVector2(step, 0))) ||
                     surface.IsWalkable(projection.ToArt(sample + new WorldVector2(0, step))) ||
                     surface.IsWalkable(projection.ToArt(sample - new WorldVector2(0, step)))))
                {
                    canvas.Rect((int)p.X - 5, (int)p.Y - 2, 10, 5, Ink * alpha);
                    canvas.Rect((int)p.X - 4, (int)p.Y - 1, 8, 3, Color.OrangeRed * alpha);
                }
                continue;
            }
            canvas.Rect((int)p.X - 3, (int)p.Y - 2, 6, 5, Ink * (alpha * 0.8f));
            canvas.Rect((int)p.X - 2, (int)p.Y - 1, 4, 3, new Color(161, 244, 179) * alpha);
        }

        var c = camera.ToScreen(center);
        var open = route?.IsReachable ?? surface.IsWalkable(cursor);
        for (int width = 6; width >= 3; width -= 3)
        {
            var color = width == 6 ? Ink : open ? new Color(161, 244, 179) : new Color(255, 108, 85);
            for (int side = -1; side <= 1; side += 2)
            {
                if (!open)
                {
                    canvas.Line(new(c.X - 10, c.Y - side * 10), new(c.X + 10, c.Y + side * 10), color, width);
                    continue;
                }
                var tip = new WorldVector2(c.X + side * 13, c.Y);
                canvas.Line(tip, new(c.X, c.Y - 9), color, width);
                canvas.Line(tip, new(c.X, c.Y + 9), color, width);
            }
        }
    }

    private void DrawFreeRoute(AdventureMapProjection projection, AdventureMapCamera camera,
        AdventureTravel travel, AdventurePath? hoverRoute)
    {
        var preview = !travel.IsMoving && travel.Destination is null && hoverRoute is { IsReachable: true };
        var path = preview ? hoverRoute!.Points : travel.DisplayPath;
        var dots = preview ? new Color(161, 244, 179) : new Color(239, 207, 139);
        for (var index = 1; index < path.Count; index++)
        {
            var from = camera.ToScreen(projection.FromArt(path[index - 1]));
            var to = camera.ToScreen(projection.FromArt(path[index]));
            var distance = WorldVector2.Distance(from, to);
            for (float step = 0; step < distance; step += 17)
            {
                var p = WorldVector2.Lerp(from, to, step / Math.Max(distance, 1));
                FantasyArt.Oval(canvas, (int)p.X, (int)p.Y + 1, 6, 4, Ink);
                FantasyArt.Oval(canvas, (int)p.X, (int)p.Y, 4, 2, dots);
            }
        }
        var target = travel.Destination;
        if (target is not { } position) return;
        var center = camera.ToScreen(projection.FromArt(position));
        var reachable = travel.Surface.IsWalkable(position) &&
            (travel.Destination is null || travel.Preview.IsReachable);
        var color = reachable ? new Color(242, 210, 140) : new Color(220, 98, 80);
        for (var i = 0; i < 16; i++)
        {
            var a = i * MathF.Tau / 16;
            var b = (i + 1) * MathF.Tau / 16;
            canvas.Line(new(center.X + MathF.Cos(a) * 10, center.Y + MathF.Sin(a) * 5),
                new(center.X + MathF.Cos(b) * 10, center.Y + MathF.Sin(b) * 5), color, 2);
        }
        if (!reachable) canvas.Line(new(center.X - 6, center.Y + 5), new(center.X + 6, center.Y - 5), color, 2);
    }

    private void DrawWalkingHero(WorldVector2 p, AdventureTravel travel)
    {
        ContactShadow.Draw(canvas, new Rectangle((int)p.X - 16, (int)p.Y - 1, 32, 4));
        for (var i = 0; i < 24; i++)
        {
            var a = i * MathF.Tau / 24;
            var b = (i + 1) * MathF.Tau / 24;
            canvas.Line(new(p.X + MathF.Cos(a) * 18, p.Y + MathF.Sin(a) * 6),
                new(p.X + MathF.Cos(b) * 18, p.Y + MathF.Sin(b) * 6), new Color(255, 210, 115), 2);
        }
        if (!assets.TryDrawHeroWalk(canvas, _heroId, _heroId == "morven" ? new((int)p.X - 40, (int)p.Y - 90, 80, 100) : new((int)p.X - 32, (int)p.Y - 72, 64, 80),
                travel.IsMoving, travel.Direction, travel.AnimationSeconds))
            assets.TryDraw(canvas, AssetCatalog.HeroKey(_heroId), new((int)p.X - 22, (int)p.Y - 56, 44, 56));
    }

    private bool DrawGround(WorldMap map, AdventureMapProjection projection, AdventureMapCamera camera)
    {
        var worldRect = new Rectangle((int)-camera.Position.X, (int)-camera.Position.Y,
            (int)projection.WorldSize.X, (int)projection.WorldSize.Y);
        if (map.Id == "flora-01" && DrawFloraIslandTiles(projection, camera))
        {
            canvas.Rect(0, 0, MapWidth, MapViewportHeight, new Color(32, 36, 25) * 0.19f);
            return true;
        }

        var groundKey = map.Id switch
        {
            "undead-01" => AssetCatalog.Necropolis,
            "flora-01" => AssetCatalog.FloraIslandGround,
            "human-01" when assets.HasAsset(AssetCatalog.HumanBorderGround) => AssetCatalog.HumanBorderGround,
            _ => AssetCatalog.AdventureGround
        };
        if (assets.TryDraw(canvas, groundKey, worldRect))
        {
            if (map.Id == "human-01") HumanBorderArt.DrawDamEdit(canvas, assets, worldRect);
            canvas.Rect(0, 0, MapWidth, MapViewportHeight, new Color(32, 36, 25) * 0.19f);
            return true;
        }

        canvas.Rect(0, 0, MapWidth, MapViewportHeight, Grass);
        for (var i = 0; i < 5200; i++)
        {
            var hash = unchecked((uint)(i + 173) * 747796405u + 2891336453u);
            hash = ((hash >> ((int)(hash >> 28) + 4)) ^ hash) * 277803737u;
            hash = (hash >> 22) ^ hash;
            var worldX = hash % (uint)Math.Max(1, projection.WorldSize.X);
            hash = unchecked(hash * 1664525u + 1013904223u);
            var worldY = hash % (uint)Math.Max(1, projection.WorldSize.Y);
            var x = worldX - camera.Position.X;
            var y = worldY - camera.Position.Y;
            if (x < 0 || x >= MapWidth || y < 0 || y >= MapViewportHeight) continue;
            var color = (hash & 3) == 0 ? GrassLight : new Color(76, 104, 45);
            canvas.Rect((int)x, (int)y, 2 + (int)(hash % 3), 1, color * 0.68f);
        }
        return false;
    }

    private bool DrawFloraIslandTiles(AdventureMapProjection projection, AdventureMapCamera camera)
    {
        var keys = new[]
        {
            AssetCatalog.FloraIslandNorthWest, AssetCatalog.FloraIslandNorthEast,
            AssetCatalog.FloraIslandSouthWest, AssetCatalog.FloraIslandSouthEast
        };
        if (keys.Any(key => !assets.HasAsset(key))) return false;

        var tileWidth = projection.WorldSize.X / 2f;
        var tileHeight = projection.WorldSize.Y / 2f;
        var destinations = new Rectangle[keys.Length];
        for (var index = 0; index < keys.Length; index++)
        {
            var column = index % 2;
            var row = index / 2;
            var left = (int)MathF.Round(column * tileWidth - camera.Position.X);
            var right = (int)MathF.Round((column + 1) * tileWidth - camera.Position.X);
            var top = (int)MathF.Round(row * tileHeight - camera.Position.Y);
            var bottom = (int)MathF.Round((row + 1) * tileHeight - camera.Position.Y);
            destinations[index] = new Rectangle(left, top, right - left, bottom - top);
            assets.TryDraw(canvas, keys[index], destinations[index]);
        }

        return true;
    }

    private void DrawWater(WorldMap map, AdventureMapProjection projection, AdventureMapCamera camera)
    {
        foreach (var tile in map.Tiles.Where(tile => tile.TerrainId == "water"))
        {
            var p = camera.ToScreen(projection.Project(tile.Coordinate, tile.Height));
            var seed = tile.Coordinate.Q * 7919 + tile.Coordinate.R * 1543;
            var x = (int)p.X + seed % 25 - 12;
            var y = (int)p.Y + seed % 13 - 6;
            FantasyArt.Oval(canvas, x, y + 10, 75, 43, new Color(34, 67, 78));
            FantasyArt.Oval(canvas, x - 4, y + 5, 62, 33, Water);
            canvas.Line(new XnaVector2(x - 15, y + 3), new XnaVector2(x + 12, y + 3), new Color(120, 158, 161), 2);
        }
    }

    private void DrawRoute(WorldMap map, AdventureMapProjection projection, AdventureMapCamera camera,
        IReadOnlyList<HexCoord> route)
    {
        if (route.Count < 2) return;
        for (var i = 1; i < route.Count; i++)
        {
            if (map.GetTile(route[i - 1]) is not { } a || map.GetTile(route[i]) is not { } b) continue;
            var from = camera.ToScreen(projection.Project(a.Coordinate, a.Height));
            var to = camera.ToScreen(projection.Project(b.Coordinate, b.Height));
            var steps = Math.Max(1, (int)(WorldVector2.Distance(from, to) / 18));
            for (var n = 1; n < steps; n += 2)
            {
                var p = WorldVector2.Lerp(from, to, n / (float)steps);
                FantasyArt.Oval(canvas, (int)p.X, (int)p.Y + 17, 5, 3, Ink * 0.6f);
                FantasyArt.Oval(canvas, (int)p.X, (int)p.Y + 15, 3, 2, new Color(231, 211, 154));
            }
        }
    }

    private void DrawRoadNetwork(WorldMap map, AdventureMapProjection projection, AdventureMapCamera camera)
    {
        var roads = map.Tiles.Where(tile => tile.IsRoad).ToDictionary(tile => tile.Coordinate);
        foreach (var tile in roads.Values)
        {
            var from = camera.ToScreen(projection.Project(tile.Coordinate, tile.Height));
            foreach (var neighbor in tile.Coordinate.GetNeighbors())
            {
                if (!roads.TryGetValue(neighbor, out var next) ||
                    tile.Coordinate.Q > neighbor.Q ||
                    (tile.Coordinate.Q == neighbor.Q && tile.Coordinate.R >= neighbor.R))
                    continue;

                var to = camera.ToScreen(projection.Project(next.Coordinate, next.Height));
                // Keep the trail quieter than the surrounding terrain. A wide,
                // uniform stroke reads as a rail line on the isometric hex grid.
                canvas.Line(new XnaVector2(from.X, from.Y + 3), new XnaVector2(to.X, to.Y + 3),
                    new Color(140, 111, 73) * 0.48f, 6);

                var distance = WorldVector2.Distance(from, to);
                var stones = Math.Max(1, (int)(distance / 13));
                var hash = unchecked((uint)(tile.Coordinate.Q * 7919 + tile.Coordinate.R * 1543));
                for (var index = 1; index < stones; index += 3)
                {
                    var t = index / (float)stones;
                    var point = WorldVector2.Lerp(from, to, t);
                    hash = unchecked(hash * 1664525u + 1013904223u);
                    var jitterX = (int)(hash % 9) - 4;
                    var jitterY = (int)((hash >> 4) % 7) - 3;
                    FantasyArt.Oval(canvas, (int)point.X + jitterX, (int)point.Y + jitterY + 3,
                        2, 1, new Color(206, 174, 120) * 0.38f);
                }
            }
        }
    }

    private void DrawRock(WorldVector2 p)
    {
        var rect = new Rectangle((int)p.X - 29, (int)p.Y - 25, 58, 49);
        if (!assets.TryDraw(canvas, AssetCatalog.Rock, rect)) FantasyArt.DrawRock(canvas, (int)p.X, (int)p.Y);
    }

    private void DrawIdleActor(WorldPointOfInterest point, string idleKey, WorldVector2 p, float seconds)
    {
        var phase = point.Id.Sum(character => (int)character) & 3;
        var frameMs = idleKey.StartsWith("unit.human.", StringComparison.Ordinal) ? 320f : 260f;
        var frame = ((int)(seconds * 1000f / frameMs) + phase) % 4;
        var size = IdleActorBounds(p, _compactMap, idleKey);
        ContactShadow.Draw(canvas, new Rectangle((int)p.X - 17, (int)p.Y - 1, 34, 4));
        if (!assets.TryDrawIdle(canvas, idleKey, size, frame, out var visibleTop))
        {
            var staticKey = idleKey[..^".idle".Length];
            assets.TryDrawCropped(canvas, staticKey, size);
            visibleTop = assets.GetCroppedDestination(staticKey, size).Top;
        }
        if (_activeQuestPoints?.Contains(point.Id) == true)
        {
            QuestPin.Draw(canvas, (int)p.X, visibleTop - 1);
        }
    }

    private void DrawPoint(WorldPointOfInterest point, WorldTile tile, WorldVector2 p)
    {
        if (point.Type.Equals("encounter", StringComparison.OrdinalIgnoreCase))
        {
            ContactShadow.Draw(canvas, new Rectangle((int)p.X - 12, (int)p.Y + 2, 24, 4));
            canvas.Rect((int)p.X - 7, (int)p.Y - 11, 14, 14, new Color(112, 43, 32));
            canvas.Frame((int)p.X - 7, (int)p.Y - 11, 14, 14, new Color(225, 177, 105), 2);
            canvas.Line(new XnaVector2(p.X - 3, p.Y - 5), new XnaVector2(p.X + 3, p.Y - 5),
                new Color(247, 221, 164), 2);
        }
        else if (point.Type.Equals("gate", StringComparison.OrdinalIgnoreCase))
        {
            // The quest reveals the northern trail; no constructed gate belongs here.
            return;
        }
        else if (point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase))
        {
            if (point.Id.Equals("refugee-roll", StringComparison.OrdinalIgnoreCase))
            {
                HumanLocationArt.DrawRefugeeRollMarker(canvas, new Point((int)p.X, (int)p.Y),
                    _activeQuestPoints?.Contains(point.Id) == true);
                return;
            }
            var locationArt = HumanLocationArt.GetAssetKey(point.Id);
            if (locationArt is not null)
            {
                var bounds = HumanLocationArt.Bounds(new Point((int)p.X, (int)p.Y), _compactMap);
                ContactShadow.Draw(canvas, assets.GetVisibleDestination(locationArt, bounds));
                if (assets.TryDraw(canvas, locationArt, bounds)) return;
            }
            ContactShadow.Draw(canvas, new Rectangle((int)p.X - 12, (int)p.Y + 2, 24, 4));
            QuestPin.Draw(canvas, (int)p.X, (int)p.Y);
        }
        else if (point.Type.Equals("treasure", StringComparison.OrdinalIgnoreCase))
        {
            var rect = new Rectangle((int)p.X - 25, (int)p.Y - 37, 50, 43);
            ContactShadow.Draw(canvas, assets.GetVisibleDestination(AssetCatalog.Treasure, rect));
            if (!assets.TryDraw(canvas, AssetCatalog.Treasure, rect))
                ExplorationArt.DrawTreasureChest(canvas, (int)p.X, (int)p.Y + 8);
        }
        else if (tile.TerrainId == "old-tree")
        {
            var rect = new Rectangle((int)p.X - 80, (int)p.Y - 132, 160, 150);
            if (!assets.TryDraw(canvas, AssetCatalog.AncientOak, rect)) ExplorationArt.DrawAncientOak(canvas, (int)p.X, (int)p.Y + 10);
            canvas.SwitchLayer(canvas.UiScale);
            DrawQuestMarker((int)((p.X + 55) / MapRatio), (int)((p.Y - 151) / MapRatio));
            canvas.SwitchLayer(canvas.UiScale / MapRatio);
        }
        else if (point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase))
        {
            var assetKey = RecruitmentPointArt.GetAssetKey(point.RecruitmentSiteId);
            if (assetKey is not null)
            {
                var bounds = RecruitmentPointArt.Bounds(new Point((int)p.X, (int)p.Y), _compactMap,
                    point.RecruitmentSiteId);
                ContactShadow.Draw(canvas, assets.GetVisibleDestination(assetKey, bounds));
                if (!assets.TryDraw(canvas, assetKey, bounds))
                    DrawRecruitmentFallback(p);
            }
            else DrawRecruitmentFallback(p);
        }
        else DrawRecruitmentFallback(p);
    }

    private void DrawRecruitmentFallback(WorldVector2 p)
    {
        var x = (int)p.X;
        var y = (int)p.Y;
        ContactShadow.Draw(canvas, new Rectangle(x - 22, y - 2, 44, 4));
        canvas.Polygon([new(x - 22, y), new(x - 2, y - 29), new(x + 23, y)], new Color(61, 49, 29));
        canvas.Polygon([new(x - 18, y - 2), new(x - 2, y - 25), new(x + 17, y - 2)], new Color(165, 139, 81));
        canvas.Polygon([new(x - 2, y - 25), new(x + 17, y - 2), new(x + 6, y - 2)], new Color(122, 99, 57));
        canvas.Polygon([new(x - 8, y - 1), new(x - 2, y - 17), new(x + 5, y - 1)], Ink);
        canvas.Line(new(x - 2, y - 30), new(x - 2, y - 24), new Color(92, 64, 34), 2);
    }

    private void DrawHero(WorldVector2 p)
    {
        ContactShadow.Draw(canvas, new Rectangle((int)p.X - 20, (int)p.Y + 5, 40, 4));
        for (var index = 0; index < 32; index++)
        {
            var first = MathF.Tau * index / 32;
            var next = MathF.Tau * (index + 1) / 32;
            canvas.Line(new XnaVector2(p.X + MathF.Cos(first) * 21, p.Y + 19 + MathF.Sin(first) * 8),
                new XnaVector2(p.X + MathF.Cos(next) * 21, p.Y + 19 + MathF.Sin(next) * 8),
                new Color(230, 192, 107) * 0.9f, 2);
        }
        if (!assets.TryDraw(canvas, AssetCatalog.HeroKey(_heroId), _compactMap
                ? new Rectangle((int)p.X - 22, (int)p.Y - 48, 44, 56)
                : new Rectangle((int)p.X - 37, (int)p.Y - 78, 74, 96)))
            FantasyArt.DrawHero(canvas, (int)p.X, (int)p.Y);
    }

    private void DrawQuestMarker(int x, int y)
    {
        canvas.Rect(x - 2, y + 3, 22, 27, Ink * 0.74f);
        canvas.Rect(x - 4, y, 22, 27, new Color(126, 84, 38));
        canvas.Rect(x - 2, y + 2, 18, 22, new Color(237, 196, 99));
        canvas.Frame(x - 4, y, 22, 27, new Color(73, 52, 29), 2);
        canvas.Rect(x + 5, y + 4, 3, 12, new Color(76, 53, 29));
        canvas.Rect(x + 5, y + 19, 3, 3, new Color(76, 53, 29));
    }
}
