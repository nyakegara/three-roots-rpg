using Game.Core.Campaigns;

namespace Game.MonoGame.Screens;

/// <summary>Journal entries are limited to decisions and encounters already open in this run.</summary>
internal static class CampaignJournalEntries
{
    public const int QuestListTop = 176;
    public const int QuestRowPitch = 53;
    public const int QuestRowHeight = 48;
    public const int QuestVisibleRows = 6;

    public static int? QuestRowAtPointerY(int y)
    {
        var offset = y - QuestListTop;
        if (offset < 0) return null;
        var row = offset / QuestRowPitch;
        return row < QuestVisibleRows && offset % QuestRowPitch < QuestRowHeight ? row : null;
    }

    public static IReadOnlyList<Quest> VisibleQuests(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var completed = campaign.CompletedQuestIds;
        return campaign.Quests.Where(quest => campaign.CanAccessQuest(quest.Id) || completed.Contains(quest.Id))
            .ToArray();
    }

    public static IReadOnlyList<CampaignEncounter> VisibleEncounters(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var completed = campaign.CompletedEncounterIds;
        return campaign.Encounters.Where(encounter => campaign.CanAccessEncounter(encounter.Id) ||
                                                       completed.Contains(encounter.Id))
            .ToArray();
    }
}
