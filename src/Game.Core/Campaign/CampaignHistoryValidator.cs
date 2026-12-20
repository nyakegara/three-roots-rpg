namespace Game.Core.Campaigns;

/// <summary>Проверяет, можно ли было пройти сохранённые бои и задания в допустимом порядке.</summary>
internal static class CampaignHistoryValidator
{
    public static bool IsReachable(CampaignProgressionRules progression, IReadOnlySet<string> completed,
        IReadOnlyDictionary<string, string> choices, bool legacyHumanProgression)
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var reachableChoices = new Dictionary<string, string>(StringComparer.Ordinal);
        var pendingEncounters = completed.ToHashSet(StringComparer.Ordinal);
        var pendingChoices = choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        while (pendingEncounters.Count > 0 || pendingChoices.Count > 0)
        {
            // Replay an encounter as soon as its current gates permit it. A later
            // quest choice may revoke that gate, even though the encounter was
            // legally won before the player made the choice.
            var availableEncounter = pendingEncounters.Order(StringComparer.Ordinal)
                .FirstOrDefault(encounterId => !RequiresVictoryPrerequisite(
                        EncounterRequirement(encounterId)) &&
                    MeetsInSave(EncounterRequirement(encounterId)));
            if (availableEncounter is not null)
            {
                reachable.Add(availableEncounter);
                pendingEncounters.Remove(availableEncounter);
                continue;
            }

            var availableChoices = pendingChoices.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Where(pair => (!RequiresVictoryPrerequisite(QuestRequirement(pair.Key)) ||
                                pair.Key == progression.VictoryQuestId) &&
                    MeetsInSave(QuestRequirement(pair.Key), pair.Key == progression.VictoryQuestId)).ToArray();
            var availableChoice = availableChoices.FirstOrDefault(pair =>
                !RevokesUnlockNeededByPendingAction(pair.Key, pair.Value));
            if (availableChoice.Key is null && availableChoices.Length > 0)
                availableChoice = availableChoices[0];
            if (availableChoice.Key is null)
            {
                break;
            }

            reachableChoices.Add(availableChoice.Key, availableChoice.Value);
            pendingChoices.Remove(availableChoice.Key);
        }

        return pendingEncounters.Count == 0 && pendingChoices.Count == 0;

        bool RequiresVictoryPrerequisite(CampaignAccessRequirement? requirement) => requirement is not null &&
            requirement.RequiredEncounterIds.Any(progression.VictoryEncounterIds.Contains);

        bool MeetsInSave(CampaignAccessRequirement? requirement, bool allowVictoryPrerequisite = false) => requirement is null ||
            (allowVictoryPrerequisite || !RequiresVictoryPrerequisite(requirement)) &&
            (requirement.RequiredEncounterIds.All(reachable.Contains) &&
             (requirement.RequiredUnlockIds?.All(IsUnlockedInReachableSet) ?? true) &&
             (requirement.QuestId is null ||
              (reachableChoices.TryGetValue(requirement.QuestId, out var choiceId) &&
               (requirement.ChoiceId is null || requirement.ChoiceId == choiceId))));

        bool IsUnlockedInReachableSet(string unlockId) => !IsRevokedInReachableSet(unlockId) &&
            (progression.UnlockEncounterIds.TryGetValue(unlockId, out var encounterId) &&
            !progression.VictoryEncounterIds.Contains(encounterId) && reachable.Contains(encounterId) ||
            progression.UnlockEncounterOptions.TryGetValue(unlockId, out var encounterOptions) &&
            encounterOptions.Any(encounter => !progression.VictoryEncounterIds.Contains(encounter) && reachable.Contains(encounter)) ||
            progression.ChoiceUnlockRequirements.TryGetValue(unlockId, out var choiceUnlock) &&
            MeetsInSave(choiceUnlock));

        bool IsRevokedInReachableSet(string unlockId) =>
            progression.UnlockRevocationRequirements.TryGetValue(unlockId, out var requirement) &&
            requirement.QuestId is not null && requirement.ChoiceId is not null &&
            reachableChoices.TryGetValue(requirement.QuestId, out var selected) && selected == requirement.ChoiceId;

        bool RevokesUnlockNeededByPendingAction(string questId, string choiceId)
        {
            foreach (var (unlockId, revocation) in progression.UnlockRevocationRequirements)
            {
                if (revocation.QuestId != questId || revocation.ChoiceId != choiceId) continue;
                if (pendingEncounters.Any(encounterId =>
                        EncounterRequirement(encounterId)?.RequiredUnlockIds?.Contains(unlockId) == true))
                    return true;
                if (pendingChoices.Keys.Any(pendingQuestId => pendingQuestId != questId &&
                        QuestRequirement(pendingQuestId)?
                            .RequiredUnlockIds?.Contains(unlockId) == true))
                    return true;
            }
            return false;
        }

        CampaignAccessRequirement? EncounterRequirement(string encounterId)
        {
            if (legacyHumanProgression)
            {
                if (encounterId == "western-necropolis")
                    return new CampaignAccessRequirement([], "old-customs", "stand-with-living");
                if (encounterId == "citadel-archive")
                    return new CampaignAccessRequirement(["dam-guard"], "old-customs", "raise-watch",
                        ["southern-dam"]);
            }
            return progression.EncounterRequirements.GetValueOrDefault(encounterId);
        }

        CampaignAccessRequirement? QuestRequirement(string questId)
        {
            if (legacyHumanProgression && questId == "old-customs")
                return new CampaignAccessRequirement([], "bell-house", "take-testimony");
            return progression.QuestRequirements.GetValueOrDefault(questId);
        }
    }
}
