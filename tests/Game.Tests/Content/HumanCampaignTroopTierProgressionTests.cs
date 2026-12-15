using Game.Core.Campaigns;
using Game.Core.Content;
using Game.Core.Navigation;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignTroopTierProgressionTests
{
    private static readonly string[] TierThreeUnitIds = ["human.inquisitor", "undead.asura-preta"];
    private static readonly string[] FinalEncounterIds = ["citadel-archive", "western-necropolis"];

    [Fact]
    public void TierTwoRecruitsArriveAfterTheNorthernBattleAndBeforeTheDamBattle()
    {
        var (definition, _) = LoadHumanCampaign();
        var navigation = definition.Map.Navigation!;
        var human = definition.CreateGameState();
        Assert.Contains(definition.StartingArmy, stack => stack.UnitTypeId == "human.banner-knight" && stack.Count == 2);
        Assert.Equal(new[] { "human.militia", "human.longbow" },
            definition.RecruitmentSites.Single(site => site.Id == "citadel-recruitment").Offers.Select(offer => offer.UnitId));
        Assert.False(human.CanAccessRecruitmentSite("human-order-recruitment"));
        Assert.True(human.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(human.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(human.CanAccessRecruitmentSite("human-order-recruitment"));
        Assert.Equal(new[] { "human.banner-knight", "human.order-hunter" },
            definition.RecruitmentSites.Single(site => site.Id == "human-order-recruitment").Offers.Select(offer => offer.UnitId));
        Assert.Equal(62, definition.RecruitmentSites.Single(site => site.Id == "human-order-recruitment")
            .Offers.Single(offer => offer.UnitId == "human.banner-knight").UnitCost);
        Assert.Equal(49, definition.RecruitmentSites.Single(site => site.Id == "human-order-recruitment")
            .Offers.Single(offer => offer.UnitId == "human.order-hunter").UnitCost);
        AssertRoutePointReachable(human, navigation, "silent-ford", "human-order-recruitment");

        var undead = definition.CreateGameState();
        StartBranch(undead, "raise-watch");
        Assert.False(undead.CanAccessRecruitmentSite("human-order-recruitment"));
        Assert.True(undead.CanAccessRecruitmentSite("undead-nachzehrer-recruitment"));
        Assert.Equal(new[] { "undead.nachzehrer", "undead.vetala" }, definition.RecruitmentSites
            .Single(site => site.Id == "undead-nachzehrer-recruitment").Offers.Select(offer => offer.UnitId));
        Assert.False(undead.CanAccessRecruitmentSite("undead-vetala-recruitment"));
        Assert.Equal(53, definition.RecruitmentSites.Single(site => site.Id == "undead-nachzehrer-recruitment")
            .Offers.Single(offer => offer.UnitId == "undead.vetala").UnitCost);
        Assert.DoesNotContain("undead.vetala", definition.RecruitmentSites
            .Single(site => site.Id == "west-bank-recruitment").Offers.Select(offer => offer.UnitId));
        Assert.DoesNotContain("undead.vetala", definition.RecruitmentSites
            .Single(site => site.Id == "dam-recruitment").Offers.Select(offer => offer.UnitId));
        AssertRoutePointReachable(undead, navigation, "old-customs", "undead-nachzehrer-recruitment");
        Assert.False(navigation.Points.ContainsKey("undead-vetala-recruitment"));
        Assert.True(undead.ApplyChoice("dam-approach", "mark-crossing").Success);
        Assert.True(undead.CanAccessEncounter("dam-guard"));
        AssertRoutePointReachable(undead, navigation, "undead-nachzehrer-recruitment", "dam-guard");
    }

    [Fact]
    public void NorthernBattleHasTwentySixEnemiesInFiveStacksAndOnlyTierOneSafetyReinforcements()
    {
        var (definition, _) = LoadHumanCampaign();
        var encounter = definition.Encounters.Single(encounter => encounter.Id == "silent-ford");
        Assert.Equal(new[] { ("undead.utburd", 6), ("undead.utburd", 6), ("undead.utburd", 6),
            ("undead.silat", 4), ("undead.silat", 4) },
            encounter.EnemyArmy.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Equal(26, encounter.EnemyArmy.Sum(stack => stack.Count));
        Assert.All(encounter.SafetyArmy, stack =>
            Assert.Contains(stack.UnitTypeId, new[] { "human.militia", "human.longbow" }));
    }

    [Theory]
    [InlineData("silent-ford", 98)]
    [InlineData("flooded-road", 53)]
    [InlineData("evacuation-road", 60)]
    [InlineData("supply-cache", 135)]
    [InlineData("empty-hamlet", 68)]
    [InlineData("western-raiders", 68)]
    [InlineData("necropolis-approach", 75)]
    [InlineData("dam-guard", 83)]
    [InlineData("eastern-watch", 75)]
    public void CommonAndOptionalBattleGoldRewardsRiseByAboutHalf(string encounterId, int expectedGold)
    {
        var (definition, _) = LoadHumanCampaign();
        Assert.Equal(expectedGold, definition.Encounters.Single(encounter => encounter.Id == encounterId).GoldReward);
    }

    [Theory]
    [InlineData("western-necropolis")]
    [InlineData("citadel-archive")]
    public void FinalBattleGoldRemainsZero(string encounterId)
    {
        var (definition, _) = LoadHumanCampaign();
        Assert.Equal(0, definition.Encounters.Single(encounter => encounter.Id == encounterId).GoldReward);
    }

    [Fact]
    public void OptionalSupplyCacheAndRouteFinalesUseMoreCompleteExistingArmies()
    {
        var (definition, _) = LoadHumanCampaign();
        var cache = definition.Encounters.Single(encounter => encounter.Id == "supply-cache");
        Assert.Equal(new[] { ("human.militia", 7), ("human.longbow", 4), ("human.banner-knight", 1) },
            cache.EnemyArmy.Select(stack => (stack.UnitTypeId, stack.Count)));

        var humanFinal = definition.Encounters.Single(encounter => encounter.Id == "western-necropolis");
        Assert.Contains(humanFinal.EnemyArmy,
            stack => stack.UnitTypeId == "undead.vetala" && stack.Count == 5);
        Assert.Contains(humanFinal.EnemyArmy,
            stack => stack.UnitTypeId == "undead.asura-preta" && stack.Count == 1);

        var undeadFinal = definition.Encounters.Single(encounter => encounter.Id == "citadel-archive");
        Assert.Contains(undeadFinal.EnemyArmy,
            stack => stack.UnitTypeId == "human.longbow" && stack.Count == 7);
        Assert.Contains(undeadFinal.EnemyArmy,
            stack => stack.UnitTypeId == "human.inquisitor" && stack.Count == 1);
    }

    [Fact]
    public void HumanChapterUsesTierThreeEnemiesOnlyInTheTwoRouteFinales()
    {
        var (definition, _) = LoadHumanCampaign();
        var tierThreeEncounters = definition.Encounters
            .Where(encounter => encounter.EnemyArmy.Any(stack => TierThreeUnitIds.Contains(stack.UnitTypeId,
                StringComparer.Ordinal)))
            .Select(encounter => encounter.Id)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(FinalEncounterIds.Order(StringComparer.Ordinal), tierThreeEncounters);
        Assert.Contains(definition.Encounters.Single(encounter => encounter.Id == "western-necropolis")
            .EnemyArmy, stack => stack.UnitTypeId == "undead.asura-preta" && stack.Count == 1);
        Assert.Contains(definition.Encounters.Single(encounter => encounter.Id == "citadel-archive")
            .EnemyArmy, stack => stack.UnitTypeId == "human.inquisitor" && stack.Count == 1);
    }

    [Fact]
    public void ChapterHasSixMandatoryBattlesPerRouteAndTwoOptionalBattles()
    {
        var (definition, _) = LoadHumanCampaign();
        Assert.Equal(11, definition.Encounters.Count);
        Assert.Equal(new[] { "empty-hamlet", "supply-cache" }, definition.Encounters
            .Where(encounter => encounter.Id is "empty-hamlet" or "supply-cache")
            .Select(encounter => encounter.Id).Order(StringComparer.Ordinal));

        var human = definition.CreateGameState();
        StartBeforeFork(human);
        Assert.True(human.CanAccessEncounter("empty-hamlet"));
        Assert.Contains("evacuation-road", human.CompletedEncounterIds);
        Assert.True(human.ApplyChoice("old-customs", "stand-with-living").Success);
        Assert.True(human.CanAccessEncounter("western-raiders"));
        Assert.False(human.CanAccessEncounter("necropolis-approach"));
        Assert.True(human.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "western-raiders"], false)));
        Assert.True(human.CanAccessEncounter("necropolis-approach"));
        Assert.True(human.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)));
        Assert.True(human.CanAccessEncounter("western-necropolis"));

        var undead = definition.CreateGameState();
        StartBeforeFork(undead);
        Assert.True(undead.ApplyChoice("old-customs", "raise-watch").Success);
        Assert.True(undead.ApplyChoice("dam-approach", "mark-crossing").Success);
        Assert.True(undead.CanAccessEncounter("dam-guard"));
        Assert.False(undead.CanAccessEncounter("eastern-watch"));
        Assert.True(undead.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "dam-guard"], false)));
        Assert.True(undead.CanAccessEncounter("eastern-watch"));
        Assert.False(undead.CanAccessEncounter("citadel-archive"));
        Assert.True(undead.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "dam-guard", "eastern-watch"], false)));
        Assert.True(undead.CanAccessEncounter("citadel-archive"));
        Assert.False(undead.CanAccessEncounter("western-raiders"));

        var betweenCommonBattles = definition.CreateGameState();
        Assert.True(betweenCommonBattles.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(betweenCommonBattles.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(betweenCommonBattles.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(betweenCommonBattles.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road"], false)));
        Assert.True(betweenCommonBattles.CanAccessEncounter("evacuation-road"));
    }

    [Fact]
    public void EachFinaleUnlocksTheMatchingTierThreeRecruitAtTheSameStage()
    {
        var (definition, units) = LoadHumanCampaign();
        var navigation = Assert.IsType<AdventureNavigation>(definition.Map.Navigation);

        var humanCampaign = definition.CreateGameState();
        Assert.False(humanCampaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
        StartBranch(humanCampaign, "stand-with-living");
        Assert.False(humanCampaign.CanAccessEncounter("western-necropolis"));
        Assert.False(humanCampaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
        Assert.True(humanCampaign.CanAccessEncounter("western-raiders"));
        Assert.True(humanCampaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)));
        Assert.True(humanCampaign.CanAccessEncounter("western-necropolis"));
        Assert.True(humanCampaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
        Assert.Single(definition.RecruitmentSites.Single(site => site.Id == "western-inquisitor-recruitment")
            .Offers, offer => offer.UnitId == "human.inquisitor" && offer.StartingStock == 4);
        AssertRoutePointReachable(humanCampaign, navigation, "old-customs", "western-inquisitor-recruitment");
        AssertRoutePointReachable(humanCampaign, navigation, "old-customs", "western-necropolis");

        var undeadCampaign = definition.CreateGameState();
        StartBranch(undeadCampaign, "raise-watch");
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-recruitment"));
        var existingDamSite = definition.RecruitmentSites.Single(site => site.Id == "dam-recruitment");
        Assert.DoesNotContain(existingDamSite.Offers, offer => offer.UnitId == "undead.asura-preta");
        Assert.Equal(2, existingDamSite.Offers.Count);
        Assert.False(undeadCampaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
        Assert.True(undeadCampaign.ApplyChoice("dam-approach", "mark-crossing").Success);
        Assert.True(undeadCampaign.TryRestoreProgress(
            new CampaignProgressSnapshot(["silent-ford", "flooded-road", "evacuation-road", "dam-guard"], false)));
        Assert.True(undeadCampaign.CanAccessEncounter("eastern-watch"));
        Assert.False(undeadCampaign.CanAccessEncounter("citadel-archive"));
        Assert.False(undeadCampaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
        Assert.True(undeadCampaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "dam-guard", "eastern-watch"], false)));
        Assert.True(undeadCampaign.CanAccessEncounter("citadel-archive"));
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-recruitment"));
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
        Assert.Single(definition.RecruitmentSites.Single(site => site.Id == "dam-asura-recruitment")
            .Offers, offer => offer.UnitId == "undead.asura-preta" && offer.StartingStock == 4);
        AssertRoutePointReachable(undeadCampaign, navigation, "dam-guard", "dam-recruitment");
        AssertRoutePointReachable(undeadCampaign, navigation, "dam-guard", "dam-asura-recruitment");
        AssertRoutePointReachable(undeadCampaign, navigation, "dam-guard", "citadel-archive");

        var catalog = Assert.IsType<UnitCatalog>(units);
        Assert.Equal("human", catalog.Get("human.inquisitor")!.FactionId);
        Assert.Equal("undead", catalog.Get("undead.asura-preta")!.FactionId);
    }

    private static (CampaignDefinition Definition, UnitCatalog Catalog) LoadHumanCampaign()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json"));
        Assert.True(units.Success, string.Join("; ", units.Errors));
        var result = new CampaignLoader(units.Catalog!).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return (result.Definition!, units.Catalog!);
    }

    private static void StartBranch(Campaign campaign, string routeChoice)
    {
        StartBeforeFork(campaign);
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);
    }

    private static void StartBeforeFork(Campaign campaign)
    {
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
    }

    private static void AssertRoutePointReachable(Campaign campaign,
        AdventureNavigation navigation, string startId, string targetId)
    {
        var pathfinder = new AdventurePathfinder(new AdventureSurface(navigation, campaign.IsUnlocked));
        Assert.True(pathfinder.FindPath(navigation.Points[startId], navigation.Points[targetId]).IsReachable,
            $"'{targetId}' must be reachable from '{startId}' with the current route unlocks.");
    }
}
