using Game.Core.Geometry;

namespace Game.Core.Combat.Generation;

/// <summary>A generated field owns its terrain and a read-only snapshot of its scenery.</summary>
public sealed class GeneratedBattlefield
{
    public int Seed { get; }
    public BattlefieldTerrain Terrain { get; }
    public bool IsMountainOutpost => Terrain == BattlefieldTerrain.Mountain;
    public BattleMap Map { get; }
    public IReadOnlyList<BattlefieldProp> Props { get; }
    public HexCoord PlayerStart { get; }
    public HexCoord EnemyStart { get; }

    internal GeneratedBattlefield(int seed, BattleMap map, IEnumerable<BattlefieldProp> props,
        HexCoord playerStart, HexCoord enemyStart, BattlefieldTerrain terrain = BattlefieldTerrain.Forest)
    {
        Seed = seed;
        Terrain = terrain;
        Map = map;
        Props = Array.AsReadOnly(props.ToArray());
        PlayerStart = playerStart;
        EnemyStart = enemyStart;
    }
}
