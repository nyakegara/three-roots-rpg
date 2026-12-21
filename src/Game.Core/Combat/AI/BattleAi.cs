using Game.Core.Combat.Pathfinding;
using Game.Core.Geometry;

namespace Game.Core.Combat.AI;

/// <summary>Deterministic tactical opponent: attack when possible, otherwise approach the nearest enemy.</summary>
public sealed class BattleAi
{
    private readonly AStarPathfinder _pathfinder = new();

    /// <summary>Исполняет одну команду активного отряда. Новый раунд запускает вызывающий код.</summary>
    public BattleAction Step(Battle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        if (battle.IsFinished || battle.ActiveUnit is not { } unit) return BattleAction.End();

        var action = ChooseAction(battle, unit.Id);
        var applied = action.Type switch
        {
            BattleActionType.Move when action.Destination is { } cell => battle.Move(unit.Id, cell),
            BattleActionType.Attack when action.TargetId is { } enemy => battle.Attack(unit.Id, enemy),
            BattleActionType.Heal when action.TargetId is { } ally => battle.TryHeal(unit.Id, ally),
            _ => false
        };
        if (applied) return action;

        battle.EndActivation();
        return BattleAction.End();
    }

    public BattleAction ChooseAction(Battle battle, string unitId)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        var unit = battle.Units.FirstOrDefault(candidate => candidate.Id == unitId && candidate.IsAlive);
        if (unit is null || battle.ActiveUnit?.Id != unitId)
        {
            return BattleAction.End();
        }

        if (!battle.HasAttacked(unitId))
        {
            var action = ChooseHealOrAttack(battle, unit);
            if (action is not null) return action;
        }

