using Game.Core.Campaigns;
using Game.Core.Content;
using Game.MonoGame.Screens;
using Xunit;

namespace Game.Tests;

public sealed class CampaignJournalEntriesTests
{
    [Fact]
    public void QuestListHitTestingStopsAfterSixPaintedRows()
    {
        Assert.Equal(5, CampaignJournalEntries.QuestRowAtPointerY(441));
        Assert.Null(CampaignJournalEntries.QuestRowAtPointerY(493));
        Assert.Null(CampaignJournalEntries.QuestRowAtPointerY(520));
        Assert.Null(CampaignJournalEntries.QuestRowAtPointerY(494));
    }

    [Fact]
    public void JournalHidesUnopenedQuestsAndEncounters()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json"));
        Assert.True(units.Success, string.Join("; ", units.Errors));
        var loaded = new CampaignLoader(units.Catalog!).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(loaded.Success, string.Join("; ", loaded.Errors));
        var campaign = loaded.Definition!.CreateGameState();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);

        var visibleQuests = CampaignJournalEntries.VisibleQuests(campaign);
        var visibleEncounters = CampaignJournalEntries.VisibleEncounters(campaign);

        Assert.NotEmpty(visibleQuests);
        Assert.NotEmpty(visibleEncounters);
        Assert.All(visibleQuests, quest => Assert.True(campaign.CanAccessQuest(quest.Id)));
        Assert.All(visibleEncounters, encounter => Assert.True(campaign.CanAccessEncounter(encounter.Id)));
        Assert.True(visibleQuests.Count < campaign.Quests.Count);
        Assert.True(visibleEncounters.Count < campaign.Encounters.Count);
    }
}
