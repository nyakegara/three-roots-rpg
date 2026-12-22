using Game.Core.Characters;

namespace Game.Core.Campaigns;

/// <summary>An immutable encounter definition attached to an existing world point.</summary>
public sealed class CampaignEncounter
{
    internal static int EnemyLimit(string? id) => id is "edric-stand" or "last-grove" ? 6 : Army.MaximumStacks;

    public string Id { get; }
    public string PointOfInterestId { get; }
    public string Name { get; }
    public int Seed { get; }
    public IReadOnlyList<EncounterTroop> EnemyArmy { get; }
    public int GoldReward { get; }
    public int ExperienceReward { get; }
    public string? EnemyFactionId { get; }
    public string? BattlefieldId { get; }
    public IReadOnlyList<EncounterTroop> SafetyArmy { get; }
    public bool GoldFromEnemyLosses { get; }

    public long GoldForLosses(long value) => !GoldFromEnemyLosses ? 0 :
        value / 8 * 3 + value % 8 * 3 / 8;

    public CampaignEncounter(string id, string pointOfInterestId, string name, int seed,
        IEnumerable<EncounterTroop> enemyArmy, int goldReward, int experienceReward,
        string? enemyFactionId = null, string? battlefieldId = null,
        IEnumerable<EncounterTroop>? safetyArmy = null, bool goldFromEnemyLosses = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(pointOfInterestId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(enemyArmy);
        ArgumentOutOfRangeException.ThrowIfNegative(goldReward);
        ArgumentOutOfRangeException.ThrowIfNegative(experienceReward);
        var troops = enemyArmy.ToArray();
        if (troops.Length < 1 || troops.Length > EnemyLimit(id) || troops.Any(troop => troop is null))
            throw new ArgumentException($"An encounter must contain between one and {EnemyLimit(id)} enemy stacks.", nameof(enemyArmy));
        var safety = (safetyArmy ?? []).ToArray();
        if (safety.Length > Army.MaximumStacks || safety.Any(troop => troop is null) ||
            safety.Select(troop => troop.UnitTypeId).Distinct(StringComparer.Ordinal).Count() != safety.Length)
            throw new ArgumentException("An encounter safety army must contain at most five unique stacks.", nameof(safetyArmy));
        Id = id;
        PointOfInterestId = pointOfInterestId;
        Name = name;
        Seed = seed;
        EnemyArmy = Array.AsReadOnly(troops);
        GoldReward = goldReward;
        ExperienceReward = experienceReward;
        EnemyFactionId = string.IsNullOrWhiteSpace(enemyFactionId) ? null : enemyFactionId;
        BattlefieldId = string.IsNullOrWhiteSpace(battlefieldId) ? null : battlefieldId;
        SafetyArmy = Array.AsReadOnly(safety);
        GoldFromEnemyLosses = goldFromEnemyLosses;
    }
}

public sealed record EncounterTroop
{
    public string UnitTypeId { get; }
    public int Count { get; }

    public EncounterTroop(string unitTypeId, int count)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitTypeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        UnitTypeId = unitTypeId;
        Count = count;
    }
}
