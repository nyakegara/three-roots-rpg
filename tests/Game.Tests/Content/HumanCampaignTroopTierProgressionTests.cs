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
        AssertRoutePointReachable(human, navigation, "silent-ford", "human-order-recruitment");

        var undead = definition.CreateGameState();
        StartBranch(undead, "raise-watch");
        Assert.False(undead.CanAccessRecruitmentSite("human-order-recruitment"));
        Assert.True(undead.CanAccessRecruitmentSite("undead-nachzehrer-recruitment"));
        Assert.Single(definition.RecruitmentSites.Single(site => site.Id == "undead-nachzehrer-recruitment")
            .Offers, offer => offer.UnitId == "undead.nachzehrer");
        AssertRoutePointReachable(undead, navigation, "old-customs", "undead-nachzehrer-recruitment");
        Assert.True(undead.ApplyChoice("dam-approach", "mark-crossing").Success);
        Assert.True(undead.CanAccessEncounter("dam-guard"));
        AssertRoutePointReachable(undead, navigation, "undead-nachzehrer-recruitment", "dam-guard");
    }

    [Fact]
    public void NorthernBattleHasTwentyTwoEnemiesInFiveStacksAndOnlyTierOneSafetyReinforcements()
    {
        var (definition, _) = LoadHumanCampaign();
        var encounter = definition.Encounters.Single(encounter => encounter.Id == "silent-ford");
        Assert.Equal(new[] { ("undead.utburd", 6), ("undead.utburd", 5), ("undead.utburd", 5),
            ("undead.silat", 3), ("undead.silat", 3) },
            encounter.EnemyArmy.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.All(encounter.SafetyArmy, stack =>
            Assert.Contains(stack.UnitTypeId, new[] { "human.militia", "human.longbow" }));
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
    public void EachFinaleUnlocksTheMatchingTierThreeRecruitAtTheSameStage()
    {
        var (definition, units) = LoadHumanCampaign();
        var navigation = Assert.IsType<AdventureNavigation>(definition.Map.Navigation);

        var humanCampaign = definition.CreateGameState();
        Assert.False(humanCampaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
        StartBranch(humanCampaign, "stand-with-living");
        Assert.True(humanCampaign.CanAccessEncounter("western-necropolis"));
        Assert.True(humanCampaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
        Assert.Single(definition.RecruitmentSites.Single(site => site.Id == "western-inquisitor-recruitment")
            .Offers, offer => offer.UnitId == "human.inquisitor" && offer.StartingStock == 1);
        AssertRoutePointReachable(humanCampaign, navigation, "old-customs", "western-inquisitor-recruitment");
        AssertRoutePointReachable(humanCampaign, navigation, "old-customs", "western-necropolis");

        var undeadCampaign = definition.CreateGameState();
        StartBranch(undeadCampaign, "raise-watch");
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-recruitment"));
        var existingDamSite = definition.RecruitmentSites.Single(site => site.Id == "dam-recruitment");
        Assert.DoesNotContain(existingDamSite.Offers, offer => offer.UnitId == "undead.asura-preta");
        Assert.Equal(3, existingDamSite.Offers.Count);
        Assert.False(undeadCampaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
        Assert.True(undeadCampaign.ApplyChoice("dam-approach", "mark-crossing").Success);
        Assert.True(undeadCampaign.TryRestoreProgress(
            new CampaignProgressSnapshot(["silent-ford", "dam-guard"], false)));
        Assert.True(undeadCampaign.CanAccessEncounter("citadel-archive"));
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-recruitment"));
        Assert.True(undeadCampaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
        Assert.Single(definition.RecruitmentSites.Single(site => site.Id == "dam-asura-recruitment")
            .Offers, offer => offer.UnitId == "undead.asura-preta" && offer.StartingStock == 1);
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
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);
    }

    private static void AssertRoutePointReachable(Campaign campaign,
        AdventureNavigation navigation, string startId, string targetId)
    {
        var pathfinder = new AdventurePathfinder(new AdventureSurface(navigation, campaign.IsUnlocked));
        Assert.True(pathfinder.FindPath(navigation.Points[startId], navigation.Points[targetId]).IsReachable,
            $"'{targetId}' must be reachable from '{startId}' with the current route unlocks.");
    }
}
