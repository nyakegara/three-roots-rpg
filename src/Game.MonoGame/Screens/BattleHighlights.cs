using Game.Core.Combat;
using Game.Core.Combat.Pathfinding;
using Game.Core.Geometry;

namespace Game.MonoGame.Screens;

internal sealed class BattleHighlights
{
    private readonly AStarPathfinder _pathfinder = new();
    private readonly HashSet<HexCoord> _movement = [];
    private readonly HashSet<HexCoord> _attack = [];
    public IReadOnlySet<HexCoord> Movement => _movement;
    public IReadOnlySet<HexCoord> Attack => _attack;

    public void Refresh(BattleInteraction interaction)
    {
        var battle = interaction.Battle;
        _movement.Clear();
        _attack.Clear();
        if (!interaction.IsPlayerTurn || battle.ActiveUnit is not { } active) return;
        if (!battle.HasAttacked(active.Id))
            foreach (var tile in battle.Map.Tiles)
                if (tile.IsPassable && BattleRules.IsWithinAttackRange(active, tile))
                    _attack.Add(tile.Coordinate);
        if (battle.HasMoved(active.Id)) return;
        var occupied = battle.Units.Where(unit => unit.IsAlive && unit.Id != active.Id).Select(unit => unit.Position).ToHashSet();
        foreach (var tile in battle.Map.Tiles)
        {
            if (tile.Coordinate == active.Position || occupied.Contains(tile.Coordinate)) continue;
            var path = _pathfinder.FindPath(battle.Map, active.Position, tile.Coordinate, occupied);
            if (path.IsReachable && path.Cost <= active.Movement) _movement.Add(tile.Coordinate);
        }
    }
}
