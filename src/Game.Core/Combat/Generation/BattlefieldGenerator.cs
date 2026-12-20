using Game.Core.Geometry;

namespace Game.Core.Combat.Generation;

/// <summary>Builds a small clearing from a seed, rejecting obstacles that split the field.</summary>
public sealed class BattlefieldGenerator
{
    private const int Columns = 12;
    private const int Rows = 8;

    public GeneratedBattlefield Generate(int seed) => Generate(seed, BattlefieldTerrain.Forest);

    public GeneratedBattlefield Generate(int seed, BattlefieldTerrain terrain)
    {
        if (terrain == BattlefieldTerrain.Mountain) return MountainOutpostBattlefield.Create(seed);
        var random = new Random(seed);
        var coordinates = new List<HexCoord>();
        for (var row = 0; row < Rows; row++)
            for (var column = 0; column < Columns; column++)
                coordinates.Add(Offset(column, row));

        var hills = new List<(HexCoord Center, int Radius)>();
        var hillCount = random.Next(2, 4);
        for (var i = 0; i < hillCount; i++)
            hills.Add((Offset(random.Next(4, 8), random.Next(1, 7)), random.Next(2, 4)));

        var heights = new Dictionary<HexCoord, int>();
        foreach (var coordinate in coordinates)
        {
            var column = coordinate.Q + coordinate.R / 2;
            var height = hills.Max(h => Math.Clamp(h.Radius - coordinate.DistanceTo(h.Center), 0, 2));
            // Distance to either deployment strip gives a gentle slope down to its flat ground.
            var deploymentLimit = Math.Max(0, Math.Min(column - 2, 9 - column));
            var row = coordinate.R;
            height = terrain switch
            {
                BattlefieldTerrain.Flood or BattlefieldTerrain.Crypt => 0,
                BattlefieldTerrain.Pasture => Math.Min(1, height),
                BattlefieldTerrain.Ridge => Math.Max(0, 2 - row / 2),
                BattlefieldTerrain.Citadel => row is 1 or 2 or 5 or 6 ? 1 : 0,
                BattlefieldTerrain.Cemetery => row is 1 or 2 or 5 or 6 && column is >= 4 and <= 7 ? 1 : 0,
                BattlefieldTerrain.Grove => Math.Max(0, 2 - Math.Min(row, 7 - row)),
                _ => height
            };
            heights.Add(coordinate, Math.Min(height, deploymentLimit));
        }

        var candidates = coordinates.Where(c => IsInterior(c)).ToList();
        Shuffle(candidates, random);
        // Leave the road, nave or central avenue clear. Columns 0–2 and 9–11 are deployment strips.
        if (terrain is BattlefieldTerrain.Flood or BattlefieldTerrain.Citadel or BattlefieldTerrain.Cemetery
            or BattlefieldTerrain.Crypt or BattlefieldTerrain.Grove)
            candidates.RemoveAll(c => c.R is 3 or 4);
        if (terrain == BattlefieldTerrain.Crypt)
            candidates = candidates.OrderByDescending(c => c.R is 1 or 6 && c.Q + c.R / 2 is 4 or 7).ToList();
        var blocked = new HashSet<HexCoord>();
        var props = new List<BattlefieldProp>();
        var obstacleCount = terrain switch
        {
            BattlefieldTerrain.Flood or BattlefieldTerrain.Grove => 6,
            BattlefieldTerrain.Crypt or BattlefieldTerrain.Citadel or BattlefieldTerrain.Cemetery => 8,
            _ => random.Next(8, 13)
        };
        foreach (var coordinate in candidates)
        {
            blocked.Add(coordinate);
            if (!IsConnected(coordinates, blocked))
            {
                blocked.Remove(coordinate);
                continue;
            }
            var kind = Obstacle(terrain, props.Count);
            props.Add(new BattlefieldProp(coordinate, kind));
            if (props.Count == obstacleCount)
                break;
        }

        var shrubCount = terrain switch
        {
            BattlefieldTerrain.Crypt or BattlefieldTerrain.Citadel => 0,
            BattlefieldTerrain.Ridge => 0,
            _ => random.Next(4, 8)
        };
        var cover = terrain is BattlefieldTerrain.Flood or BattlefieldTerrain.Bank or BattlefieldTerrain.Coast ? BattlefieldPropKind.Reeds : BattlefieldPropKind.Shrub;
        foreach (var coordinate in candidates.Where(c => !blocked.Contains(c)).Take(shrubCount))
            props.Add(new BattlefieldProp(coordinate, cover));

        var opaque = props.Where(p => p.Kind is BattlefieldPropKind.Rock or BattlefieldPropKind.Pillar or BattlefieldPropKind.Headstone).Select(p => p.Coordinate).ToHashSet();
        var map = new BattleMap(coordinates.Select(c => new BattleTile(c, heights[c],
            isPassable: !blocked.Contains(c), blocksLineOfSight: opaque.Contains(c),
            hasCover: props.Any(prop => prop.Coordinate == c && prop.Kind == cover))));
        return new GeneratedBattlefield(seed, map, props, Offset(2, 5), Offset(9, 5), terrain);
    }

    private static BattlefieldPropKind Obstacle(BattlefieldTerrain terrain, int index) => terrain switch
    {
        BattlefieldTerrain.Dam => index % 2 == 0 ? BattlefieldPropKind.Pillar : BattlefieldPropKind.Crate,
        BattlefieldTerrain.Crypt => index < 4 ? BattlefieldPropKind.Pillar : BattlefieldPropKind.Rubble,
        BattlefieldTerrain.Citadel => index % 2 == 0 ? BattlefieldPropKind.Pillar : BattlefieldPropKind.Crate,
        BattlefieldTerrain.Cemetery => index % 3 == 2 ? BattlefieldPropKind.Rubble : BattlefieldPropKind.Headstone,
        BattlefieldTerrain.Flood => index % 3 == 0 ? BattlefieldPropKind.Rock : BattlefieldPropKind.FallenLog,
        BattlefieldTerrain.Ridge => BattlefieldPropKind.Rock,
        BattlefieldTerrain.Grove => BattlefieldPropKind.FallenLog,
        _ => index % 2 == 0 ? BattlefieldPropKind.Rock : BattlefieldPropKind.FallenLog
    };

    private static HexCoord Offset(int column, int row) => new(column - row / 2, row);

    private static bool IsInterior(HexCoord coordinate)
    {
        var column = coordinate.Q + coordinate.R / 2;
        return column > 2 && column < 9;
    }

    private static void Shuffle(List<HexCoord> coordinates, Random random)
    {
        for (var i = coordinates.Count - 1; i > 0; i--)
        {
            var other = random.Next(i + 1);
            (coordinates[i], coordinates[other]) = (coordinates[other], coordinates[i]);
        }
    }

    private static bool IsConnected(List<HexCoord> coordinates, HashSet<HexCoord> blocked)
    {
        var passable = coordinates.Where(c => !blocked.Contains(c)).ToHashSet();
        var visited = new HashSet<HexCoord> { coordinates[0] };
        var queue = new Queue<HexCoord>();
        queue.Enqueue(coordinates[0]);
        while (queue.TryDequeue(out var current))
            foreach (var neighbor in current.GetNeighbors())
                if (passable.Contains(neighbor) && visited.Add(neighbor))
                    queue.Enqueue(neighbor);
        return visited.Count == passable.Count;
    }
}
