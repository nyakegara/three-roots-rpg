using Game.Core.Geometry;

namespace Game.Core.Combat;

/// <summary>Terrain on the tactical field; unit occupancy is tracked separately.</summary>
public sealed class BattleTile
{
    public HexCoord Coordinate { get; }
    public int Height { get; }
    public bool IsPassable { get; }
    public bool HasCover { get; }
    public bool BlocksLineOfSight { get; }

    public BattleTile(HexCoord coordinate, int height = 0, bool isPassable = true,
        bool? blocksLineOfSight = null, bool hasCover = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Coordinate = coordinate;
        Height = height;
        HasCover = hasCover;
        IsPassable = isPassable;
        // Ordinary walls block both; a low obstacle may explicitly allow shots over it.
        BlocksLineOfSight = blocksLineOfSight ?? !isPassable;
    }
}
