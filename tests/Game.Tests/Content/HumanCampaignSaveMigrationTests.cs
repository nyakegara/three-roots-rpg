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
        Assert.Equal(1, Assert.Single(stock, item => item.SiteId == "western-inquisitor-recruitment" &&
            item.UnitId == "human.inquisitor").RemainingStock);
        Assert.Equal(1, Assert.Single(stock, item => item.SiteId == "dam-asura-recruitment" &&
            item.UnitId == "undead.asura-preta").RemainingStock);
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

    private static CampaignSave CreateLegacySave(Game.Core.Campaigns.Campaign campaign,
        CampaignDefinition definition, bool removeExistingStock)
    {
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var oldStocks = save.RecruitmentStocks.Where(stock => !NewTierThreeSites.Contains(stock.SiteId))
            .Select(stock => stock.SiteId == "citadel-recruitment" && stock.UnitId == "human.militia"
                ? stock with { RemainingStock = 4 }
                : stock)
            .Where(stock => !removeExistingStock || stock.SiteId != "citadel-recruitment" ||
                            stock.UnitId != "human.militia")
            .ToArray();
        var node = JsonSerializer.SerializeToNode(save)!.AsObject();
        node[nameof(CampaignSave.CompletedBattleCount)] = save.CompletedEncounterIds.Count;
        node.Remove("CampaignContentVersion");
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
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);
    }

    private static Game.Core.Characters.Hero CreateHero() => new("edric", "Эдрик", 220, factionId: "human");

    private static RecruitmentSite CreateExistingSite() => new("citadel-recruitment",
        [new RecruitmentOffer("human.militia", 10, 5)], "human");
}
