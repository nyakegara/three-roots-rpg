using Game.Core.Campaigns;
using Game.Core.World;

namespace Game.Core.Content;

internal sealed class CampaignQuestLoader(UnitCatalog units, string path, List<ContentError> errors)
{
    private const int MaxChoiceDescriptionCharacters = 608;

    public List<CampaignQuest> Load(CampaignDocument document, WorldMap? map)
    {
        var quests = new List<CampaignQuest>();
        var questIds = new HashSet<string>(StringComparer.Ordinal);
        var pointIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var quest in document.Quests ?? [])
        {
            if (quest is null || string.IsNullOrWhiteSpace(quest.Id) || string.IsNullOrWhiteSpace(quest.Title) ||
                string.IsNullOrWhiteSpace(quest.PointOfInterestId) || quest.Choices is null || quest.Choices.Count == 0)
            {
                errors.Add(new ContentError(path, "Each quest must define id, title, pointOfInterestId, and at least one choice."));
                continue;
            }
            if (!questIds.Add(quest.Id))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate quest id '{quest.Id}'."));
                continue;
            }
            if (!pointIds.Add(quest.PointOfInterestId))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate quest point '{quest.PointOfInterestId}'."));
                continue;
            }
            if (map is not null && !map.PointsOfInterest.Any(point => point.Id == quest.PointOfInterestId &&
                    point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(new ContentError(path, $"Quest '{quest.Id}' references missing quest point '{quest.PointOfInterestId}' on map '{map.Id}'."));
                continue;
            }

            var choices = LoadChoices(quest, document.PlayerFactionId);
            var dialogue = QuestDialogueLoader.Load(quest.Dialogue, quest.Id, path, errors);
            if (choices.Count > 0) quests.Add(new CampaignQuest(quest.PointOfInterestId,
                new Quest(quest.Id, quest.Title, choices, quest.PointOfInterestId, quest.Narrative,
                    quest.IsOptional, dialogue)));
        }
        if (document.Quests is null || document.Quests.Count == 0)
            errors.Add(new ContentError(path, "Campaign must define at least one quest."));
        if (quests.Sum(entry => entry.Quest.Choices.Count(choice => choice.FactionId is not null)) > 1)
            errors.Add(new ContentError(path, "A campaign may define only one faction-changing choice."));
        if (map is not null)
        {
            foreach (var point in map.PointsOfInterest.Where(point => point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase)))
                if (!pointIds.Contains(point.Id)) errors.Add(new ContentError(path, $"Map quest point '{point.Id}' has no matching campaign quest."));
        }
        return quests;
    }

    private List<QuestChoice> LoadChoices(QuestDocument quest, string? playerFactionId)
    {
        var choices = new List<QuestChoice>();
        var choiceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in quest.Choices!)
        {
            if (choice is null || string.IsNullOrWhiteSpace(choice.Id) || string.IsNullOrWhiteSpace(choice.Description))
            {
                errors.Add(new ContentError(path, $"Quest '{quest.Id}' has a choice without id or description."));
                continue;
            }
            if (choice.Description.Length > MaxChoiceDescriptionCharacters)
            {
                errors.Add(new ContentError(path,
                    $"Quest '{quest.Id}' choice description exceeds the {MaxChoiceDescriptionCharacters}-character display limit."));
                continue;
            }
            if (CampaignTextLayout.Wrap(choice.Description, CampaignTextLayout.ChoiceColumns).Count >
                CampaignTextLayout.ChoiceMaxLines)
            {
                errors.Add(new ContentError(path,
                    $"Quest '{quest.Id}' choice description exceeds the {CampaignTextLayout.ChoiceMaxLines}-line display limit."));
                continue;
            }
            if (!choiceIds.Add(choice.Id))
            {
                errors.Add(new ContentError(path, $"Quest '{quest.Id}' contains duplicate choice id '{choice.Id}'."));
                continue;
            }
            var initialChoiceErrorCount = errors.Count;
            var replacementArmy = LoadArmy(choice.Id, choice.ReplacementArmy, choice.FactionId, replacement: true);
            var grantedArmy = LoadArmy(choice.Id, choice.GrantedArmy, playerFactionId, replacement: false);
            if (replacementArmy.Count > 5)
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy must contain at most five stacks."));
            if (grantedArmy.Count > 5)
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' grantedArmy must contain at most five stacks."));
            if (choice.FactionId is not null && !units.Factions.Contains(choice.FactionId, StringComparer.Ordinal))
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' references unknown faction '{choice.FactionId}'."));
            if (!string.IsNullOrWhiteSpace(choice.FactionId) && replacementArmy.Count == 0)
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' faction change requires a non-empty replacementArmy."));
            if (string.IsNullOrWhiteSpace(choice.FactionId) && replacementArmy.Count > 0)
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy requires factionId."));
            if (grantedArmy.Count > 0 && replacementArmy.Count > 0)
                errors.Add(new ContentError(path, $"Choice '{choice.Id}' cannot replace and grant troops in the same choice."));
            if (errors.Count == initialChoiceErrorCount)
                choices.Add(new QuestChoice(choice.Id, choice.Description, choice.GoldChange,
                    choice.ReputationChange, choice.FactionId, replacementArmy, grantedArmy));
        }
        return choices;
    }

    private List<EncounterTroop> LoadArmy(string choiceId, List<EncounterTroopDocument?>? troops,
        string? faction, bool replacement)
    {
        var army = new List<EncounterTroop>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var role = replacement ? "replacement" : "granted";
        foreach (var troop in troops ?? [])
        {
            var prefix = $"Choice '{choiceId}' {role}";
            if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
            {
                errors.Add(new ContentError(path, $"{prefix}Army entries require unitId and positive count."));
                continue;
            }
            if (!ids.Add(troop.UnitId))
            {
                errors.Add(new ContentError(path, $"{prefix}Army contains duplicate unit '{troop.UnitId}'."));
                continue;
            }
            var unit = units.Get(troop.UnitId);
            if (unit is null || unit.FactionId != faction)
            {
                var expected = replacement ? $"faction '{faction}'" : "the player faction";
                errors.Add(new ContentError(path, $"{prefix} unit '{troop.UnitId}' must belong to {expected}."));
                continue;
            }
            if ((long)troop.Count.Value * unit.HitPoints > int.MaxValue)
            {
                errors.Add(new ContentError(path, $"{prefix} stack '{troop.UnitId}' exceeds the battle hit-point limit."));
                continue;
            }
            army.Add(new EncounterTroop(unit.Id, troop.Count.Value));
        }
        return army;
    }
}
