using Game.Core.Campaigns;

namespace Game.Core.Content;

internal static class CampaignProgressionBuilder
{
    public static CampaignProgressionRules Build(ProgressionDocument? definition,
        IReadOnlyCollection<CampaignEncounter> encounters, IReadOnlyCollection<CampaignRecruitmentSite> sites,
        IReadOnlyCollection<CampaignQuest> quests, string path, ICollection<ContentError> errors)
    {
        if (definition is null) return new CampaignProgressionRules();
        var encounterIds = encounters.Select(encounter => encounter.Id).ToHashSet(StringComparer.Ordinal);
        var questIds = quests.Select(entry => entry.Quest.Id).ToHashSet(StringComparer.Ordinal);
        var siteIds = sites.Select(site => site.Id).ToHashSet(StringComparer.Ordinal);
        var unlockIds = new HashSet<string>(StringComparer.Ordinal);
        if (definition.UnlockEncounterIds is not null)
            unlockIds.UnionWith(definition.UnlockEncounterIds.Keys);
        if (definition.UnlockEncounterOptions is not null)
            unlockIds.UnionWith(definition.UnlockEncounterOptions.Keys);
        if (definition.ChoiceUnlocks is not null)
            unlockIds.UnionWith(definition.ChoiceUnlocks.Keys);
        var encounterRequirements = BuildRequirements(definition.Encounters, encounterIds, encounterIds, questIds, unlockIds,
            "encounter", path, errors);
        var recruitmentRequirements = BuildRequirements(definition.RecruitmentSites, siteIds, encounterIds, questIds, unlockIds,
            "recruitment site", path, errors);
        var questRequirements = BuildRequirements(definition.Quests, questIds, encounterIds, questIds, unlockIds,
            "quest", path, errors);
        var unlockRevocationRequirements = BuildRequirements(definition.UnlockRevocations, unlockIds,
            encounterIds, questIds, unlockIds, "unlock revocation", path, errors, allowRequiredUnlocks: false);
        foreach (var (id, requirement) in unlockRevocationRequirements.ToArray())
            if (requirement.RequiredEncounterIds.Count != 0 || requirement.QuestId is null || requirement.ChoiceId is null)
            {
                errors.Add(new ContentError(path, $"Unlock revocation '{id}' must require a specific quest choice only."));
                unlockRevocationRequirements.Remove(id);
            }
        var choiceUnlockIds = (definition.ChoiceUnlocks ?? new Dictionary<string, AccessRequirementDocument?>())
            .Keys.ToHashSet(StringComparer.Ordinal);
        var choiceUnlockRequirements = BuildRequirements(definition.ChoiceUnlocks, choiceUnlockIds,
            encounterIds, questIds, unlockIds, "choice unlock", path, errors, allowRequiredUnlocks: false);
        var unlocks = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, encounterId) in definition.UnlockEncounterIds ?? new Dictionary<string, string?>())
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(encounterId) || !encounterIds.Contains(encounterId))
                errors.Add(new ContentError(path, $"Unlock '{id}' references an unknown encounter."));
            else unlocks.Add(id, encounterId);
        }
        var alternatives = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (id, options) in definition.UnlockEncounterOptions ?? new Dictionary<string, List<string>?>())
        {
            if (string.IsNullOrWhiteSpace(id) || options is null || options.Count == 0 || options.Any(option => !encounterIds.Contains(option)))
            {
                errors.Add(new ContentError(path, $"Unlock '{id}' must reference one or more known encounters."));
                continue;
            }
            alternatives.Add(id, options);
        }
        var reputation = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (encounterId, amount) in definition.ReputationRewards ?? new Dictionary<string, int>())
        {
            if (!encounterIds.Contains(encounterId)) errors.Add(new ContentError(path, $"Reputation reward references unknown encounter '{encounterId}'."));
            else reputation.Add(encounterId, amount);
        }
        if (definition.VictoryEncounterId is not null && !encounterIds.Contains(definition.VictoryEncounterId))
            errors.Add(new ContentError(path, $"Victory encounter '{definition.VictoryEncounterId}' is unknown."));
        if (!string.IsNullOrWhiteSpace(definition.VictoryQuestId) && !questIds.Contains(definition.VictoryQuestId))
            errors.Add(new ContentError(path, $"Victory quest '{definition.VictoryQuestId}' is unknown."));
        var victoryIds = definition.VictoryEncounterIds ?? [];
        if (victoryIds.Distinct(StringComparer.Ordinal).Count() != victoryIds.Count)
            errors.Add(new ContentError(path, "Victory encounter ids must be unique."));
        foreach (var victoryId in victoryIds)
            if (string.IsNullOrWhiteSpace(victoryId) || !encounterIds.Contains(victoryId))
                errors.Add(new ContentError(path, $"Victory encounter '{victoryId}' is unknown."));
        var validVictoryIds = victoryIds.Where(id => !string.IsNullOrWhiteSpace(id) && encounterIds.Contains(id))
            .Distinct(StringComparer.Ordinal).ToArray();
        var validVictoryEncounterId = !string.IsNullOrWhiteSpace(definition.VictoryEncounterId) &&
            encounterIds.Contains(definition.VictoryEncounterId) ? definition.VictoryEncounterId : null;

        var allRequirements = encounterRequirements.Values.Concat(recruitmentRequirements.Values)
            .Concat(questRequirements.Values).Concat(choiceUnlockRequirements.Values)
            .Concat(unlockRevocationRequirements.Values);
        foreach (var requirement in allRequirements.Where(requirement => requirement.ChoiceId is not null))
            if (requirement.QuestId is null || !quests.Any(entry => entry.Quest.Id == requirement.QuestId &&
                    entry.Quest.GetChoice(requirement.ChoiceId!) is not null))
                errors.Add(new ContentError(path, $"Progression references unknown choice '{requirement.QuestId}/{requirement.ChoiceId}'."));
        foreach (var (id, requirement) in choiceUnlockRequirements)
            if (requirement.QuestId is null || requirement.ChoiceId is null)
                errors.Add(new ContentError(path, $"Choice unlock '{id}' must require a quest and choice id."));
        return new CampaignProgressionRules(encounterRequirements, recruitmentRequirements, unlocks, reputation,
            validVictoryEncounterId, definition.DefeatOnArmyWipe, alternatives,
            questRequirements, choiceUnlockRequirements, validVictoryIds, unlockRevocationRequirements,
            definition.VictoryQuestId);
    }

    public static bool IsDefinedUnlock(CampaignProgressionRules progression, string unlockId) =>
        progression.UnlockEncounterIds.ContainsKey(unlockId) ||
        progression.UnlockEncounterOptions.ContainsKey(unlockId) ||
        progression.ChoiceUnlockRequirements.ContainsKey(unlockId);

    public static string? ResolveSafetyFactionId(CampaignDocument campaign, EncounterDocument encounter)
    {
        var encounterRequirement = campaign.Progression?.Encounters?.GetValueOrDefault(encounter.Id ?? string.Empty);
        var requiredFaction = FindChoiceFaction(campaign.Quests, encounterRequirement?.QuestId,
            encounterRequirement?.ChoiceId);
        if (requiredFaction is not null) return requiredFaction;

        var questRequirement = encounterRequirement?.QuestId is { } questId
            ? campaign.Progression?.Quests?.GetValueOrDefault(questId)
            : null;
        requiredFaction = FindChoiceFaction(campaign.Quests, questRequirement?.QuestId, questRequirement?.ChoiceId);
        return requiredFaction ?? campaign.PlayerFactionId;
    }

    private static string? FindChoiceFaction(IReadOnlyList<QuestDocument?>? quests, string? questId,
        string? choiceId)
    {
        if (string.IsNullOrWhiteSpace(questId) || string.IsNullOrWhiteSpace(choiceId)) return null;
        var quest = quests?.FirstOrDefault(candidate => candidate?.Id == questId);
        return quest?.Choices?.FirstOrDefault(choice => choice?.Id == choiceId)?.FactionId;
    }

    private static Dictionary<string, CampaignAccessRequirement> BuildRequirements(
        Dictionary<string, AccessRequirementDocument?>? source, HashSet<string> validActionIds,
        HashSet<string> validEncounterIds, HashSet<string> validQuestIds, HashSet<string> validUnlockIds,
        string actionName, string path, ICollection<ContentError> errors, bool allowRequiredUnlocks = true)
    {
        var result = new Dictionary<string, CampaignAccessRequirement>(StringComparer.Ordinal);
        foreach (var (id, requirement) in source ?? new Dictionary<string, AccessRequirementDocument?>())
        {
            if (string.IsNullOrWhiteSpace(id) || !validActionIds.Contains(id) || requirement is null)
            {
                errors.Add(new ContentError(path, $"Progression references an unknown {actionName} '{id}'."));
                continue;
            }
            var required = requirement.RequiredEncounterIds ?? [];
            var requiredUnlocks = requirement.RequiredUnlockIds ?? [];
            if (!allowRequiredUnlocks && requiredUnlocks.Count > 0 ||
                required.Any(id => string.IsNullOrWhiteSpace(id) || !validEncounterIds.Contains(id)) ||
                requiredUnlocks.Any(id => string.IsNullOrWhiteSpace(id) || !validUnlockIds.Contains(id)) ||
                requirement.QuestId is not null && !validQuestIds.Contains(requirement.QuestId) ||
                requirement.ChoiceId is not null && string.IsNullOrWhiteSpace(requirement.QuestId))
            {
                errors.Add(new ContentError(path, !allowRequiredUnlocks && requiredUnlocks.Count > 0
                    ? $"{actionName} '{id}' cannot depend on another unlock."
                    : $"Progression requirement for '{id}' is invalid."));
                continue;
            }
            result.Add(id, new CampaignAccessRequirement(required, requirement.QuestId, requirement.ChoiceId,
                requiredUnlocks));
        }
        return result;
    }
}
