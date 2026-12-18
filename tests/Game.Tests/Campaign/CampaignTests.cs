using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Geometry;
using Game.Core.Economy;
using Game.Core.Persistence;
using Game.Core.World;
using HeroModel = Game.Core.Characters.Hero;
using Xunit;

namespace Game.Tests.Campaigns;

public sealed class CampaignTests
{
    [Fact]
    public void RecruitmentSite_CanOnlyBeOpenedAfterTwoClickMovementReachesItsPoint()
    {
        var start = new HexCoord(0, 0);
        var destination = new HexCoord(1, 0);
        var point = new WorldPointOfInterest("greenhouse", "recruitment", "Greenhouse", destination, "greenhouse");
        var site = new RecruitmentSite("greenhouse", [new RecruitmentOffer("flora.guard", 10, 3)]);
        var campaign = new Campaign(new HeroModel("hero", "Hero", 100), [], [site]);
        var movement = new MovementSelection(new BattleMap([
            new BattleTile(start), new BattleTile(destination)]), start);

        Assert.False(movement.Select(destination));
        Assert.False(campaign.TryGetRecruitmentSiteAt(point, movement.Position, out _));
        Assert.True(movement.Select(destination));
        Assert.True(campaign.TryGetRecruitmentSiteAt(point, movement.Position, out var openedSite));
        Assert.Same(site, openedSite);
    }

    [Fact]
    public void RecruitmentStockSnapshot_IncludesEveryOfferIncludingDepletedOnes()
    {
        var site = new RecruitmentSite("greenhouse", [new RecruitmentOffer("flora.guard", 10, 3)]);
        var hero = new HeroModel("hero", "Hero", startingGold: 100);
        var campaign = new Campaign(hero, [], [site]);
        Assert.True(new EconomyRules().TryRecruit(hero, site, "flora.guard", 3).Success);

        var snapshot = campaign.GetRecruitmentStockSnapshot();

        Assert.Equal([new SavedRecruitmentStock("greenhouse", "flora.guard", 0, 3)], snapshot);
    }

    [Fact]
    public void RestoreRecruitmentStock_RejectsIncompleteSetWithoutChangingAnyOffer()
    {
        var first = new RecruitmentSite("first", [new RecruitmentOffer("flora.a", 10, 3)]);
        var second = new RecruitmentSite("second", [new RecruitmentOffer("flora.b", 12, 4)]);
        var campaign = new Campaign(new HeroModel("hero", "Hero"), [], [first, second]);

        var restored = campaign.TryRestoreRecruitmentStock([
            new SavedRecruitmentStock("first", "flora.a", 1)]);

        Assert.False(restored.Success);
        Assert.Equal(3, first.GetOffer("flora.a")!.RemainingStock);
        Assert.Equal(4, second.GetOffer("flora.b")!.RemainingStock);
    }

    [Fact]
    public void RestoreRecruitmentStock_AppliesCompleteValidatedSetIncludingZero()
    {
        var first = new RecruitmentSite("first", [new RecruitmentOffer("flora.a", 10, 3)]);
        var second = new RecruitmentSite("second", [new RecruitmentOffer("flora.b", 12, 4)]);
        var campaign = new Campaign(new HeroModel("hero", "Hero"), [], [first, second]);

        var restored = campaign.TryRestoreRecruitmentStock([
            new SavedRecruitmentStock("first", "flora.a", 0),
            new SavedRecruitmentStock("second", "flora.b", 2)]);

        Assert.True(restored.Success, restored.Message);
        Assert.Equal(0, first.GetOffer("flora.a")!.RemainingStock);
        Assert.Equal(2, second.GetOffer("flora.b")!.RemainingStock);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("negative")]
    [InlineData("unknown")]
    [InlineData("excess")]
    public void RestoreRecruitmentStock_RejectsInvalidSetWithoutPartialChanges(string kind)
    {
        var first = new RecruitmentSite("first", [new RecruitmentOffer("flora.a", 10, 3)]);
        var second = new RecruitmentSite("second", [new RecruitmentOffer("flora.b", 12, 4)]);
        var campaign = new Campaign(new HeroModel("hero", "Hero"), [], [first, second]);
        SavedRecruitmentStock[] stocks = kind switch
        {
            "duplicate" => [new("first", "flora.a", 1), new("first", "flora.a", 2), new("second", "flora.b", 2)],
            "negative" => [new("first", "flora.a", -1), new("second", "flora.b", 2)],
            "excess" => [new("first", "flora.a", 4), new("second", "flora.b", 2)],
            _ => [new("first", "flora.a", 1), new("missing", "flora.b", 2)]
        };

        var restored = campaign.TryRestoreRecruitmentStock(stocks);

        Assert.False(restored.Success);
        Assert.Equal(3, first.GetOffer("flora.a")!.RemainingStock);
        Assert.Equal(4, second.GetOffer("flora.b")!.RemainingStock);
    }

