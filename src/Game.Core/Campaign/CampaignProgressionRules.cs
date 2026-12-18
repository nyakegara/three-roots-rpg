namespace Game.Core.Campaigns;

/// <summary>Conditions attached to a campaign action. Empty conditions allow it immediately.</summary>
public sealed record CampaignAccessRequirement(
    IReadOnlyList<string> RequiredEncounterIds,
    string? QuestId = null,
    string? ChoiceId = null,
    IReadOnlyList<string>? RequiredUnlockIds = null);

/// <summary>Content-defined progression; completed encounters are the source of truth for unlocks.</summary>
public sealed class CampaignProgressionRules
{
    public IReadOnlyDictionary<string, CampaignAccessRequirement> EncounterRequirements { get; }
    public IReadOnlyDictionary<string, CampaignAccessRequirement> RecruitmentRequirements { get; }
    public IReadOnlyDictionary<string, CampaignAccessRequirement> QuestRequirements { get; }
    public IReadOnlyDictionary<string, CampaignAccessRequirement> ChoiceUnlockRequirements { get; }
    public IReadOnlyDictionary<string, CampaignAccessRequirement> UnlockRevocationRequirements { get; }
    public IReadOnlyDictionary<string, string> UnlockEncounterIds { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> UnlockEncounterOptions { get; }
    public IReadOnlyDictionary<string, int> EncounterReputationRewards { get; }
    public string? VictoryEncounterId { get; }
    public IReadOnlySet<string> VictoryEncounterIds { get; }
    public string? VictoryQuestId { get; }
    public bool DefeatOnArmyWipe { get; }

    public CampaignProgressionRules(
        IReadOnlyDictionary<string, CampaignAccessRequirement>? encounterRequirements = null,
        IReadOnlyDictionary<string, CampaignAccessRequirement>? recruitmentRequirements = null,
        IReadOnlyDictionary<string, string>? unlockEncounterIds = null,
        IReadOnlyDictionary<string, int>? encounterReputationRewards = null,
        string? victoryEncounterId = null,
        bool defeatOnArmyWipe = false,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? unlockEncounterOptions = null,
        IReadOnlyDictionary<string, CampaignAccessRequirement>? questRequirements = null,
        IReadOnlyDictionary<string, CampaignAccessRequirement>? choiceUnlockRequirements = null,
        IEnumerable<string>? victoryEncounterIds = null,
        IReadOnlyDictionary<string, CampaignAccessRequirement>? unlockRevocationRequirements = null,
        string? victoryQuestId = null)
    {
        EncounterRequirements = CopyRequirements(encounterRequirements);
        RecruitmentRequirements = CopyRequirements(recruitmentRequirements);
        QuestRequirements = CopyRequirements(questRequirements);
        ChoiceUnlockRequirements = CopyRequirements(choiceUnlockRequirements, allowRequiredUnlocks: false);
        UnlockRevocationRequirements = CopyRequirements(unlockRevocationRequirements, allowRequiredUnlocks: false);
        if (UnlockRevocationRequirements.Values.Any(requirement => requirement.RequiredEncounterIds.Count != 0 ||
                requirement.QuestId is null || requirement.ChoiceId is null))
            throw new ArgumentException("Unlock revocations must be tied to a specific quest choice.",
                nameof(unlockRevocationRequirements));
        UnlockEncounterIds = Copy(unlockEncounterIds);
        UnlockEncounterOptions = CopyOptions(unlockEncounterOptions);
        EncounterReputationRewards = encounterReputationRewards is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(encounterReputationRewards, StringComparer.Ordinal);
        VictoryEncounterId = victoryEncounterId;
        var victories = (victoryEncounterIds ?? []).ToHashSet(StringComparer.Ordinal);
        if (victoryEncounterId is not null) victories.Add(victoryEncounterId);
        if (victories.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Victory encounter ids must be non-empty.", nameof(victoryEncounterIds));
        VictoryEncounterIds = victories;
        VictoryQuestId = string.IsNullOrWhiteSpace(victoryQuestId) ? null : victoryQuestId;
        DefeatOnArmyWipe = defeatOnArmyWipe;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> CopyOptions(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? source)
    {
        var copy = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (id, encounterIds) in source ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(encounterIds);
            if (encounterIds.Count == 0 || encounterIds.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Unlock alternatives must contain encounter ids.", nameof(source));
            copy.Add(id, Array.AsReadOnly(encounterIds.Distinct(StringComparer.Ordinal).ToArray()));
        }
        return copy;
    }

    private static IReadOnlyDictionary<string, CampaignAccessRequirement> CopyRequirements(
        IReadOnlyDictionary<string, CampaignAccessRequirement>? source, bool allowRequiredUnlocks = true)
    {
        var copy = new Dictionary<string, CampaignAccessRequirement>(StringComparer.Ordinal);
        foreach (var (id, requirement) in source ?? new Dictionary<string, CampaignAccessRequirement>())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(requirement);
            if (requirement.RequiredEncounterIds is null ||
                requirement.RequiredEncounterIds.Any(string.IsNullOrWhiteSpace) ||
                requirement.RequiredUnlockIds?.Any(string.IsNullOrWhiteSpace) == true ||
                (!allowRequiredUnlocks && requirement.RequiredUnlockIds is { Count: > 0 }) ||
                (requirement.ChoiceId is not null && string.IsNullOrWhiteSpace(requirement.QuestId)))
                throw new ArgumentException(allowRequiredUnlocks
                    ? "Invalid campaign access requirement."
                    : "Choice unlocks cannot depend on other unlocks.", nameof(source));
            copy.Add(id, new CampaignAccessRequirement(requirement.RequiredEncounterIds.ToArray(),
                requirement.QuestId, requirement.ChoiceId, requirement.RequiredUnlockIds?.ToArray()));
        }
        return copy;
    }

    private static IReadOnlyDictionary<string, string> Copy(IReadOnlyDictionary<string, string>? source)
    {
        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, encounterId) in source ?? new Dictionary<string, string>())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentException.ThrowIfNullOrWhiteSpace(encounterId);
            copy.Add(id, encounterId);
        }
        return copy;
    }
}
