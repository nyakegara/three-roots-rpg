using Game.Core.Combat.Pathfinding;
using Game.Core.Geometry;

namespace Game.Core.Combat;

/// <summary>Owns the state and validates all commands in a tactical battle.</summary>
public sealed class Battle
{
    private readonly Guid _battleId = Guid.NewGuid();
    private readonly Dictionary<string, BattleUnit> _units;
    private readonly Random _random;
    private readonly AStarPathfinder _pathfinder = new();
    private readonly Dictionary<string, bool> _hasMoved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _hasAttacked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedHeroAbilities = new(StringComparer.Ordinal);
    private List<BattleUnit> _initiative = [];
    private int _activationIndex = -1;
    private HashSet<HexCoord> _pendingDamageReductionCells = [];
    private HashSet<HexCoord> _activeDamageReductionCells = [];
    private int _pendingDamageReductionPercent;
    private int _activeDamageReductionPercent;
    private int _pendingDamageReductionRound = -1;

    public BattleMap Map { get; }
    public IReadOnlyCollection<BattleUnit> Units => _units.Values;
    public int Round { get; private set; }
    /// <summary>Living stacks still to act this round, beginning with the active stack.</summary>
    public IReadOnlyList<BattleUnit> RemainingInitiative => IsFinished || _activationIndex < 0
        ? [] : _initiative.Skip(_activationIndex).Where(unit => unit.IsAlive).ToArray();
    public BattleUnit? ActiveUnit
    {
        get
        {
            if (IsFinished)
            {
                return null;
            }

            while (_activationIndex >= 0 && _activationIndex < _initiative.Count &&
                   !_initiative[_activationIndex].IsAlive)
            {
                _activationIndex++;
            }

            return _activationIndex >= 0 && _activationIndex < _initiative.Count
                ? _initiative[_activationIndex]
                : null;
        }
    }
    public event Action<Battle>? RoundStarted;
    public IReadOnlySet<HexCoord> PendingRoots { get; private set; } = new HashSet<HexCoord>();
    public IReadOnlySet<HexCoord> ActiveRoots { get; private set; } = new HashSet<HexCoord>();
    public const int VolleyDamage = 50;
    public HexCoord? VolleyTarget { get; private set; }
    public HexCoord? VolleyImpact { get; private set; }
    public string? VolleyVictimId { get; private set; }

    internal void MarkRoots(IEnumerable<HexCoord> area) => PendingRoots = area.ToHashSet();

    public IEnumerable<HexCoord> VolleyArea(HexCoord center) =>
        center.GetNeighbors().Prepend(center).Where(c => Map.GetTile(c) != null);

    internal void MarkVolley(HexCoord tile) => VolleyTarget = tile;

    private void ResolveVolley()
    {
        VolleyImpact = VolleyTarget;
        VolleyTarget = null;
        VolleyVictimId = null;
        if (VolleyImpact is not { } tile) return;
        foreach (var cell in VolleyArea(tile))
        {
            var victim = _units.Values.FirstOrDefault(u => u.IsAlive && u.Position == cell && u.Side == BattleSide.Player);
            if (victim == null) continue;
            VolleyVictimId ??= victim.Id;
            victim.ApplyDamage(VolleyDamage);
        }
    }

    public IReadOnlySet<HexCoord> MarkedDamageReductionCells => _activeDamageReductionCells
        .Concat(_pendingDamageReductionCells).ToHashSet();
    public IReadOnlySet<HexCoord> ActiveDamageReductionCells => _activeDamageReductionCells.ToHashSet();
    public IReadOnlySet<HexCoord> PendingDamageReductionCells => _pendingDamageReductionCells.ToHashSet();
    public bool IsFinished => _units.Values.Where(unit => unit.IsAlive).Select(unit => unit.Side).Distinct().Count() <= 1;
    public BattleSide? Winner => IsFinished ? _units.Values.FirstOrDefault(unit => unit.IsAlive)?.Side : null;

    public BattleOutcome GetOutcome()
    {
        if (!IsFinished)
        {
            throw new InvalidOperationException("A battle outcome is available only after the battle ends.");
        }

        var survivors = _units.Values
            .Where(unit => unit.IsAlive && unit.OriginalSide == BattleSide.Player && unit.PermanentCount > 0)
            .GroupBy(unit => unit.UnitTypeId, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new BattleStackSurvivor(group.Key, checked((int)group.Sum(unit => (long)unit.PermanentCount))));
        return new BattleOutcome(_battleId, survivors);
    }

