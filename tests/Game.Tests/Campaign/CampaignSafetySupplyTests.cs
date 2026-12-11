using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.Persistence;
using Xunit;
using HeroModel = Game.Core.Characters.Hero;

namespace Game.Tests.Campaigns;

public sealed class CampaignSafetySupplyTests
{
    [Fact]
    public void StartingEscortWinsTheFiveStackNorthernBattleWithoutFreeReinforcements()
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        Apply(campaign, "citadel-briefing", "begin");
        var point = definition.Map.PointsOfInterest.Single(point => point.Id == "silent-ford");
        var before = campaign.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)).ToArray();

        var start = campaign.TryStartEncounter(point, point.Coordinate, units);

        Assert.True(start.Success, start.Message);
        Assert.Equal(before, campaign.Hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        SimulateBattle(start.Session!.Battle);
        Assert.Equal(BattleSide.Player, start.Session.Battle.Winner);
    }

    public static IEnumerable<object[]> MandatoryBattleScenarios()
    {
        string[] humanUnits = ["human.militia", "human.longbow", "human.banner-knight", "human.order-hunter",
            "human.inquisitor"];
        string[] undeadUnits = ["undead.utburd", "undead.silat", "undead.vetala", "undead.asura-preta",
            "undead.nachzehrer"];
        foreach (var (encounterId, factionId, unitIds) in new[]
                 {
                     ("silent-ford", "human", humanUnits),
                     ("western-necropolis", "human", humanUnits),
                     ("dam-guard", "undead", undeadUnits),
                     ("citadel-archive", "undead", undeadUnits)
                 })
        foreach (var unitId in unitIds)
        foreach (var stockEmpty in new[] { false, true })
            yield return [encounterId, factionId, unitId, stockEmpty];
    }

    [Theory]
    [MemberData(nameof(MandatoryBattleScenarios))]
    public void MandatoryBattleSafetyArmyWinsFromOneSurvivorWithoutAffordablePurchases(
        string encounterId, string factionId, string survivorUnitId, bool stockEmpty)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        Apply(campaign, "citadel-briefing", "begin");
        if (encounterId != "silent-ford")
        {
            Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
            Apply(campaign, "bell-house", "take-testimony");
            if (factionId == "human")
            {
                Apply(campaign, "old-customs", "stand-with-living");
            }
            else
            {
                Apply(campaign, "old-customs", "raise-watch");
                Apply(campaign, "dam-approach", "mark-crossing");
                if (encounterId == "citadel-archive")
                    Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford", "dam-guard"], false)));
            }
        }

        var point = definition.Map.PointsOfInterest.Single(candidate => candidate.Id == encounterId);
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, point.Coordinate) with
        {
            Gold = stockEmpty ? 10_000 : 0,
            Army = [new SavedTroopStack(survivorUnitId, 1)],
            RecruitmentStocks = stockEmpty
                ? campaign.GetRecruitmentStockSnapshot().Select(stock => stock with
                    { RemainingStock = 0, BattlesUntilRestock = 0 }).ToArray()
                : campaign.GetRecruitmentStockSnapshot()
        };
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        var start = restored.TryStartEncounter(point, point.Coordinate, units);

        Assert.True(start.Success, start.Message);
        Assert.Contains("Emergency supplies", start.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(HasAtLeastSafetyArmy(restored, encounterId));
        SimulateBattle(start.Session!.Battle);
        Assert.Equal(BattleSide.Player, start.Session.Battle.Winner);

        static bool HasAtLeastSafetyArmy(Campaign state, string encounterId)
        {
            var encounter = state.Encounters.Single(item => item.Id == encounterId);
            return encounter.SafetyArmy.All(target => state.Hero.Army.Stacks.Any(stack =>
                stack.UnitTypeId == target.UnitTypeId && stack.Count >= target.Count));
        }
    }

    [Theory]
    [InlineData("silent-ford")]
    [InlineData("western-necropolis")]
    [InlineData("dam-guard")]
    [InlineData("citadel-archive")]
    public void HumanCampaignDeclaresAndAppliesMinimumSafetyArmyWhenRecruitmentIsUnaffordable(
        string encounterId)
    {
        var (definition, units) = LoadHumanCampaign();
        var encounter = Assert.Single(definition.Encounters, candidate => candidate.Id == encounterId);
        var factionId = encounterId is "silent-ford" or "western-necropolis" ? "human" : "undead";
        var expectedArmy = encounterId switch
        {
            "silent-ford" => new[]
            {
                ("human.militia", 20), ("human.longbow", 10)
            },
            "western-necropolis" => new[]
            {
                ("human.militia", 14), ("human.longbow", 4), ("human.banner-knight", 1)
            },
            "dam-guard" => new[]
            {
                ("undead.utburd", 2), ("undead.silat", 1), ("undead.vetala", 4)
            },
            "citadel-archive" => new[]
            {
                ("undead.utburd", 4), ("undead.silat", 2), ("undead.vetala", 7),
                ("undead.asura-preta", 1)
            },
            _ => throw new ArgumentOutOfRangeException(nameof(encounterId), encounterId, null)
        };
        Assert.Equal(expectedArmy,
            encounter.SafetyArmy.Select(troop => (troop.UnitTypeId, troop.Count)));

        var hero = new HeroModel("edric", "Эдрик", startingGold: 1, factionId: factionId);
        var survivorId = factionId == "human" ? "human.militia" : "undead.utburd";
        var recruit = new RecruitmentSite("spent", [new RecruitmentOffer(survivorId, 1, 1)], factionId);
        var economy = new EconomyRules();
        Assert.True(economy.TryRecruit(hero, recruit, survivorId, 1).Success);
        var campaign = new Campaign(hero, [], [recruit], [encounter]);

        var first = campaign.EnsureEncounterSafetySupply(encounterId, units);
        var afterFirst = hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)).ToArray();
        var second = campaign.EnsureEncounterSafetySupply(encounterId, units);

        Assert.True(first.Success, first.Message);
        Assert.True(first.Supplied);
        Assert.True(second.Success, second.Message);
        Assert.False(second.Supplied);
        Assert.Equal(new[] { (survivorId, 1) }
                .Concat(encounter.SafetyArmy.Select(troop => (troop.UnitTypeId, troop.Count)))
                .GroupBy(stack => stack.Item1, StringComparer.Ordinal)
                .Select(group => (group.Key, group.Max(stack => stack.Item2))),
            afterFirst);
        Assert.Equal(afterFirst, hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Equal(0, hero.Gold);
        Assert.Equal(0, recruit.GetOffer(survivorId)!.RemainingStock);
    }

    [Theory]
    [InlineData("human")]
    [InlineData("undead")]
    public void ZeroGoldWithAvailableStockStillReceivesSafetySupply(string factionId)
    {
        var (definition, units) = LoadHumanCampaign();
        var encounterId = factionId == "human" ? "western-necropolis" : "citadel-archive";
        var encounter = definition.Encounters.Single(candidate => candidate.Id == encounterId);
        var survivorId = factionId == "human" ? "human.militia" : "undead.utburd";
        var hero = new HeroModel("edric", "Эдрик", startingGold: 1, factionId: factionId);
        var starter = new RecruitmentSite("starter", [new RecruitmentOffer(survivorId, 1, 1)], factionId);
        Assert.True(new EconomyRules().TryRecruit(hero, starter, survivorId, 1).Success);
        var available = new RecruitmentSite("available", [new RecruitmentOffer(survivorId, 1, 20)], factionId);
        var campaign = new Campaign(hero, [], [available], [encounter]);

        var result = campaign.EnsureEncounterSafetySupply(encounterId, units);

        Assert.True(result.Success, result.Message);
        Assert.True(result.Supplied);
        Assert.Equal(0, hero.Gold);
        Assert.Equal(20, available.GetOffer(survivorId)!.RemainingStock);
    }

    [Theory]
    [InlineData("human")]
    [InlineData("undead")]
    public void SufficientGoldWithEmptyStockReceivesSafetySupply(string factionId)
    {
        var (definition, units) = LoadHumanCampaign();
        var encounterId = factionId == "human" ? "western-necropolis" : "citadel-archive";
        var encounter = definition.Encounters.Single(candidate => candidate.Id == encounterId);
        var survivorId = factionId == "human" ? "human.militia" : "undead.utburd";
        var hero = new HeroModel("edric", "Эдрик", startingGold: 100, factionId: factionId);
        var site = new RecruitmentSite("empty", [new RecruitmentOffer(survivorId, 1, 1)], factionId);
        Assert.True(new EconomyRules().TryRecruit(hero, site, survivorId, 1).Success);
        var campaign = new Campaign(hero, [], [site], [encounter]);
        Assert.True(campaign.TryRestoreRecruitmentStock([new SavedRecruitmentStock("empty", survivorId, 0, 0)]).Success);
        Assert.Equal(99, hero.Gold);

        var result = campaign.EnsureEncounterSafetySupply(encounterId, units);

        Assert.True(result.Success, result.Message);
        Assert.True(result.Supplied);
        Assert.Equal(99, hero.Gold);
        Assert.Equal(0, site.GetOffer(survivorId)!.RemainingStock);
    }

    [Fact]
    public void AffordableRecruitmentPreventsSafetyGrantEvenWhenOtherArmyStacksAreWeak()
    {
        var (definition, units) = LoadHumanCampaign();
        var encounter = definition.Encounters.Single(candidate => candidate.Id == "western-necropolis");
        var hero = new HeroModel("edric", "Эдрик", startingGold: 100, factionId: "human");
        var site = new RecruitmentSite("citadel", [new RecruitmentOffer("human.militia", 1, 20)], "human");
        Assert.True(new EconomyRules().TryRecruit(hero, site, "human.militia", 1).Success);
        var campaign = new Campaign(hero, [], [site], [encounter]);
        var original = hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)).ToArray();

        var result = campaign.EnsureEncounterSafetySupply(encounter.Id, units);

        Assert.True(result.Success, result.Message);
        Assert.False(result.Supplied);
        Assert.Equal(original, hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Equal(99, hero.Gold);
        Assert.Equal(19, site.GetOffer("human.militia")!.RemainingStock);
    }

    [Fact]
    public void EmptyArmyNeverReceivesSafetySupply()
    {
        var (definition, units) = LoadHumanCampaign();
        var encounter = definition.Encounters.Single(candidate => candidate.Id == "western-necropolis");
        var campaign = new Campaign(new HeroModel("edric", "Эдрик", startingGold: 0, factionId: "human"), [], encounters: [encounter]);

        var result = campaign.EnsureEncounterSafetySupply(encounter.Id, units);

        Assert.False(result.Success);
        Assert.False(result.Supplied);
        Assert.Empty(campaign.Hero.Army.Stacks);
    }

    [Fact]
    public void EncounterSafetyPreviewMatchesTheBattleArmyWithoutGrantingSuppliesEarly()
    {
        var (definition, units) = LoadHumanCampaign();
        var encounter = definition.Encounters.Single(candidate => candidate.Id == "western-necropolis");
        var point = new Game.Core.World.WorldPointOfInterest("western-necropolis", "encounter", "Necropolis", new(0, 0));
        var hero = new HeroModel("edric", "Эдрик", startingGold: 1, factionId: "human");
        var starter = new RecruitmentSite("starter", [new RecruitmentOffer("human.militia", 1, 1)], "human");
        Assert.True(new EconomyRules().TryRecruit(hero, starter, "human.militia", 1).Success);
        var campaign = new Campaign(hero, [], encounters: [encounter]);

        var preview = campaign.PreviewEncounterSafetySupply(encounter.Id, units, point.Coordinate);

        Assert.True(preview.Success, preview.Message);
        Assert.True(preview.WillSupply);
        Assert.Equal(new[] { ("human.militia", 1) }, hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
        Assert.Contains(preview.Army, troop => troop.UnitTypeId == "human.banner-knight" && troop.Count == 1);
        var started = campaign.TryStartEncounter(point, point.Coordinate, units);
        Assert.True(started.Success, started.Message);
        Assert.Equal(preview.Army.Select(troop => (troop.UnitTypeId, troop.Count)),
            hero.Army.Stacks.Select(stack => (stack.UnitTypeId, stack.Count)));
    }

    private static (CampaignDefinition Definition, UnitCatalog Units) LoadHumanCampaign()
    {
        var content = Path.Combine(AppContext.BaseDirectory, "content");
        var catalogResult = UnitCatalog.Load(Path.Combine(content, "units", "units.json"));
        Assert.True(catalogResult.Success, string.Join(Environment.NewLine, catalogResult.Errors.Select(error => error.Message)));
        var units = Assert.IsType<UnitCatalog>(catalogResult.Catalog);
        var campaignResult = new CampaignLoader(units).Load(Path.Combine(content, "campaigns", "human-01.json"));
        Assert.True(campaignResult.Success,
            string.Join(Environment.NewLine, campaignResult.Errors.Select(error => error.Message)));
        var definition = Assert.IsType<CampaignDefinition>(campaignResult.Definition);
        return (definition, units);
    }

    private static void Apply(Campaign campaign, string questId, string choiceId)
    {
        var result = campaign.ApplyChoice(questId, choiceId);
        Assert.True(result.Success, result.Message);
    }

    private static void SimulateBattle(Battle battle)
    {
        var ai = new BattleAi();
        battle.StartRound();
        for (var step = 0; step < 10_000 && !battle.IsFinished; step++)
        {
            if (battle.ActiveUnit is not { } active)
            {
                battle.StartRound();
                continue;
            }
            var action = ai.ChooseAction(battle, active.Id);
            var applied = action.Type switch
            {
                BattleActionType.Move => battle.Move(active.Id, action.Destination!.Value),
                BattleActionType.Attack => battle.Attack(active.Id, action.TargetId!),
                BattleActionType.Heal => battle.TryHeal(active.Id, action.TargetId!),
                _ => EndActivation()
            };
            Assert.True(applied, $"AI action {action.Type} was rejected for {active.Id}.");

            bool EndActivation()
            {
                battle.EndActivation();
                return true;
            }
        }
        Assert.True(battle.IsFinished, "The battle did not finish within 10,000 AI actions.");
    }
}