        // A successful shot already proves the firing position is usable.
        if (unit.IsRanged && battle.HasAttacked(unitId)) return BattleAction.End();
        if (battle.HasMoved(unitId) || unit.Movement == 0) return BattleAction.End();
        return ChooseMovement(battle, unit);
    }

    private static BattleAction? ChooseHealOrAttack(Battle battle, BattleUnit unit)
    {
        if (unit.Ability == UnitAbility.HealAlly)
        {
            // Spending an attack to restore a scratch is worse than attacking. Reserve
            // healing for a substantial wound, including a lost 8-HP Utburd.
            var heal = BattleRules.GetHealingAmount(unit);
            var wounded = battle.Units.Where(ally => ally.IsAlive && ally.Side == unit.Side &&
                              ally.Id != unit.Id && ally.MaximumHitPointsAtBattleStart - ally.RemainingHitPoints >=
                              Math.Max(3, heal - 3))
                .OrderByDescending(ally => Math.Min(heal, ally.MaximumHitPointsAtBattleStart - ally.RemainingHitPoints))
                .ThenBy(ally => ally.Id, StringComparer.Ordinal).FirstOrDefault();
            if (wounded is not null) return BattleAction.Heal(wounded.Id);
        }
        var target = battle.GetEnemies(unit.Side)
            .Where(enemy => BattleRules.CanAttack(unit, enemy, battle.Map))
            .OrderBy(enemy => unit.Ability == UnitAbility.Hunter && IsRangedThreat(enemy, unit.Position) ? 0 : 1)
            .ThenBy(enemy => enemy.Count)
            .ThenBy(enemy => enemy.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        return target is null ? null : BattleAction.Attack(target.Id);
    }

    private BattleAction ChooseMovement(Battle battle, BattleUnit unit)
    {
        var enemies = battle.GetEnemies(unit.Side);
        if (enemies.Count == 0)
        {
            return BattleAction.End();
        }

        var occupied = battle.Units.Where(other => other.IsAlive && other.Id != unit.Id)
            .Select(other => other.Position).ToHashSet();
        // Follow a real route to an enemy, even if its first step stays equally far
        // away or goes backwards around a wall. Straight distance alone can stall.
        var approach = battle.Map.Tiles.Where(tile => tile.IsPassable && !occupied.Contains(tile.Coordinate) &&
                enemies.Any(enemy => tile.Coordinate.DistanceTo(enemy.Position) == 1))
            .Select(tile => (Path: _pathfinder.FindPath(battle.Map, unit.Position, tile.Coordinate, occupied),
                RangedTarget: enemies.Any(enemy => IsRangedThreat(enemy, tile.Coordinate) &&
                    tile.Coordinate.DistanceTo(enemy.Position) == 1)))
            .Where(candidate => candidate.Path.IsReachable)
            .OrderBy(candidate => unit.Ability == UnitAbility.Hunter && candidate.RangedTarget ? 0 : 1)
            .ThenBy(candidate => candidate.Path.Cost)
            .ThenBy(candidate => candidate.Path.Coordinates[^1].Q)
            .ThenBy(candidate => candidate.Path.Coordinates[^1].R)
            .FirstOrDefault();
        if (approach.Path is { Cost: > 0 })
        {
            var steps = Math.Min(unit.Movement, approach.Path.Cost);
            if (unit.IsRanged)
            {
                int Distance(HexCoord p) => enemies.Min(e => e.Position.DistanceTo(p));
                var front = battle.Units.Where(a => a.IsAlive && a.Side == unit.Side && !a.IsRanged && a.Movement > 0)
                    .Select(a => Distance(a.Position)).DefaultIfEmpty(0).Min();
                if (front > 0 && Distance(approach.Path.Coordinates[steps]) <= front)
                {
                    if (battle.HasAttacked(unit.Id)) return BattleAction.End();
                    for (int i = 1; i <= steps; i++)
                    {
                        var cell = approach.Path.Coordinates[i];
                        if (Distance(cell) < front && Distance(unit.Position) >= front)
                            return i == 1 ? BattleAction.End() : BattleAction.MoveTo(approach.Path.Coordinates[i - 1]);
                        var preview = unit.PreviewAt(battle.Map.Tiles.First(t => t.Coordinate == cell));
                        if (enemies.Any(e => BattleRules.CanAttack(preview, e, battle.Map)))
                            return BattleAction.MoveTo(cell);
                    }
                }
            }
            return BattleAction.MoveTo(approach.Path.Coordinates[steps]);
        }
        if (approach.Path is not null || !(unit.IsRanged || unit.Ability == UnitAbility.RadiantModes))
            return BattleAction.End();

        return ApproachIsolatedEnemy(battle, unit, enemies, occupied);
    }

    private BattleAction ApproachIsolatedEnemy(Battle battle, BattleUnit unit,
        IReadOnlyList<BattleUnit> enemies, HashSet<HexCoord> occupied)
    {
        // A shooter may still approach an isolated enemy without a walking route
        // to its neighbors. Keep the existing distance-based fallback in that case.
        var candidates = new List<(HexCoord Coordinate, int PathCost, int Distance)>
        {
            (unit.Position, 0, enemies.Min(enemy => unit.Position.DistanceTo(enemy.Position)))
        };

        foreach (var tile in battle.Map.Tiles.OrderBy(tile => tile.Coordinate.Q).ThenBy(tile => tile.Coordinate.R))
        {
            if (tile.Coordinate == unit.Position || occupied.Contains(tile.Coordinate))
            {
                continue;
            }

            var path = _pathfinder.FindPath(battle.Map, unit.Position, tile.Coordinate, occupied);
            if (path.IsReachable && path.Cost <= unit.Movement)
            {
                candidates.Add((tile.Coordinate, path.Cost,
                    enemies.Min(enemy => tile.Coordinate.DistanceTo(enemy.Position))));
            }
        }

        var best = candidates.OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.PathCost)
            .ThenBy(candidate => candidate.Coordinate.Q)
            .ThenBy(candidate => candidate.Coordinate.R)
            .First();
        return best.Coordinate == unit.Position ? BattleAction.End() : BattleAction.MoveTo(best.Coordinate);
    }

    private static bool IsRangedThreat(BattleUnit unit, HexCoord target) =>
        BattleRules.IsRangedAttack(unit, target);
}
