using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.Persistence;
using Game.MonoGame;
using HeroModel = Game.Core.Characters.Hero;
using Xunit;

namespace Game.Tests.Campaigns;

public sealed class CampaignFlowTests
{
    [Fact]
    public void CampaignStartsWithStoryArmyAndCapturePartyUsesNormalGoldAndStock()
    {
        var (definition, _) = Load();
        var campaign = definition.CreateGameState();
        Assert.Equal(new[] { ("flora.thorn-guard", 12), ("flora.sprout", 3) },
            campaign.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        CampaignCaptureSetup.RecruitParty(campaign);
        Assert.Equal(72, campaign.Hero.Gold);
        Assert.Equal(2, campaign.Hero.Army.Stacks.Count);
        Assert.Equal(10, campaign.RecruitmentSites.Single(site => site.Id == "starting-clearing")
            .GetOffer("flora.thorn-guard")!.RemainingStock);
        Assert.Equal(2, definition.CreateGameState().Hero.Army.Stacks.Count);
    }

    [Fact]
    public void HireFightReturnAppliesRealSurvivorsAndRewardOnce()
    {
        var (definition, units) = Load();
        var campaign = definition.CreateGameState();
        CampaignCaptureSetup.RecruitParty(campaign);
        var encounter = campaign.Encounters.Single(candidate => candidate.Id == "optional-patrol");
        var point = definition.Map.PointsOfInterest.Single(poi => poi.Id == encounter.PointOfInterestId);
        var session = campaign.TryStartEncounter(point, point.Coordinate, units).Session!;
        var starting = campaign.Hero.Army.Stacks.ToDictionary(stack => stack.UnitTypeId, stack => stack.Count);
        BattleCaptureSetup.Advance(session.Battle, BattleCaptureStage.Result);
        Assert.Equal(BattleSide.Player, session.Battle.Winner);
        var expected = session.Battle.GetOutcome().SurvivingPlayerStacks.ToDictionary(stack => stack.UnitTypeId, stack => stack.Count);
        Assert.True(campaign.ResolveEncounter(session).Success);
        Assert.Equal(117, campaign.Hero.Gold);
        Assert.Equal(65, campaign.Hero.Experience);
        Assert.Contains(encounter.Id, campaign.CompletedEncounterIds);
        foreach (var stack in campaign.Hero.Army.Stacks)
        {
            Assert.Equal(expected[stack.UnitTypeId], stack.Count);
            Assert.True(stack.Count <= starting[stack.UnitTypeId]);
        }
        Assert.Equal(expected.Count, campaign.Hero.Army.Stacks.Count);
        Assert.False(campaign.ResolveEncounter(session).Success);
        Assert.False(campaign.TryStartEncounter(point, point.Coordinate, units).Success);
        Assert.Equal(117, campaign.Hero.Gold);
    }

    [Theory]
    [InlineData("artifact-ash-quest", "artifact-ash", 75)]
    [InlineData("artifact-spore-quest", "artifact-spore", 90)]
    public void ArtifactRewardIsGrantedByWinningEncounterNotByChoosingIt(string questId, string encounterId,
        int expectedGold)
    {
        var (definition, _) = Load();
        var campaign = definition.CreateGameState();
        var startingGold = campaign.Hero.Gold;

        var choice = campaign.ApplyChoice(questId, "claim");

        Assert.True(choice.Success, choice.Message);
        Assert.Equal(startingGold, campaign.Hero.Gold);
        Assert.Equal(expectedGold, campaign.Encounters.Single(encounter => encounter.Id == encounterId).GoldReward);
        if (encounterId == "artifact-spore")
            Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["plants-pasture-battle", "burned-forest", "mountain-outpost", "mushroom-outpost"], false)));
        Assert.True(campaign.CanAccessEncounter(encounterId));
    }

    [Fact]
    public void CampaignSaveRestoresChoicePositionArmyAndRecruitmentStock()
    {
        var (definition, units) = Load();
        var campaign = definition.CreateGameState();
        var start = definition.Map.StartPosition!.Value;
        Assert.True(campaign.ApplyChoice("guide-introduction", "begin").Success);
        var site = campaign.RecruitmentSites.Single(candidate => candidate.Id == "starting-clearing");
        var economy = new Game.Core.Economy.EconomyRules();
        Assert.True(economy.TryRecruit(campaign.Hero, site, "flora.thorn-guard", 1).Success);
        campaign.Hero.ChangeReputation(1);
        campaign.Hero.GainExperience(115);
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, start);

        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
        Assert.Equal(campaign.Hero.Gold, restored.Hero.Gold);
        Assert.Equal(campaign.Hero.Reputation, restored.Hero.Reputation);
        Assert.Equal(campaign.Hero.Level, restored.Hero.Level);
        Assert.Equal(campaign.Hero.Experience, restored.Hero.Experience);
        Assert.Equal(campaign.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)),
            restored.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Equal(campaign.SelectedChoiceIds, restored.SelectedChoiceIds);
        Assert.Equal(17, restored.RecruitmentSites.Single(candidate => candidate.Id == "starting-clearing")
            .GetOffer("flora.thorn-guard")!.RemainingStock);
    }

    [Fact]
    public void CampaignSaveRejectsCompletedEncountersWithUnmetPrerequisites()
    {
        var (definition, units) = Load();
        var save = definition.CreateGameState()
            .CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value) with
        {
            CompletedEncounterIds = ["final-landing"]
        };

        var restored = definition.CreateGameState();

        Assert.False(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error));
        Assert.Contains("progression", error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(restored.CompletedEncounterIds);
    }

    [Fact]
    public void CampaignSaveRejectsSimultaneousVictoryAndDefeat()
    {
        var (definition, units) = Load();
        var save = definition.CreateGameState()
            .CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value) with
        {
            Army = [],
            CompletedQuestIds = ["pasture-choice"],
            SelectedChoices = [new SavedQuestChoice("pasture-choice", "refuse")],
            CompletedEncounterIds = ["farmers-pasture-battle", "burned-forest", "mountain-outpost",
                "mushroom-outpost", "final-landing"],
            IsDefeated = true
        };
        var restored = definition.CreateGameState();

        Assert.False(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error));
        Assert.Contains("victory", error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(restored.CompletedEncounterIds);
        Assert.False(restored.IsDefeated);
    }

    [Fact]
    public void FactionTransitionSave_RoundTripsNewArmyAndRejectsTamperedOrEmptyArmyAtomically()
    {
        var (definition, units) = Load();
        var position = definition.Map.StartPosition!.Value;
        var source = CreateTransitionCampaign(startingHumanArmy: true);
        Assert.True(source.ApplyChoice("archive", "raise-dead").Success);
        Assert.False(source.CanAccessRecruitmentSite("human-mixed"));
        Assert.False(source.CanAccessRecruitmentSite("undead-mixed"));
        Assert.True(source.CanAccessRecruitmentSite("undead-pure"));
        var save = source.CreateSave("human-fixture", definition.Map.Id, position);

        var restored = CreateTransitionCampaign(startingHumanArmy: true);
        Assert.True(restored.TryRestoreSave(save, "human-fixture", "human", definition.Map, units, out var error), error);
        Assert.Equal("undead", restored.Hero.FactionId);
        Assert.Equal(new[] { ("undead.utburd", 3) },
            restored.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));

        var tampered = save with { Army = [new SavedTroopStack("human.militia", 2)] };
        var rejected = CreateTransitionCampaign(startingHumanArmy: true);
        var originalArmy = rejected.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)).ToArray();
        Assert.False(rejected.TryRestoreSave(tampered, "human-fixture", "human", definition.Map, units, out _));
        Assert.Equal("human", rejected.Hero.FactionId);
        Assert.Equal(originalArmy, rejected.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Empty(rejected.CompletedQuestIds);

        var empty = save with { Army = [] };
        var emptyRejected = CreateTransitionCampaign(startingHumanArmy: true);
        Assert.False(emptyRejected.TryRestoreSave(empty, "human-fixture", "human", definition.Map, units, out _));
        Assert.Equal("human", emptyRejected.Hero.FactionId);
        Assert.Equal(originalArmy, emptyRejected.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
    }

    [Fact]
    public void EmptyStartingArmySave_RemainsValidBeforeOptionalFactionTransition()
    {
        var (definition, units) = Load();
        var source = CreateTransitionCampaign(startingHumanArmy: false);
        var save = source.CreateSave("human-fixture", definition.Map.Id, definition.Map.StartPosition!.Value);

        var restored = CreateTransitionCampaign(startingHumanArmy: false);

        Assert.True(restored.TryRestoreSave(save, "human-fixture", "human", definition.Map, units, out var error), error);
        Assert.Empty(restored.Hero.Army.Stacks);
        Assert.False(restored.IsDefeated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CampaignSave_RejectsEventsThatRequireACompletedFinale(bool eventIsQuest)
    {
        var (definition, units) = Load();
        var laterQuest = new Quest("after-finale", "После финала", [
            new QuestChoice("continue", "Продолжить", 0, 0)
        ]);
        var encounters = new List<CampaignEncounter>
        {
            new("finale", "finale-point", "Финал", 1, [new("undead.utburd", 1)], 0, 0, "undead")
        };
        var encounterRequirements = new Dictionary<string, CampaignAccessRequirement>();
        var questRequirements = new Dictionary<string, CampaignAccessRequirement>();
        if (eventIsQuest)
            questRequirements[laterQuest.Id] = new(["finale"]);
        else
        {
            encounters.Add(new CampaignEncounter("after-finale-battle", "after-finale-point", "После финала", 2,
                [new("human.militia", 1)], 0, 0, "human"));
            encounterRequirements["after-finale-battle"] = new(["finale"]);
        }
        var campaign = CreateHistoryCampaign(laterQuest, encounters, encounterRequirements, questRequirements);
        var save = campaign.CreateSave("history-fixture", definition.Map.Id,
            definition.Map.StartPosition!.Value) with
        {
            CompletedEncounterIds = eventIsQuest ? ["finale"] : ["finale", "after-finale-battle"],
            CompletedBattleCount = eventIsQuest ? 1 : 2,
            CompletedQuestIds = eventIsQuest ? [laterQuest.Id] : [],
            SelectedChoices = eventIsQuest ? [new SavedQuestChoice(laterQuest.Id, "continue")] : []
        };
        var restored = CreateHistoryCampaign(laterQuest, encounters, encounterRequirements, questRequirements);

        Assert.False(restored.TryRestoreSave(save, "history-fixture", "human", definition.Map, units, out var error));
        Assert.Contains("progression", error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(restored.CompletedEncounterIds);
        Assert.Empty(restored.CompletedQuestIds);
    }

    [Fact]
    public void SporeArtifactUsesTheMushroomRouteUnlock()
    {
        var (definition, _) = Load();
        var artifact = definition.Map.PointsOfInterest.Single(point => point.Id == "artifact-spore");

        Assert.Equal("fungus-route", definition.Map.GetTile(artifact.Coordinate)!.RequiredUnlock);
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("artifact-spore-quest", "claim").Success);
        Assert.False(campaign.CanAccessEncounter("artifact-spore"));
    }

    private static (CampaignDefinition, UnitCatalog) Load()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        return (new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!, units);
    }

    private static Campaign CreateTransitionCampaign(bool startingHumanArmy)
    {
        var hero = new HeroModel("edric", "Эдрик", startingGold: 100, factionId: "human");
        if (startingHumanArmy)
            Assert.True(new EconomyRules().TryRecruit(hero,
                new RecruitmentSite("fixture", [new RecruitmentOffer("human.militia", 1, 4)], "human"),
                "human.militia", 4).Success);
        return new Campaign(hero, [new Quest("archive", "Архив", [
            new QuestChoice("raise-dead", "Поднять погибших", 0, -1, "undead",
                [new EncounterTroop("undead.utburd", 3)])
        ])], [
            new RecruitmentSite("human-mixed", [new RecruitmentOffer("human.militia", 1, 4),
                new RecruitmentOffer("undead.utburd", 1, 4)], "human", allowForeignUnits: true),
            new RecruitmentSite("undead-mixed", [new RecruitmentOffer("undead.utburd", 1, 4),
                new RecruitmentOffer("human.militia", 1, 4)], "undead", allowForeignUnits: true),
            new RecruitmentSite("undead-pure", [new RecruitmentOffer("undead.utburd", 1, 4)], "undead")
        ], progression: new CampaignProgressionRules(defeatOnArmyWipe: true));
    }

    private static Campaign CreateHistoryCampaign(Quest quest, IReadOnlyList<CampaignEncounter> encounters,
        IReadOnlyDictionary<string, CampaignAccessRequirement> encounterRequirements,
        IReadOnlyDictionary<string, CampaignAccessRequirement> questRequirements) => new(
        new HeroModel("edric", "Эдрик", factionId: "human"), [quest], encounters: encounters,
        progression: new CampaignProgressionRules(encounterRequirements: encounterRequirements,
            questRequirements: questRequirements, victoryEncounterId: "finale"));
}