    public IReadOnlyList<BattleStackSurvivor> GetSurvivingOriginalStacks(BattleSide side)
    {
        if (!IsFinished)
            throw new InvalidOperationException("Surviving stacks are available only after the battle ends.");
        return Array.AsReadOnly(_units.Values
            .Where(unit => unit.IsAlive && unit.OriginalSide == side && unit.UnitTypeId is not null &&
                           (side != BattleSide.Player || unit.PermanentCount > 0))
            .GroupBy(unit => unit.UnitTypeId!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new BattleStackSurvivor(group.Key, checked((int)group.Sum(unit => (long)
                (side == BattleSide.Player ? unit.PermanentCount : unit.Count)))))
            .ToArray());
    }

    public IReadOnlyList<BattleStackLoss> GetDefeatedOriginalStacks(BattleSide side)
    {
        if (!IsFinished)
            throw new InvalidOperationException("Defeated stacks are available only after the battle ends.");
        return Array.AsReadOnly(_units.Values
            .Where(unit => unit.OriginalSide == side && unit.UnitTypeId is not null)
            .GroupBy(unit => unit.UnitTypeId!, StringComparer.Ordinal)
            .Select(group =>
            {
                var started = group.Sum(unit => (long)unit.OriginalCountAtBattleStart);
                var survivingOriginalSide = group.Where(unit => unit.IsAlive && unit.Side == side)
                    .Sum(unit => (long)(side == BattleSide.Player ? unit.PermanentCount : unit.Count));
                var convertedAway = group.Sum(unit => (long)unit.ConvertedAwayCount);
                var losses = (int)Math.Clamp(started - survivingOriginalSide - convertedAway, 0, int.MaxValue);
                return (group.Key, Count: losses);
            })
            .Where(stack => stack.Count > 0)
            .OrderBy(stack => stack.Key, StringComparer.Ordinal)
            .Select(stack => new BattleStackLoss(stack.Key, stack.Count))
            .ToArray());
    }

    public Battle(BattleMap map, IEnumerable<BattleUnit> units, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(units);
        Map = map;
        _random = random ?? Random.Shared;
        var list = units.ToList();
        if (list.Any(unit => unit is null))
        {
            throw new ArgumentException("A battle cannot contain null units.", nameof(units));
        }

        _units = new Dictionary<string, BattleUnit>(StringComparer.Ordinal);
        foreach (var unit in list)
        {
            if (!_units.TryAdd(unit.Id, unit))
            {
                throw new ArgumentException($"Duplicate unit id '{unit.Id}'.", nameof(units));
            }

            var tile = map.GetTile(unit.Position);
            if (tile is null || !tile.IsPassable)
            {
                throw new ArgumentException($"Unit '{unit.Id}' must start on a passable battle cell.", nameof(units));
            }

            unit.MoveTo(tile);
        }

        if (_units.Values.Select(unit => unit.Side).Distinct().Count() != 2)
        {
            throw new ArgumentException("A battle requires units from both sides.", nameof(units));
        }

        if (_units.Values.Where(unit => unit.IsAlive).Select(unit => unit.Position).Distinct().Count() !=
            _units.Values.Count(unit => unit.IsAlive))
        {
            throw new ArgumentException("Living units cannot occupy the same cell.", nameof(units));
        }
    }

    public void StartRound()
    {
        if (ActiveUnit is not null)
        {
            return;
        }

        if (IsFinished)
        {
            _initiative = [];
            _activationIndex = -1;
            return;
        }

        Round++;
        foreach (var unit in _units.Values) unit.RestoreAllegiance(Round);
        if (IsFinished)
        {
            _initiative = [];
            _activationIndex = -1;
            return;
        }
        ResolveVolley();
        if (_pendingDamageReductionRound == Round)
        {
            _activeDamageReductionCells = _pendingDamageReductionCells;
            _activeDamageReductionPercent = _pendingDamageReductionPercent;
            _pendingDamageReductionCells = [];
            _pendingDamageReductionPercent = 0;
            _pendingDamageReductionRound = -1;
        }
        else
        {
            _activeDamageReductionCells = [];
            _activeDamageReductionPercent = 0;
        }
        _initiative = _units.Values.Where(unit => unit.IsAlive)
            .OrderByDescending(unit => unit.Speed)
            .ThenBy(unit => unit.Id, StringComparer.Ordinal)
            .ToList();
        _activationIndex = _initiative.Count > 0 ? 0 : -1;
        _hasMoved.Clear();
        ActiveRoots = PendingRoots;
        PendingRoots = new HashSet<HexCoord>();
        foreach (var unit in _units.Values)
            if (unit.IsAlive && unit.Side == BattleSide.Player && ActiveRoots.Contains(unit.Position))
                _hasMoved[unit.Id] = true;
        _hasAttacked.Clear();
        _usedHeroAbilities.Clear();
        BeginNextTurn();
        RoundStarted?.Invoke(this);
    }

