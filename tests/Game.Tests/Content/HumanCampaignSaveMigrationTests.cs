using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignSaveMigrationTests
{
    private static readonly HashSet<string> NewTierThreeSites =
        ["western-inquisitor-recruitment", "dam-asura-recruitment"];
    private static readonly HashSet<string> NewTierTwoSites =
        ["human-order-recruitment", "undead-nachzehrer-recruitment"];

    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 3, 3)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 2, 2)]
    [InlineData(1, 3, 0)]
    public void MovingKnightOfferPreservesLegacyStockTimerAndAlreadyRecruitedKnights(
        int contentVersion, int remainingKnights, int battlesUntilRestock)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        SavedTroopStack[] legacyArmy = [new("human.militia", 7), new("human.longbow", 4), new("human.banner-knight", 5)];
        var legacyStocks = save.RecruitmentStocks.Where(stock => !NewTierTwoSites.Contains(stock.SiteId) &&
                (contentVersion > 0 || !NewTierThreeSites.Contains(stock.SiteId)))
            .Select(stock => stock.SiteId == "citadel-recruitment"
                ? stock with { BattlesUntilRestock = battlesUntilRestock }
                : stock)
            .Append(new SavedRecruitmentStock("citadel-recruitment", "human.banner-knight", remainingKnights,
                battlesUntilRestock))
            .Append(new SavedRecruitmentStock("west-bank-recruitment", "undead.vetala", 3, 0))
            .Append(new SavedRecruitmentStock("dam-recruitment", "undead.vetala", 3, 0)).ToArray();
        var legacy = save with { CampaignContentVersion = contentVersion, ProgressionContentVersion = contentVersion,
            Army = legacyArmy, RecruitmentStocks = legacyStocks };
        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        var migrated = restored.CreateSave(definition.Id, definition.Map.Id, legacy.HeroPosition);
        Assert.Equal(5, migrated.CampaignContentVersion);
        Assert.Equal(contentVersion, migrated.ProgressionContentVersion);
        Assert.Equal(legacyArmy, migrated.Army);
        Assert.DoesNotContain(migrated.RecruitmentStocks, stock => stock.SiteId == "citadel-recruitment" &&
            stock.UnitId == "human.banner-knight");
        Assert.Equal(new SavedRecruitmentStock("human-order-recruitment", "human.banner-knight", remainingKnights,
            battlesUntilRestock), Assert.Single(migrated.RecruitmentStocks, stock =>
            stock.SiteId == "human-order-recruitment" && stock.UnitId == "human.banner-knight"));
        Assert.Equal(battlesUntilRestock, Assert.Single(migrated.RecruitmentStocks, stock =>
            stock.SiteId == "human-order-recruitment" && stock.UnitId == "human.order-hunter").BattlesUntilRestock);
        Assert.Equal(2, Assert.Single(migrated.RecruitmentStocks, stock =>
            stock.SiteId == "undead-nachzehrer-recruitment" && stock.UnitId == "undead.nachzehrer").RemainingStock);
        Assert.True(definition.CreateGameState().TryRestoreSave(migrated, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out error), error);
    }

    [Fact]
    public void MissingLegacyBattleClockDoesNotResetTheExistingMovedKnightCountdown()
    {
        var (definition, units) = LoadHumanCampaign();
        var legacy = CreateLegacySave(definition.CreateGameState(), definition, removeExistingStock: false);
        legacy = legacy with
        {
            CompletedBattleCount = null,
            RecruitmentStocks = legacy.RecruitmentStocks.Select(stock => stock.SiteId == "citadel-recruitment"
                ? stock with { RemainingStock = stock.UnitId == "human.banner-knight" ? 1 : stock.RemainingStock,
                    BattlesUntilRestock = 2 }
                : stock).ToArray()
        };
        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        Assert.Equal(2, restored.RecruitmentSites.Single(site => site.Id == "human-order-recruitment").BattlesUntilRestock);
        Assert.Equal(1, restored.RecruitmentSites.Single(site => site.Id == "human-order-recruitment")
            .GetOffer("human.banner-knight")!.RemainingStock);
    }

    [Fact]
    public void CurrentVersionCannotRestoreTheRemovedCitadelKnightOffer()
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        save = save with { RecruitmentStocks = save.RecruitmentStocks.Append(
            new SavedRecruitmentStock("citadel-recruitment", "human.banner-knight", 3)).ToArray() };

        Assert.False(campaign.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out _));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("excess")]
    [InlineData("partial-new-site")]
    public void InvalidLegacyKnightRelocationIsRejectedWithoutCampaignMutation(string invalidKind)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var legacy = CreateLegacySave(campaign, definition, removeExistingStock: false);
        var stocks = legacy.RecruitmentStocks.ToList();
        var index = stocks.FindIndex(stock => stock.SiteId == "citadel-recruitment" && stock.UnitId == "human.banner-knight");
        switch (invalidKind)
        {
            case "missing": stocks.RemoveAt(index); break;
            case "duplicate": stocks.Add(stocks[index]); break;
            case "excess": stocks[index] = stocks[index] with { RemainingStock = 4 }; break;
            default: stocks.Add(new SavedRecruitmentStock("human-order-recruitment", "human.order-hunter", 1)); break;
        }
        var before = campaign.CreateSave(definition.Id, definition.Map.Id, legacy.HeroPosition);

        Assert.False(campaign.TryRestoreSave(legacy with { Gold = 777, RecruitmentStocks = stocks },
            definition.Id, definition.PlayerFactionId, definition.Map, units, out _));

        var after = campaign.CreateSave(definition.Id, definition.Map.Id, legacy.HeroPosition);
        Assert.Equal(before.Gold, after.Gold);
        Assert.Equal(before.Army, after.Army);
        Assert.Equal(before.RecruitmentStocks, after.RecruitmentStocks);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stand-with-living")]
    [InlineData("raise-watch")]
    public void RestoresLegacySaveAndAddsOnlyNewTierThreeStocks(string state)
    {
        var (definition, units) = LoadHumanCampaign();
        var source = definition.CreateGameState();
        if (state != "start") StartBranch(source, state);
        var legacySave = CreateLegacySave(source, definition, removeExistingStock: false);

        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(legacySave, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        var stock = restored.GetRecruitmentStockSnapshot();
        Assert.Equal(4, Assert.Single(stock, item => item.SiteId == "citadel-recruitment" &&
            item.UnitId == "human.militia").RemainingStock);
        Assert.Equal(4, Assert.Single(stock, item => item.SiteId == "western-inquisitor-recruitment" &&
            item.UnitId == "human.inquisitor").RemainingStock);
        Assert.Equal(4, Assert.Single(stock, item => item.SiteId == "dam-asura-recruitment" &&
            item.UnitId == "undead.asura-preta").RemainingStock);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    [InlineData(0, 2)]
    public void VersionFourMergesBothYardsWithoutRestocking(int first, int second)
    {
        var (definition, units) = LoadHumanCampaign();
        var save = definition.CreateGameState().CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var legacy = save with
        {
            CompletedBattleCount = first == 0 ? null : save.CompletedBattleCount,
            CampaignContentVersion = 4,
            ProgressionContentVersion = 4,
            RecruitmentStocks = save.RecruitmentStocks.Select(stock => stock.UnitId switch
            {
                "undead.vetala" => stock with { SiteId = "undead-vetala-recruitment", RemainingStock = 1, BattlesUntilRestock = first },
                "undead.nachzehrer" => stock with { RemainingStock = 0, BattlesUntilRestock = second },
                _ => stock
            }).ToArray()
        };
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
        var yard = restored.RecruitmentSites.Single(site => site.Id == "undead-nachzehrer-recruitment");
        Assert.Equal(Math.Max(first, second), yard.BattlesUntilRestock);
        Assert.Equal(1, yard.GetOffer("undead.vetala")!.RemainingStock);
        Assert.Equal(0, yard.GetOffer("undead.nachzehrer")!.RemainingStock);
    }

    [Fact]
    public void VersionThreeVetalaStockMovesToItsTierTwoSiteWithoutFreeRestock()
    {
        var (definition, units) = LoadHumanCampaign();
        var source = definition.CreateGameState();
        var current = source.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var legacyStocks = current.RecruitmentStocks
            .Where(stock => stock.UnitId != "undead.vetala")
            .Select(stock => stock.SiteId switch
            {
                "west-bank-recruitment" => stock with { BattlesUntilRestock = 2 },
                "dam-recruitment" => stock with { BattlesUntilRestock = 1 },
                _ => stock
            })
            .Append(new SavedRecruitmentStock("west-bank-recruitment", "undead.vetala", 1, 2))
            .Append(new SavedRecruitmentStock("dam-recruitment", "undead.vetala", 2, 1))
            .ToArray();
        var legacy = current with
        {
            CampaignContentVersion = 3,
            ProgressionContentVersion = 3,
            RecruitmentStocks = legacyStocks
        };

        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        var migrated = restored.GetRecruitmentStockSnapshot();
        Assert.DoesNotContain(migrated, stock => stock.UnitId == "undead.vetala" &&
            stock.SiteId is "west-bank-recruitment" or "dam-recruitment");
        var vetala = Assert.Single(migrated, stock => stock.SiteId == "undead-nachzehrer-recruitment" &&
            stock.UnitId == "undead.vetala");
        Assert.Equal(3, vetala.RemainingStock);
        Assert.Equal(2, vetala.BattlesUntilRestock);
        Assert.True(definition.CreateGameState().TryRestoreSave(
            restored.CreateSave(definition.Id, definition.Map.Id, legacy.HeroPosition), definition.Id,
            definition.PlayerFactionId, definition.Map, units, out error), error);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 2)]
    public void MissingLegacyBattleClockPreservesOrStartsRestockForMovedKnightAndVetalaOffers(
        int previousTimer, int expectedTimer)
    {
        var (definition, units) = LoadHumanCampaign();
        var source = definition.CreateGameState();
        var sourceSave = CreateLegacySave(source, definition, removeExistingStock: false);
        var legacy = sourceSave with
        {
            CompletedBattleCount = null,
            RecruitmentStocks = sourceSave.RecruitmentStocks.Select(stock => stock.SiteId switch
                {
                "citadel-recruitment" => stock with
                {
                    RemainingStock = stock.UnitId == "human.banner-knight" ? 1 : stock.RemainingStock,
                    BattlesUntilRestock = previousTimer
                },
                "west-bank-recruitment" => stock with
                {
                    RemainingStock = stock.UnitId == "undead.vetala" ? 1 : stock.RemainingStock,
                    BattlesUntilRestock = previousTimer
                },
                "dam-recruitment" => stock with
                {
                    RemainingStock = stock.UnitId == "undead.vetala" ? 0 : stock.RemainingStock,
                    BattlesUntilRestock = previousTimer
                },
                _ => stock
                }).ToArray()
        };
        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        Assert.Equal(expectedTimer, restored.RecruitmentSites.Single(site =>
            site.Id == "human-order-recruitment").BattlesUntilRestock);
        Assert.Equal(1, restored.RecruitmentSites.Single(site => site.Id == "human-order-recruitment")
            .GetOffer("human.banner-knight")!.RemainingStock);
        Assert.Equal(expectedTimer, restored.RecruitmentSites.Single(site =>
            site.Id == "undead-nachzehrer-recruitment").BattlesUntilRestock);
        Assert.Equal(1, restored.RecruitmentSites.Single(site => site.Id == "undead-nachzehrer-recruitment")
            .GetOffer("undead.vetala")!.RemainingStock);
    }

    [Fact]
    public void CurrentVersionSaveCannotOmitIntroducedRecruitmentStock()
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var node = JsonSerializer.SerializeToNode(save)!.AsObject();
        node[nameof(CampaignSave.RecruitmentStocks)] = JsonSerializer.SerializeToNode(
            save.RecruitmentStocks.Where(stock => !NewTierThreeSites.Contains(stock.SiteId)));
        var incompleteSave = node.Deserialize<CampaignSave>()!;

        Assert.False(definition.CreateGameState().TryRestoreSave(incompleteSave, definition.Id,
            definition.PlayerFactionId, definition.Map, units, out _));
    }

    [Fact]
    public void LegacySaveCannotOmitARecruitmentOfferThatAlreadyExisted()
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var legacySave = CreateLegacySave(campaign, definition, removeExistingStock: true);

        Assert.False(definition.CreateGameState().TryRestoreSave(legacySave, definition.Id,
            definition.PlayerFactionId, definition.Map, units, out _));
    }

    [Fact]
    public void PartialStockForFutureMultiOfferSiteIsRejectedBeforeCampaignMutation()
    {
        var (definition, units) = LoadHumanCampaign();
        var legacyCampaign = new Campaign(CreateHero(), Array.Empty<Quest>(), [CreateExistingSite()],
            worldMap: definition.Map);
        var legacySave = legacyCampaign.CreateSave(definition.Id, definition.Map.Id,
            definition.Map.StartPosition!.Value) with
        {
            Gold = 777,
            RecruitmentStocks = legacyCampaign.GetRecruitmentStockSnapshot()
                .Append(new SavedRecruitmentStock("introduced-site", "human.longbow", 1, 2)).ToArray()
        };
        var currentCampaign = new Campaign(CreateHero(), Array.Empty<Quest>(),
        [
            CreateExistingSite(),
            new RecruitmentSite("introduced-site",
            [
                new RecruitmentOffer("human.longbow", 20, 3),
                new RecruitmentOffer("human.banner-knight", 40, 2)
            ], "human", introducedInContentVersion: 1)
        ], worldMap: definition.Map, contentVersion: 1);

        Assert.False(currentCampaign.TryRestoreSave(legacySave, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out _));

        Assert.Equal(220, currentCampaign.Hero.Gold);
        Assert.Equal(0, currentCampaign.Hero.Reputation);
        Assert.Empty(currentCampaign.Hero.Army.Stacks);
        Assert.Empty(currentCampaign.CompletedEncounterIds);
        Assert.Equal(5, Assert.Single(currentCampaign.GetRecruitmentStockSnapshot(), stock =>
            stock.SiteId == "citadel-recruitment" && stock.UnitId == "human.militia").RemainingStock);
        Assert.Equal(3, Assert.Single(currentCampaign.GetRecruitmentStockSnapshot(), stock =>
            stock.SiteId == "introduced-site" && stock.UnitId == "human.longbow").RemainingStock);
        Assert.Equal(2, Assert.Single(currentCampaign.GetRecruitmentStockSnapshot(), stock =>
            stock.SiteId == "introduced-site" && stock.UnitId == "human.banner-knight").RemainingStock);
    }

    [Theory]
    [InlineData("human")]
    [InlineData("undead")]
    public void VersionTwoRouteSaveRemainsLoadableWithoutInventingNewBattleHistory(string route)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var routeChoice = route == "human" ? "stand-with-living" : "raise-watch";
        var completed = route == "human"
            ? new[] { "silent-ford", "western-necropolis" }
            : new[] { "silent-ford", "dam-guard", "citadel-archive" };
        SavedQuestChoice[] choices = route == "human"
            ? [new("citadel-briefing", "begin"), new("bell-house", "take-testimony"),
                new("old-customs", routeChoice)]
            : [new("citadel-briefing", "begin"), new("bell-house", "take-testimony"),
                new("old-customs", routeChoice), new("dam-approach", "mark-crossing")];
        Assert.True(campaign.TryRestoreChoices(choices));
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(completed, false)));
        var currentSave = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var versionTwoStocks = currentSave.RecruitmentStocks
            .Where(stock => stock.UnitId != "undead.vetala")
            .Select(stock => stock.SiteId is "west-bank-recruitment" or "dam-recruitment"
                ? stock with { BattlesUntilRestock = 0 }
                : stock)
            .Append(new SavedRecruitmentStock("west-bank-recruitment", "undead.vetala", 3))
            .Append(new SavedRecruitmentStock("dam-recruitment", "undead.vetala", 3))
            .ToArray();
        var legacy = currentSave with
        {
            CampaignContentVersion = 2,
            ProgressionContentVersion = null,
            CompletedQuestIds = choices.Select(choice => choice.QuestId).ToArray(),
            SelectedChoices = choices,
            RecruitmentStocks = versionTwoStocks,
            Army = route == "undead"
                ? [new("undead.utburd", 8), new("undead.silat", 7), new("undead.vetala", 4)]
                : campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value).Army
        };
        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(legacy, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);

        var migrated = restored.CreateSave(definition.Id, definition.Map.Id, legacy.HeroPosition);
        Assert.Equal(5, migrated.CampaignContentVersion);
        Assert.Equal(2, migrated.ProgressionContentVersion);
        Assert.Equal(completed.Order(StringComparer.Ordinal), migrated.CompletedEncounterIds.Order(StringComparer.Ordinal));
        Assert.Equal(legacy.SelectedChoices.OrderBy(choice => choice.QuestId, StringComparer.Ordinal),
            migrated.SelectedChoices.OrderBy(choice => choice.QuestId, StringComparer.Ordinal));
        Assert.Equal(3, Assert.Single(migrated.RecruitmentStocks, stock =>
            stock.SiteId == "undead-nachzehrer-recruitment" && stock.UnitId == "undead.vetala").RemainingStock);
        Assert.DoesNotContain(migrated.RecruitmentStocks, stock => stock.UnitId == "undead.vetala" &&
            stock.SiteId is "west-bank-recruitment" or "dam-recruitment");
        Assert.Equal(legacy.Army, migrated.Army);
        Assert.Equal(legacy.Gold, migrated.Gold);
        Assert.True(definition.CreateGameState().TryRestoreSave(migrated, definition.Id,
            definition.PlayerFactionId, definition.Map, units, out error), error);
    }

    [Fact]
    public void ImpossibleProgressionVersionIsRejectedBeforeCampaignMutation()
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value) with
        {
            CampaignContentVersion = 2,
            ProgressionContentVersion = 3,
            Gold = 777
        };

        Assert.False(definition.CreateGameState().TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out _));
        Assert.Equal(220, campaign.Hero.Gold);
    }

    private static CampaignSave CreateLegacySave(Game.Core.Campaigns.Campaign campaign,
        CampaignDefinition definition, bool removeExistingStock)
    {
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var oldStocks = save.RecruitmentStocks.Where(stock => !NewTierThreeSites.Contains(stock.SiteId) &&
                !NewTierTwoSites.Contains(stock.SiteId))
            .Select(stock => stock.SiteId == "citadel-recruitment" && stock.UnitId == "human.militia"
                ? stock with { RemainingStock = 4 }
                : stock)
            .Where(stock => !removeExistingStock || stock.SiteId != "citadel-recruitment" ||
                            stock.UnitId != "human.militia")
            .Append(new SavedRecruitmentStock("citadel-recruitment", "human.banner-knight", 3))
            .Append(new SavedRecruitmentStock("west-bank-recruitment", "undead.vetala", 3))
            .Append(new SavedRecruitmentStock("dam-recruitment", "undead.vetala", 3))
            .ToArray();
        var node = JsonSerializer.SerializeToNode(save)!.AsObject();
        string[] legacyEncounters = save.CompletedEncounterIds.Where(id => id is not "flooded-road" and
            not "evacuation-road" and not "western-raiders" and not "necropolis-approach" and
            not "eastern-watch" and not "empty-hamlet").ToArray();
        node[nameof(CampaignSave.CompletedEncounterIds)] = JsonSerializer.SerializeToNode(legacyEncounters);
        node[nameof(CampaignSave.CompletedBattleCount)] = legacyEncounters.Length;
        node.Remove("CampaignContentVersion");
        node.Remove(nameof(CampaignSave.ProgressionContentVersion));
        node[nameof(CampaignSave.RecruitmentStocks)] = JsonSerializer.SerializeToNode(oldStocks);
        return node.Deserialize<CampaignSave>()!;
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

    private static void StartBranch(Game.Core.Campaigns.Campaign campaign, string routeChoice)
    {
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);
    }

    private static Game.Core.Characters.Hero CreateHero() => new("edric", "Эдрик", 220, factionId: "human");

    private static RecruitmentSite CreateExistingSite() => new("citadel-recruitment",
        [new RecruitmentOffer("human.militia", 10, 5)], "human");
}
