using Game.Core.Geometry;

namespace Game.MonoGame.Rendering;

/// <summary>Lets a highlighted empty ground cell remain clickable under oversized unit art.</summary>
internal static class BattleCellClickResolution
{
    public static HexCoord? Resolve(HexCoord? spriteHit, HexCoord? groundHit,
        IReadOnlySet<HexCoord> reachable, bool groundOccupied)
    {
        ArgumentNullException.ThrowIfNull(reachable);
        return groundHit is { } ground && reachable.Contains(ground) && !groundOccupied
            ? ground
            : spriteHit;
    }
}
