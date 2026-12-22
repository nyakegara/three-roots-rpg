using Game.Core.Geometry;

namespace Game.Core.Combat;

/// <summary>A living troop stack with shared damage and a creature count.</summary>
public sealed class BattleUnit
{
    private int _remainingHitPoints;
    private int _temporaryHitPoints;

    public string Id { get; }
    public string UnitTypeId { get; }
    public BattleSide Side { get; private set; }
    public BattleSide OriginalSide { get; }
    public HexCoord Position { get; private set; }
    public int Height { get; private set; }
    public int Count => RemainingHitPoints == 0 ? 0 : (int)(((long)RemainingHitPoints + HitPointsPerCreature - 1) / HitPointsPerCreature);
    public int PermanentCount => _remainingHitPoints == 0 ? 0 :
        (int)(((long)_remainingHitPoints + HitPointsPerCreature - 1) / HitPointsPerCreature);
    public int HitPointsPerCreature { get; }
    public int OriginalCountAtBattleStart { get; }
    public int ConvertedAwayCount { get; private set; }
    public int MaximumHitPointsAtBattleStart { get; }
    public int RemainingHitPoints => checked(_remainingHitPoints + _temporaryHitPoints);
    public int CurrentCreatureHitPoints => RemainingHitPoints == 0 ? 0 : (RemainingHitPoints - 1) % HitPointsPerCreature + 1;
    public int DamagePerCreature { get; }
    public int Speed { get; }
    private readonly int _movement;
    public int Movement => _movement + (MomentumActive ? 3 : 0);
    public bool MomentumActive { get; private set; }
    public bool MomentumPending { get; internal set; }
    public bool Stunned { get; internal set; }
    public int BurnTurns { get; private set; }
    public int BurnDamage { get; private set; }

    internal void Ignite(int damage)
    {
        BurnDamage = damage;
        BurnTurns = 3;
    }

    internal bool BeginTurn()
    {
        MomentumActive = MomentumPending;
        MomentumPending = false;
        if (BurnTurns > 0)
        {
            ApplyDamage(BurnDamage);
            if (--BurnTurns == 0) BurnDamage = 0;
        }
        var skip = Stunned;
        Stunned = false;
        return IsAlive && !skip;
    }
    public int Range { get; }
    public bool IsRanged { get; }
    public bool IsHero { get; }
    public UnitAbility Ability { get; }
    public AttackMode AttackMode { get; private set; } = AttackMode.Hammer;
    public bool IsAlive => _remainingHitPoints > 0 || _temporaryHitPoints > 0;

    public BattleUnit(string id, BattleSide side, HexCoord position, int count,
        int hitPointsPerCreature, int damagePerCreature, int speed, int movement, int range,
        bool isRanged, bool isHero = false, int height = 0, UnitAbility ability = UnitAbility.None,
        string? unitTypeId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        unitTypeId ??= id;
        ArgumentException.ThrowIfNullOrWhiteSpace(unitTypeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hitPointsPerCreature);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(damagePerCreature);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(speed);
        ArgumentOutOfRangeException.ThrowIfNegative(movement);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(range);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Id = id;
        UnitTypeId = unitTypeId;
        Side = side;
        OriginalSide = side;
        Position = position;
        Height = height;
        HitPointsPerCreature = hitPointsPerCreature;
        OriginalCountAtBattleStart = count;
        _remainingHitPoints = checked(count * hitPointsPerCreature);
        MaximumHitPointsAtBattleStart = _remainingHitPoints;
        DamagePerCreature = damagePerCreature;
        Speed = speed;
        _movement = movement;
        Range = range;
        IsRanged = isRanged;
        IsHero = isHero;
        Ability = ability;
    }

    internal long TotalDamage => (long)Count * DamagePerCreature;

    internal void SetAttackMode(AttackMode mode) => AttackMode = mode;

    internal BattleUnit PreviewAt(BattleTile tile)
    {
        var preview = (BattleUnit)MemberwiseClone();
        preview.MoveTo(tile);
        return preview;
    }

    internal void MoveTo(BattleTile tile)
    {
        Position = tile.Coordinate;
        Height = tile.Height;
    }

    private int? _returnRound;

    internal void RestoreAllegiance(int round)
    {
        if (_returnRound is not int due || round < due) return;
        Side = OriginalSide;
        ConvertedAwayCount = 0;
        _returnRound = null;
    }

    internal void ConvertTo(BattleSide side, int? returnRound = null)
    {
        if (side == Side) return;
        ConvertedAwayCount = side == OriginalSide ? 0 : Count;
        _returnRound = side == OriginalSide ? null : returnRound;
        Side = side;
    }

    internal void ApplyDamage(long damage)
    {
        if (damage <= 0 || !IsAlive)
        {
            return;
        }

        var temporaryDamage = Math.Min((long)_temporaryHitPoints, damage);
        _temporaryHitPoints -= (int)temporaryDamage;
        damage -= temporaryDamage;
        _remainingHitPoints = (int)Math.Max(0L, _remainingHitPoints - damage);
    }

    internal int Heal(int hitPoints)
    {
        if (hitPoints <= 0 || !IsAlive)
        {
            return 0;
        }

        var restored = (int)Math.Min(hitPoints,
            Math.Max(0L, (long)MaximumHitPointsAtBattleStart - _remainingHitPoints - _temporaryHitPoints));
        _remainingHitPoints += restored;
        return restored;
    }

    internal bool RestoreTemporaryTroops(int count)
    {
        if (!IsAlive || count <= 0 || (long)_remainingHitPoints + _temporaryHitPoints +
                (long)count * HitPointsPerCreature > int.MaxValue)
            return false;
        _temporaryHitPoints = checked(_temporaryHitPoints + count * HitPointsPerCreature);
        return true;
    }
}