    [Fact]
    public void ApplyChoice_AppliesGoldAndReputationOnce()
    {
        var hero = new HeroModel("flora-hero", "Keeper", startingGold: 20);
        var quest = new Quest("spring", "Spring source", new[]
        {
            new QuestChoice("share-water", "Share the water", goldChange: 15, reputationChange: 2),
            new QuestChoice("keep-water", "Keep the water", goldChange: 25, reputationChange: -1)
        });
        var campaign = new Campaign(hero, new[] { quest });

        var result = campaign.ApplyChoice("spring", "share-water");

        Assert.True(result.Success);
        Assert.Equal(35, hero.Gold);
        Assert.Equal(2, hero.Reputation);
        Assert.Equal("share-water", campaign.SelectedChoiceIds["spring"]);
        Assert.False(campaign.ApplyChoice("spring", "keep-water").Success);
        Assert.Equal(35, hero.Gold);
        Assert.Equal(2, hero.Reputation);
    }

    [Fact]
    public void ApplyChoice_GrantsTroopsToTheExistingArmyOnce()
    {
        var hero = new HeroModel("morven", "Морвен", startingGold: 55, factionId: "undead");
        var yard = new RecruitmentSite("yard", [new RecruitmentOffer("undead.utburd", 1, 10)]);
        Assert.True(new EconomyRules().TryRecruit(hero, yard, "undead.utburd", 5).Success);
        var quest = new Quest("watch", "Караул", [
            new QuestChoice("raise", "Поднять смену", 0, -1, grantedArmy: [
                new EncounterTroop("undead.utburd", 3), new EncounterTroop("undead.vetala", 2)])
        ]);
        var campaign = new Campaign(hero, [quest]);

        var result = campaign.ApplyChoice("watch", "raise");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, hero.Army.Stacks.Count);
        Assert.Equal(8, hero.Army.Stacks.Single(stack => stack.UnitTypeId == "undead.utburd").Count);
        Assert.Equal(2, hero.Army.Stacks.Single(stack => stack.UnitTypeId == "undead.vetala").Count);
        Assert.Equal(-1, hero.Reputation);
        Assert.False(campaign.ApplyChoice("watch", "raise").Success);
        Assert.Equal(8, hero.Army.Stacks.Single(stack => stack.UnitTypeId == "undead.utburd").Count);
    }

    [Fact]
    public void ApplyChoice_RejectsGrantedStackThatWouldExceedArmyCapacityAtomically()
    {
        var hero = new HeroModel("morven", "Морвен", startingGold: 55, factionId: "undead");
        var unitIds = new[] { "undead.utburd", "undead.silat", "undead.vetala", "undead.nachzehrer", "undead.asura-preta" };
        var yard = new RecruitmentSite("yard", unitIds.Select(unitId => new RecruitmentOffer(unitId, 1, 1)));
        var economy = new EconomyRules();
        foreach (var unitId in unitIds)
            Assert.True(economy.TryRecruit(hero, yard, unitId, 1).Success);
        var quest = new Quest("watch", "Караул", [
            new QuestChoice("raise", "Поднять смену", 25, 1,
                grantedArmy: [new EncounterTroop("undead.extra", 1)])
        ]);
        var campaign = new Campaign(hero, [quest], [yard]);

        var result = campaign.ApplyChoice("watch", "raise");

        Assert.False(result.Success);
        Assert.Equal(50, hero.Gold);
        Assert.Equal(0, hero.Reputation);
        Assert.Empty(campaign.CompletedQuestIds);
        Assert.Equal(5, hero.Army.Stacks.Count);
    }

    [Fact]
    public void ApplyChoice_RejectsQuestBeforeItsRequiredEncounterWithoutChangingState()
    {
        var hero = new HeroModel("edric", "Эдрик", startingGold: 50, factionId: "human");
        var quest = new Quest("archive-choice", "Старая таможня", [
            new QuestChoice("stand-with-people", "Остаться с людьми", 10, 1)
        ]);
        var encounter = new CampaignEncounter("north-ford", "north-ford", "Северный брод", 1,
            [new EncounterTroop("undead.utburd", 1)], 0, 0, "undead");
        var progression = new CampaignProgressionRules(questRequirements:
            new Dictionary<string, CampaignAccessRequirement>
            {
                [quest.Id] = new([encounter.Id])
            });
        var campaign = new Campaign(hero, [quest], encounters: [encounter], progression: progression);

        var result = campaign.ApplyChoice(quest.Id, "stand-with-people");

        Assert.False(result.Success);
        Assert.False(campaign.CanAccessQuest(quest.Id));
        Assert.Empty(campaign.CompletedQuestIds);
        Assert.Equal(50, hero.Gold);
        Assert.Equal("human", hero.FactionId);
        Assert.Empty(hero.Army.Stacks);
    }

    [Fact]
    public void ApplyChoice_ReplacesFactionAndArmyAsOneBranchEffect()
    {
        var hero = new HeroModel("edric", "Эдрик", startingGold: 50, factionId: "human");
        var quest = new Quest("archive-choice", "Старая таможня", [
            new QuestChoice("raise-the-drowned", "Поднять погибших", 0, -2,
                factionId: "undead", replacementArmy: [new EncounterTroop("undead.utburd", 6)])
        ]);
        var campaign = new Campaign(hero, [quest]);

        var result = campaign.ApplyChoice(quest.Id, "raise-the-drowned");

        Assert.True(result.Success, result.Message);
        Assert.Equal("undead", hero.FactionId);
        Assert.Equal(-2, hero.Reputation);
        var stack = Assert.Single(hero.Army.Stacks);
        Assert.Equal("undead.utburd", stack.UnitTypeId);
        Assert.Equal(6, stack.Count);
        Assert.Equal("raise-the-drowned", campaign.SelectedChoiceIds[quest.Id]);
    }

    [Fact]
    public void ApplyChoice_FailedBranchCostDoesNotPartiallyReplaceArmyOrFaction()
    {
        var hero = new HeroModel("edric", "Эдрик", startingGold: 5, factionId: "human");
        var quest = new Quest("archive-choice", "Старая таможня", [
            new QuestChoice("raise-the-drowned", "Поднять погибших", -10, -2,
                factionId: "undead", replacementArmy: [new EncounterTroop("undead.utburd", 6)])
        ]);
        var campaign = new Campaign(hero, [quest]);

        var result = campaign.ApplyChoice(quest.Id, "raise-the-drowned");

        Assert.False(result.Success);
        Assert.Equal("human", hero.FactionId);
        Assert.Equal(5, hero.Gold);
        Assert.Equal(0, hero.Reputation);
        Assert.Empty(hero.Army.Stacks);
        Assert.Empty(campaign.CompletedQuestIds);
    }

    [Fact]
    public void RecruitmentAccess_FollowsCurrentBranchAndKeepsExplicitMixedSites()
    {
        var humanSite = new RecruitmentSite("citadel", [new RecruitmentOffer("human.militia", 8, 10)], "human");
        var undeadSite = new RecruitmentSite("west-bank", [new RecruitmentOffer("undead.utburd", 6, 8)], "undead");
        var humanMixedSite = new RecruitmentSite("human-mixed", [
            new RecruitmentOffer("human.militia", 8, 10), new RecruitmentOffer("undead.utburd", 6, 8)
        ], "human", allowForeignUnits: true);
        var undeadMixedSite = new RecruitmentSite("undead-mixed", [
            new RecruitmentOffer("undead.utburd", 6, 8), new RecruitmentOffer("human.militia", 8, 10)
        ], "undead", allowForeignUnits: true);
        var branch = new Quest("archive", "Архив", [
            new QuestChoice("raise-dead", "Поднять погибших", 0, -1, "undead",
                [new EncounterTroop("undead.utburd", 3)])
        ]);
        var campaign = new Campaign(new HeroModel("edric", "Эдрик", factionId: "human"), [branch],
            [humanSite, undeadSite, humanMixedSite, undeadMixedSite]);

        Assert.True(campaign.CanAccessRecruitmentSite("citadel"));
        Assert.False(campaign.CanAccessRecruitmentSite("west-bank"));
        Assert.True(campaign.CanAccessRecruitmentSite("human-mixed"));
        Assert.True(campaign.CanAccessRecruitmentSite("undead-mixed"));
        Assert.True(campaign.ApplyChoice("archive", "raise-dead").Success);
        Assert.False(campaign.CanAccessRecruitmentSite("citadel"));
        Assert.True(campaign.CanAccessRecruitmentSite("west-bank"));
        Assert.False(campaign.CanAccessRecruitmentSite("human-mixed"));
        Assert.False(campaign.CanAccessRecruitmentSite("undead-mixed"));
    }

    [Fact]
    public void IsUnlocked_TracksTheSelectedBranchChoice()
    {
        var hero = new HeroModel("edric", "Эдрик", factionId: "human");
        var quest = new Quest("archive-choice", "Старая таможня", [
            new QuestChoice("stand-with-people", "Остаться с людьми", 0, 0),
            new QuestChoice("raise-the-drowned", "Поднять погибших", 0, -2,
                factionId: "undead", replacementArmy: [new EncounterTroop("undead.utburd", 6)])
        ]);
        var progression = new CampaignProgressionRules(choiceUnlockRequirements:
            new Dictionary<string, CampaignAccessRequirement>
            {
                ["human-route"] = new([], quest.Id, "stand-with-people"),
                ["undead-route"] = new([], quest.Id, "raise-the-drowned")
            });
        var campaign = new Campaign(hero, [quest], progression: progression);

        Assert.False(campaign.IsUnlocked("human-route"));
        Assert.False(campaign.IsUnlocked("undead-route"));
        Assert.True(campaign.ApplyChoice(quest.Id, "raise-the-drowned").Success);

        Assert.False(campaign.IsUnlocked("human-route"));
        Assert.True(campaign.IsUnlocked("undead-route"));
    }

    [Fact]
    public void IsVictory_RecognizesEitherFinalEncounter()
    {
        var encounters = new[]
        {
            new CampaignEncounter("human-finale", "human-finale", "У некрополя", 1,
                [new EncounterTroop("undead.utburd", 1)], 0, 0, "undead"),
            new CampaignEncounter("undead-finale", "undead-finale", "У цитадели", 2,
                [new EncounterTroop("human.militia", 1)], 0, 0, "human")
        };
        var progression = new CampaignProgressionRules(victoryEncounterIds: ["human-finale", "undead-finale"]);
        var campaign = new Campaign(new HeroModel("edric", "Эдрик", factionId: "human"), [],
            encounters: encounters, progression: progression);

        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["human-finale"], false)));

        Assert.True(campaign.IsVictory);
        Assert.False(campaign.CanAccessEncounter("undead-finale"));
    }

    [Fact]
    public void FinaleQuest_DefersVictoryUntilPlayerChoosesAnEnding()
    {
        var finale = new CampaignEncounter("last-grove", "last-grove", "Роща", 1,
            [new EncounterTroop("flora.sprout", 1)], 0, 0, "flora");
        var resolution = new Quest("final-resolution", "Пепел и ключи", [
            new QuestChoice("deal", "Заключить сделку", 0, 0),
            new QuestChoice("execute", "Казнить Лиару", 0, -1)
        ]);
        var progression = new CampaignProgressionRules(victoryEncounterId: "last-grove",
            victoryQuestId: "final-resolution");
        var campaign = new Campaign(new HeroModel("morven", "Морвен", factionId: "undead"), [resolution],
            encounters: [finale], progression: progression);

        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["last-grove"], false)));

        Assert.True(campaign.IsFinalePending);
        Assert.False(campaign.IsVictory);
        Assert.True(campaign.CanAccessQuest("final-resolution"));
        Assert.False(campaign.CanAccessEncounter("last-grove"));
        Assert.True(campaign.ApplyChoice("final-resolution", "deal").Success);
        Assert.True(campaign.IsVictory);
        Assert.False(campaign.IsFinalePending);
    }

    [Fact]
    public void ProgressionRules_RejectChoiceUnlockDependenciesThatCouldCycle()
    {
        var requirements = new Dictionary<string, CampaignAccessRequirement>
        {
            ["route-a"] = new([], "quest", "choice", ["route-b"]),
            ["route-b"] = new([], "quest", "choice", ["route-a"])
        };

        Assert.Throws<ArgumentException>(() => new CampaignProgressionRules(
            choiceUnlockRequirements: requirements));
    }

    [Fact]
    public void TryRestoreProgress_RejectsTwoCompletedFinalesWithoutChangingState()
    {
        var encounters = new[]
        {
            new CampaignEncounter("human-finale", "human-finale", "У некрополя", 1,
                [new EncounterTroop("undead.utburd", 1)], 0, 0, "undead"),
            new CampaignEncounter("undead-finale", "undead-finale", "У цитадели", 2,
                [new EncounterTroop("human.militia", 1)], 0, 0, "human")
        };
        var progression = new CampaignProgressionRules(victoryEncounterIds: ["human-finale", "undead-finale"]);
        var campaign = new Campaign(new HeroModel("edric", "Эдрик", factionId: "human"), [],
            encounters: encounters, progression: progression);

        Assert.False(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["human-finale", "undead-finale"], false)));

        Assert.Empty(campaign.CompletedEncounterIds);
        Assert.False(campaign.IsVictory);
    }

    [Fact]
    public void ApplyChoice_UnknownQuestOrChoice_ReturnsFailureWithoutChanges()
    {
        var hero = new HeroModel("hero", "Hero", startingGold: 10);
        var campaign = new Campaign(hero,
            new[] { new Quest("quest", "Quest", new[] { new QuestChoice("choice", "Choice", 50, 1) }) });

        Assert.False(campaign.ApplyChoice("missing", "choice").Success);
        Assert.False(campaign.ApplyChoice("quest", "missing").Success);
        Assert.Equal(10, hero.Gold);
        Assert.Equal(0, hero.Reputation);
    }

    [Fact]
    public void ApplyChoice_CannotSpendMoreGoldThanHeroHas_AndQuestRemainsAvailable()
    {
        var hero = new HeroModel("hero", "Hero", startingGold: 5);
        var quest = new Quest("toll", "Bridge toll", new[]
        {
            new QuestChoice("pay", "Pay the toll", goldChange: -10, reputationChange: 2),
            new QuestChoice("refuse", "Refuse the toll", goldChange: 0, reputationChange: -1)
        });
        var campaign = new Campaign(hero, new[] { quest });

        Assert.False(campaign.ApplyChoice("toll", "pay").Success);
        Assert.Empty(campaign.CompletedQuestIds);
        Assert.Equal(5, hero.Gold);
        Assert.Equal(0, hero.Reputation);
        Assert.True(campaign.ApplyChoice("toll", "refuse").Success);
    }

    [Fact]
    public void CompletedQuestIds_ReturnsSnapshotThatCannotChangeCampaignState()
    {
        var hero = new HeroModel("hero", "Hero");
        var campaign = new Campaign(hero, new[]
        {
            new Quest("test", "Test", new[] { new QuestChoice("done", "Done", 0, 0) })
        });
        campaign.ApplyChoice("test", "done");
        var snapshot = (HashSet<string>)campaign.CompletedQuestIds;

        snapshot.Clear();

        Assert.False(campaign.ApplyChoice("test", "done").Success);
        Assert.Contains("test", campaign.CompletedQuestIds);
    }
}
