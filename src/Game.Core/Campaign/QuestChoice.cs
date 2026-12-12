namespace Game.Core.Campaigns;

public sealed class QuestChoice
{
    public string Id { get; }
    public string Description { get; }
    public int GoldChange { get; }
    public int ReputationChange { get; }
    public string? FactionId { get; }
    public IReadOnlyList<EncounterTroop> ReplacementArmy { get; }

    public QuestChoice(string id, string description, int goldChange, int reputationChange,
        string? factionId = null, IEnumerable<EncounterTroop>? replacementArmy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var army = (replacementArmy ?? []).ToArray();
        if (army.Any(troop => troop is null) || army.Select(troop => troop.UnitTypeId)
                .Distinct(StringComparer.Ordinal).Count() != army.Length ||
            army.Length > Game.Core.Characters.Army.MaximumStacks)
            throw new ArgumentException("A replacement army must contain up to five unique unit types.", nameof(replacementArmy));
        if (string.IsNullOrWhiteSpace(factionId) && army.Length > 0)
            throw new ArgumentException("A replacement army requires a resulting faction.", nameof(factionId));
        if (!string.IsNullOrWhiteSpace(factionId) && army.Length == 0)
            throw new ArgumentException("A faction change requires a non-empty replacement army.", nameof(replacementArmy));
        Id = id;
        Description = description;
        GoldChange = goldChange;
        ReputationChange = reputationChange;
        FactionId = string.IsNullOrWhiteSpace(factionId) ? null : factionId;
        ReplacementArmy = Array.AsReadOnly(army);
    }
}