    public void MarkDamageReductionForNextRound(IEnumerable<HexCoord> cells, int reductionPercent)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (reductionPercent is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(reductionPercent));
        var area = cells.Distinct().Where(cell => Map.GetTile(cell) is not null).ToHashSet();
        if (area.Count == 0) return;
        _pendingDamageReductionCells = area;
        _pendingDamageReductionPercent = reductionPercent;
        _pendingDamageReductionRound = checked(Round + 1);
    }

    public bool TryRestoreTemporaryTroops(string unitId, int count)
    {
        if (IsFinished || ActiveUnit?.Side != BattleSide.Player ||
            !_units.TryGetValue(unitId, out var unit) || !unit.IsAlive ||
            unit.OriginalSide != BattleSide.Player || unit.Side != BattleSide.Player)
            return false;
        return unit.RestoreTemporaryTroops(count);
    }

    public bool Move(string unitId, HexCoord destination)
    {
        if (IsFinished)
        {
            return false;
        }

        var unit = GetActiveUnit(unitId);
        if (unit is null || _hasMoved.GetValueOrDefault(unitId) || destination == unit.Position)
        {
            return false;
        }

        var path = _pathfinder.FindPath(Map, unit.Position, destination, GetOccupiedCells(unit));
        if (!path.IsReachable || path.Cost > unit.Movement)
        {
            return false;
        }

        unit.MoveTo(Map.GetTile(destination)!);
        _hasMoved[unitId] = true;
        return true;
    }

    public bool Attack(string unitId, string targetId)
    {
        if (IsFinished)
        {
            return false;
        }

        var attacker = GetActiveUnit(unitId);
        if (attacker is null || _hasAttacked.GetValueOrDefault(unitId) ||
            !_units.TryGetValue(targetId, out var target) || !BattleRules.CanAttack(attacker, target, Map))
        {
            return false;
        }

        if (attacker.Ability == UnitAbility.SacrificePulse)
        {
            if (!GetEnemies(attacker.Side).Any(enemy => enemy.Id == targetId &&
                    attacker.Position.DistanceTo(enemy.Position) <= 4)) return false;
            ResolveSacrificePulse(attacker);
        }
        else
        {
            if (attacker.Ability == UnitAbility.RadiantModes)
                attacker.SetAttackMode(BattleRules.GetEffectiveAttackMode(attacker, target.Position));
            var dodged = !ApplyAttackDamage(attacker, target);
            if (!dodged && attacker.Ability == UnitAbility.ConvertOnHit && target.IsAlive && _random.Next(8) == 0)
                target.ConvertTo(attacker.Side, Round + 3);
        }

        _hasAttacked[unitId] = true;
        return true;
    }

    /// <summary>Activates a sacrifice pulse directly, without choosing an enemy as its target.</summary>
    public bool Attack(string unitId)
    {
        if (IsFinished || _hasAttacked.GetValueOrDefault(unitId) ||
            GetActiveUnit(unitId) is not { Ability: UnitAbility.SacrificePulse } attacker ||
            !GetEnemies(attacker.Side).Any(enemy => attacker.Position.DistanceTo(enemy.Position) <= 4))
            return false;

        ResolveSacrificePulse(attacker);
        _hasAttacked[unitId] = true;
        return true;
    }

    private void ResolveSacrificePulse(BattleUnit attacker)
    {
        // One activation strikes every enemy in the pulse radius. The cost is
        // based on current stack health before damage and can kill the caster.
        var cost = Math.Max(1, (attacker.RemainingHitPoints + 9) / 10);
        foreach (var enemy in GetEnemies(attacker.Side)
                     .Where(enemy => attacker.Position.DistanceTo(enemy.Position) <= 4))
            ApplyAttackDamage(attacker, enemy);
        attacker.ApplyDamage(cost);
    }

    public bool TrySetAttackMode(string unitId, AttackMode mode)
    {
        // Radiant attacks are selected automatically from target distance.
        return false;
    }

    public bool TryHeal(string healerId, string targetId)
    {
        if (IsFinished)
        {
            return false;
        }

        var healer = GetActiveUnit(healerId);
        if (healer is null || healer.Ability != UnitAbility.HealAlly ||
            _hasAttacked.GetValueOrDefault(healerId) ||
            !_units.TryGetValue(targetId, out var target) ||
            ReferenceEquals(healer, target) || target.Side != healer.Side ||
            !target.IsAlive || target.RemainingHitPoints == target.MaximumHitPointsAtBattleStart)
        {
            return false;
        }

        target.Heal(BattleRules.GetHealingAmount(healer));
        _hasAttacked[healerId] = true;
        return true;
    }

    public bool TryUseHeroAbility(string unitId)
    {
        if (Round == 0 || IsFinished || !_units.TryGetValue(unitId, out var hero) || !hero.IsHero || !hero.IsAlive ||
            _usedHeroAbilities.Contains(unitId))
        {
            return false;
        }

        _usedHeroAbilities.Add(unitId);
        return true;
    }

    public void EndActivation()
    {
        if (ActiveUnit is null)
        {
            return;
        }

        _activationIndex++;
        BeginNextTurn();
    }

    private void BeginNextTurn()
    {
        while (!IsFinished && _activationIndex >= 0 && _activationIndex < _initiative.Count)
        {
            var next = _initiative[_activationIndex];
            if (next.IsAlive && next.BeginTurn()) return;
            _activationIndex++;
        }
    }

    public IReadOnlyList<BattleUnit> GetEnemies(BattleSide side) => _units.Values
        .Where(unit => unit.IsAlive && unit.Side != side)
        .OrderBy(unit => unit.Id, StringComparer.Ordinal)
        .ToArray();

    public bool HasMoved(string unitId) => _hasMoved.GetValueOrDefault(unitId);
    public bool HasAttacked(string unitId) => _hasAttacked.GetValueOrDefault(unitId);

    /// <summary>Returns the damage an attack would deal with the battle's current defensive effects.</summary>
    public long GetPredictedAttackDamage(BattleUnit attacker, BattleUnit target)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);

        var damage = BattleRules.GetAttackDamage(attacker, target);
        if (target.OriginalSide == BattleSide.Enemy && target.Side == BattleSide.Enemy &&
            _activeDamageReductionPercent > 0 && _activeDamageReductionCells.Contains(target.Position))
            damage = ApplyDamageReduction(damage, _activeDamageReductionPercent);
        return damage;
    }

    private bool ApplyAttackDamage(BattleUnit attacker, BattleUnit target)
    {
        if (target.Ability == UnitAbility.Hunter && _random.Next(10) == 0)
            return false;
        int before = target.RemainingHitPoints;
        target.ApplyDamage(GetPredictedAttackDamage(attacker, target));
        switch (attacker.Ability)
        {
            case UnitAbility.Stun when target.IsAlive && _random.Next(6) == 0:
                target.Stunned = true;
                break;
            case UnitAbility.Burn when target.IsAlive:
                target.Ignite((int)Math.Min(int.MaxValue, (attacker.TotalDamage + 9) / 10));
                break;
            case UnitAbility.Vampirism:
                attacker.Heal((int)((before - target.RemainingHitPoints + 4L) / 5));
                break;
            case UnitAbility.Momentum when !target.IsAlive:
                attacker.MomentumPending = true;
                break;
        }
        return true;
    }

    private static long ApplyDamageReduction(long damage, int reductionPercent) =>
        Math.Max(1L, checked((damage * (100 - reductionPercent) + 99) / 100));

    private BattleUnit? GetActiveUnit(string unitId) =>
        ActiveUnit is { IsAlive: true } active && string.Equals(active.Id, unitId, StringComparison.Ordinal)
            ? active
            : null;

    private IReadOnlySet<HexCoord> GetOccupiedCells(BattleUnit except) => _units.Values
        .Where(unit => unit.IsAlive && !ReferenceEquals(unit, except))
        .Select(unit => unit.Position)
        .ToHashSet();
}
