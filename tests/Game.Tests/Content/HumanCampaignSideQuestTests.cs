using System.Text.Json;
using Game.Core.Campaigns;
using Game.Core.Content;
using Game.Core.Navigation;
using Game.Core.Persistence;
using Game.MonoGame;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignSideQuestTests
{
    private static readonly string[] ExpectedSideQuestIds =
    [
        "boat-manifest",
        "refugee-roll",
        "sluice-register"
    ];

    [Fact]
    public void HumanChapterHasThreeOptionalDialogueQuestsAtReachablePoints()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var campaignPath = Path.Combine(root, "campaigns", "human-01.json");
        using var document = JsonDocument.Parse(File.ReadAllText(campaignPath));
        var optionalDocuments = document.RootElement.GetProperty("quests").EnumerateArray()
            .Where(quest => quest.TryGetProperty("isOptional", out var optional) && optional.GetBoolean())
            .ToArray();

        Assert.Equal(ExpectedSideQuestIds, optionalDocuments
            .Select(quest => quest.GetProperty("id").GetString()).Order(StringComparer.Ordinal));
        Assert.All(optionalDocuments, quest =>
        {
            Assert.True(quest.GetProperty("narrative").GetString()!.Length >= 120);
            Assert.Equal(2, quest.GetProperty("choices").GetArrayLength());
        });

        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json"));
        Assert.True(units.Success, string.Join("; ", units.Errors));
        var loaded = new CampaignLoader(units.Catalog!).Load(campaignPath);
        Assert.True(loaded.Success, string.Join("; ", loaded.Errors));
        var definition = loaded.Definition!;
        var sideQuests = definition.Quests.Where(entry => ExpectedSideQuestIds.Contains(entry.Quest.Id,
            StringComparer.Ordinal)).ToArray();
        Assert.Equal(ExpectedSideQuestIds, sideQuests.Select(entry => entry.Quest.Id)
            .Order(StringComparer.Ordinal));

        var navigation = Assert.IsType<AdventureNavigation>(definition.Map.Navigation);
        var campaign = definition.CreateGameState();
        Assert.False(campaign.CanAccessQuest("refugee-roll"));
        Assert.False(campaign.CanAccessQuest("boat-manifest"));
        Assert.False(campaign.CanAccessQuest("sluice-register"));
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.CanAccessQuest("refugee-roll"));
        Assert.False(campaign.CanAccessQuest("boat-manifest"));
        Assert.False(campaign.CanAccessQuest("sluice-register"));
        AssertSideQuestsReachable(campaign, navigation, navigation.Start,
            "refugee-roll");
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.CanAccessQuest("boat-manifest"));
        Assert.True(campaign.CanAccessQuest("sluice-register"));
        foreach (var sideQuest in sideQuests)
        {
            Assert.Contains(definition.Map.PointsOfInterest, point =>
                point.Id == sideQuest.PointOfInterestId && point.Type == "quest");
            Assert.True(new AdventureSurface(navigation, campaign.IsUnlocked)
                .IsWalkable(navigation.Points[sideQuest.PointOfInterestId]));
        }
        AssertSideQuestsReachable(campaign, navigation, navigation.Start, ExpectedSideQuestIds);
    }

    [Theory]
    [InlineData("stand-with-living")]
    [InlineData("raise-watch")]
    public void SideQuestPointsRemainAccessibleAfterEitherRouteChoice(string routeChoice)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var result = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var definition = result.Definition!;
        var campaign = definition.CreateGameState();
        var navigation = Assert.IsType<AdventureNavigation>(definition.Map.Navigation);

        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        AssertSideQuestsReachable(campaign, navigation, navigation.Points["bell-house"], ExpectedSideQuestIds);
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);

        var currentPoint = navigation.Points["old-customs"];
        if (routeChoice == "raise-watch")
        {
            Assert.True(campaign.ApplyChoice("dam-approach", "mark-crossing").Success);
            currentPoint = navigation.Points["dam-approach"];
        }

        AssertSideQuestsReachable(campaign, navigation, currentPoint, ExpectedSideQuestIds);
    }

    [Fact]
    public void HumanChapterQuestDialoguesUseGlyphsSupportedByTheGameFont()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "campaigns", "human-01.json")));
        var texts = document.RootElement.GetProperty("quests").EnumerateArray()
            .SelectMany(quest => new[]
            {
                quest.GetProperty("title").GetString()!,
                quest.GetProperty("narrative").GetString()!
            }.Concat(quest.GetProperty("choices").EnumerateArray()
                .Select(choice => choice.GetProperty("description").GetString()!))
                .Concat(quest.GetProperty("dialogue").GetProperty("lines").EnumerateArray()
                    .Select(line => line.GetProperty("text").GetString()!)));
        var unsupported = texts.SelectMany(text => text)
            .Where(character => !char.IsWhiteSpace(character) && PixelFont.GetGlyph(character) is null)
            .Distinct().ToArray();

        Assert.Empty(unsupported);
    }

    [Theory]
    [InlineData("refugee-roll", "leave-copy", 0, 1)]
    [InlineData("refugee-roll", "take-list", 25, 0)]
    [InlineData("boat-manifest", "leave-copy", 0, 1)]
    [InlineData("boat-manifest", "sell-rivets", 20, 0)]
    [InlineData("sluice-register", "preserve-marks", 0, 1)]
    [InlineData("sluice-register", "salvage-brass", 15, 0)]
    public void OptionalQuestChoiceRewardSurvivesSaveAndCannotBeClaimedTwice(
        string questId, string choiceId, int goldChange, int reputationChange)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var result = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var definition = result.Definition!;
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        if (questId != "refugee-roll")
            Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        var startingGold = campaign.Hero.Gold;
        var startingReputation = campaign.Hero.Reputation;

        var chosen = campaign.ApplyChoice(questId, choiceId);
        Assert.True(chosen.Success, chosen.Message);
        Assert.Equal(startingGold + goldChange, campaign.Hero.Gold);
        Assert.Equal(startingReputation + reputationChange, campaign.Hero.Reputation);

        var savePath = Path.Combine(Path.GetTempPath(), $"three-roots-sidequest-{Guid.NewGuid():N}.json");
        try
        {
            var save = CampaignSerializer.Save(savePath,
                campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value));
            Assert.True(save.Success, save.Message);
            var loaded = CampaignSerializer.Load(savePath);
            Assert.True(loaded.Success, loaded.Message);

            var restored = definition.CreateGameState();
            Assert.True(restored.TryRestoreSave(loaded.Save!, definition.Id, definition.PlayerFactionId,
                definition.Map, units, out var error), error);
            Assert.Equal(startingGold + goldChange, restored.Hero.Gold);
            Assert.Equal(startingReputation + reputationChange, restored.Hero.Reputation);
            var savedGold = restored.Hero.Gold;
            var savedReputation = restored.Hero.Reputation;
            var otherChoice = restored.Quests.Single(quest => quest.Id == questId)
                .Choices.Single(choice => choice.Id != choiceId).Id;

            Assert.False(restored.ApplyChoice(questId, choiceId).Success);
            Assert.False(restored.ApplyChoice(questId, otherChoice).Success);
            Assert.Equal(savedGold, restored.Hero.Gold);
            Assert.Equal(savedReputation, restored.Hero.Reputation);
            Assert.Equal(choiceId, restored.SelectedChoiceIds[questId]);
        }
        finally
        {
            if (File.Exists(savePath)) File.Delete(savePath);
        }
    }

    [Theory]
    [InlineData("stand-with-living", "western-necropolis")]
    [InlineData("raise-watch", "citadel-archive")]
    public void ChapterFinalsRemainReachableWithoutCompletingSideQuests(string routeChoice, string finalEncounterId)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var result = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var definition = result.Definition!;
        var campaign = definition.CreateGameState();

        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);
        if (routeChoice == "stand-with-living")
        {
            Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)));
            Assert.True(campaign.CanAccessEncounter(finalEncounterId));
        }
        else
        {
            Assert.True(campaign.ApplyChoice("dam-approach", "mark-crossing").Success);
            Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road", "dam-guard"], false)));
            Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road", "dam-guard", "eastern-watch"], false)));
            Assert.True(campaign.CanAccessEncounter(finalEncounterId));
        }

        Assert.Empty(campaign.CompletedQuestIds.Intersect(ExpectedSideQuestIds));
    }

    private static void AssertSideQuestsReachable(Campaign campaign, AdventureNavigation navigation,
        MapPosition start, params string[] questIds)
    {
        foreach (var questId in questIds)
        {
            Assert.True(campaign.CanAccessQuest(questId), $"Side quest '{questId}' should be available.");
            var pathfinder = new AdventurePathfinder(new AdventureSurface(navigation, campaign.IsUnlocked));
            Assert.True(pathfinder.FindPath(start, navigation.Points[questId]).IsReachable,
                $"Side quest '{questId}' must be reachable from ({start.X}, {start.Y}) with the current route unlocks.");
        }
    }
}
