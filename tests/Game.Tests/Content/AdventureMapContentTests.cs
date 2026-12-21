using Game.Core.Content;
using Game.Core.Navigation;
using Game.Core.Geometry;
using Game.MonoGame.Rendering;
using Xunit;

namespace Game.Tests.Content;

public sealed class AdventureMapContentTests
{
    [Fact]
    public void HumanBorder_UsesFreeMovementOnLandAndOnlyThreeRiverCrossings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "maps", "human-01.json");
        var result = new MapLoader().Load(path);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var map = result.Map!;
        var navigation = Assert.IsType<AdventureNavigation>(map.Navigation);
        Assert.Equal(1672, navigation.Width);
        Assert.Equal(941, navigation.Height);
        var surface = new AdventureSurface(navigation, _ => true);
        var pathfinder = new AdventurePathfinder(surface);

        Assert.True(surface.IsWalkable(navigation.Start));
        Assert.True(surface.IsSegmentWalkable(new(815, 266), new(975, 266)), "Northern ford is cut.");
        Assert.True(surface.IsSegmentWalkable(new(800, 537), new(1030, 537)), "Middle ford is cut.");
        Assert.True(surface.IsSegmentWalkable(new(770, 691), new(880, 694)), "Western dam road is cut.");
        Assert.True(surface.IsSegmentWalkable(new(880, 694), new(945, 699)), "Central dam road is cut.");
        Assert.True(surface.IsSegmentWalkable(new(945, 699), new(1000, 710)), "Eastern dam road is cut.");
        Assert.False(surface.IsWalkable(new(900, 400)), "Deep river water is traversable.");
        Assert.False(surface.IsWalkable(new(900, 620)), "Water between ford and dam is traversable.");
        Assert.False(surface.IsWalkable(new(540, 470)), "Flooded western pool is traversable.");
        Assert.False(surface.IsWalkable(new(364, 283)), "Marked western ruins are traversable.");
        Assert.False(surface.IsWalkable(new(773, 446)), "Marked wooded island is traversable.");
        Assert.False(surface.IsWalkable(new(1108, 665)), "Marked southern cliffs are traversable.");
        Assert.True(surface.IsWalkable(new(506, 353)), "Open western road is blocked.");
        Assert.True(surface.IsWalkable(new(1088, 272)), "Open eastern road is blocked.");

        foreach (var (from, to, top, bottom) in new[]
        {
            (new MapPosition(815, 266), new MapPosition(985, 266), 245f, 310f),
            (new MapPosition(835, 537), new MapPosition(1040, 537), 500f, 570f),
            (new MapPosition(760, 690), new MapPosition(1010, 714), 670f, 730f)
        })
        {
            var crossing = pathfinder.FindPath(from, to);
            Assert.True(crossing.IsReachable, $"Crossing from {from} to {to} is unreachable.");
            Assert.All(crossing.Points, point => Assert.InRange(point.Y, top, bottom));
        }

        foreach (var (id, point) in navigation.Points)
        {
            Assert.True(surface.IsWalkable(point), $"Landmark '{id}' is blocked.");
            Assert.True(pathfinder.FindPath(navigation.Start, point).IsReachable,
                $"Landmark '{id}' cannot be reached.");
        }
    }

    [Fact]
    public void HumanBorder_SouthernDamFollowsRoadAndEasternPassageRemainsOpen()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "maps", "human-01.json");
        var navigation = new MapLoader().Load(path).Map!.Navigation!;
        var surface = new AdventureSurface(navigation, _ => true);

        Assert.True(surface.IsSegmentWalkable(new(770, 691), new(880, 694)),
            "The southern dam is drawn above the old rectangular walkable area.");
        Assert.True(surface.IsWalkable(new(945, 699)));
        Assert.False(surface.IsWalkable(new(880, 723)),
            "The former rectangle permits walking through the dam wall and water.");
        Assert.True(surface.IsWalkable(new(1390, 605)),
            "The mountain shape closes the eastern road after the middle bridge.");
        var easternRoad = new AdventurePathfinder(surface).FindPath(new(1040, 537), new(1450, 600));
        Assert.True(easternRoad.IsReachable, "The middle bridge does not connect to the eastern road.");
        Assert.All(easternRoad.Points, point =>
        {
            Assert.InRange(point.X, 1000f, 1500f);
            Assert.InRange(point.Y, 500f, 650f);
        });

        Assert.False(surface.IsWalkable(new(1075, 215)), "The bell-house itself is walkable.");
        Assert.False(surface.IsWalkable(new(1375, 270)), "A village house is walkable.");
        Assert.False(surface.IsWalkable(new(1400, 180)), "A northern farm house is walkable.");
        Assert.False(surface.IsWalkable(new(772, 498)), "The wooded island reaches the road shoulder.");
        Assert.False(surface.IsWalkable(new(1280, 560)), "The marked rock outcrop is walkable.");
        var bellHouseApproach = navigation.Points["bell-house"];
        Assert.True(surface.IsWalkable(bellHouseApproach),
            "The bell-house interaction point must stay beside its building.");
        Assert.InRange(MapPosition.Distance(bellHouseApproach, new MapPosition(1075, 215)), 40f, 80f);
        var westernRoad = new AdventurePathfinder(surface).FindPath(new(700, 495), new(830, 537));
        Assert.True(westernRoad.IsReachable, "The western road no longer reaches the middle bridge.");
        Assert.All(westernRoad.Points, point => Assert.InRange(point.Y, 470f, 570f));
    }

    [Fact]
    public void HumanBorder_StoryGatesRequireTheNorthBattleAndNecromancyForTheDam()
    {
        var navigation = new MapLoader().Load(Path.Combine(AppContext.BaseDirectory,
            "content", "maps", "human-01.json")).Map!.Navigation!;
        var north = new AdventurePathfinder(new(navigation, id => id == "northern-crossing"));
        var bellHouse = navigation.Points["bell-house"];
        var supplyCache = navigation.Points["supply-cache"];
        var westBank = navigation.Points["west-bank-recruitment"];
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json")).Definition!;
        var campaign = definition.CreateGameState();

        Assert.True(new AdventurePathfinder(new(navigation)).FindPath(navigation.Start,
            navigation.Points["silent-ford"]).IsReachable);
        Assert.True(new AdventurePathfinder(new(navigation)).FindPath(navigation.Start, bellHouse).IsReachable);
        Assert.False(campaign.CanAccessQuest("bell-house"),
            "The bell-house dialogue must stay unavailable until the northern battle is won.");
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.False(campaign.CanAccessQuest("bell-house"));
        Assert.False(campaign.CanAccessEncounter("supply-cache"),
            "The lower bridge is open while story encounters remain locked by progression.");
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.CanAccessQuest("bell-house"));
        Assert.True(campaign.CanAccessEncounter("supply-cache"));
        Assert.True(north.FindPath(navigation.Start, bellHouse).IsReachable);
        Assert.True(north.FindPath(navigation.Start, supplyCache).IsReachable);
        Assert.True(north.FindPath(navigation.Start, westBank).IsReachable);
        Assert.True(new AdventureSurface(navigation)
            .IsSegmentWalkable(new(770, 691), new(880, 694)),
            "The lower dam bridge must be traversable before choosing the undead route.");
    }

    [Fact]
    public void NecromancyRouteClosesNorthernShortcutAndRequiresPassingTheDam()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(campaign.ApplyChoice("old-customs", "raise-watch").Success);

        Assert.False(campaign.IsUnlocked("northern-crossing"));
        Assert.True(campaign.IsUnlocked("southern-dam"));
        Assert.True(campaign.IsEncounterBlockedByChoice("western-necropolis"));
        var navigation = definition.Map.Navigation!;
        var path = new AdventurePathfinder(new AdventureSurface(navigation, campaign.IsUnlocked));
        var westBank = navigation.Points["old-customs"];
        var citadel = navigation.Points["citadel-archive"];
        Assert.True(path.FindPath(westBank, citadel).IsReachable);
        var withoutDam = new AdventurePathfinder(new AdventureSurface(navigation,
            id => id != "southern-dam" && campaign.IsUnlocked(id)));
        Assert.True(withoutDam.FindPath(westBank, citadel).IsReachable,
            "The southern bridge is physically open; encounter requirements still protect the undead route.");
        Assert.True(path.FindPath(westBank, navigation.Points["west-bank-recruitment"]).IsReachable);

        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
        Assert.False(restored.IsUnlocked("northern-crossing"));
        Assert.True(restored.IsUnlocked("southern-dam"));

        var livingRoute = definition.CreateGameState();
        Assert.True(livingRoute.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(livingRoute.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(livingRoute.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(livingRoute.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(livingRoute.ApplyChoice("old-customs", "stand-with-living").Success);
        Assert.True(livingRoute.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)));
        Assert.True(livingRoute.IsUnlocked("northern-crossing"));
        Assert.True(livingRoute.CanAccessEncounter("western-necropolis"));
    }

    [Fact]
    public void NecromancyRouteCanTravelAcrossTheLowerDamAndBackWithoutObstruction()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(campaign.ApplyChoice("old-customs", "raise-watch").Success);
        Assert.True(campaign.ApplyChoice("dam-approach", "mark-crossing").Success);

        var navigation = definition.Map.Navigation!;
        var surface = new AdventureSurface(navigation, campaign.IsUnlocked);
        Assert.False(surface.IsWalkable(new(752, 662)));
        Assert.False(surface.IsWalkable(new(1050, 490)));
        Assert.True(surface.IsWalkable(new(770, 690)));
        var route = new[] { "dam-approach", "dam-guard", "eastern-watch", "dam-asura-recruitment",
            "dam-recruitment", "citadel-archive" };
        var travel = new AdventureTravel(surface, navigation.Points[route[0]]);
        TravelAndInteract(travel, surface, navigation.Points[route[1]], route[1]);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "dam-guard"], false)));
        travel.RefreshNavigation();
        TravelAndInteract(travel, surface, navigation.Points[route[2]], route[2]);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road", "dam-guard", "eastern-watch"], false)));
        travel.RefreshNavigation();

        foreach (var id in route.Skip(3).Concat(route.Reverse().Skip(1)))
            TravelAndInteract(travel, surface, navigation.Points[id], id);
    }

    private static void TravelAndInteract(AdventureTravel travel, AdventureSurface surface,
        MapPosition landmark, string id)
    {
        Assert.False(travel.SelectApproach(landmark), $"The first selection should only preview '{id}'.");
        Assert.True(travel.Preview.IsReachable, $"The route to '{id}' is blocked.");
        Assert.All(travel.Preview.Points.Zip(travel.Preview.Points.Skip(1)), segment =>
            Assert.True(surface.IsSegmentWalkable(segment.First, segment.Second),
                $"The route to '{id}' crosses a blocked dam segment."));
        Assert.True(travel.SelectApproach(landmark), $"Cannot confirm an approach to '{id}'.");
        for (var step = 0; step < 10000 && travel.IsMoving; step++) travel.Advance(0.1f);
        Assert.False(travel.IsMoving, $"Travel to '{id}' did not finish.");
        Assert.True(travel.CanInteractWith(landmark), $"The hero cannot interact with '{id}' from the standing spot.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoreKeepsBattleClockAndShopCountdownIncludingLegacySaves(bool legacy)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        var site = campaign.RecruitmentSites.Single(s => s.Id == "starting-clearing");
        Assert.True(new Game.Core.Economy.EconomyRules().TryRecruit(campaign.Hero, site, "flora.thorn-guard", 1).Success);
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value)
            with { CompletedBattleCount = legacy ? null : 2 };
        if (legacy) save = save with { RecruitmentStocks = save.RecruitmentStocks.Select(stock =>
            stock with { BattlesUntilRestock = 0 }).ToArray() };
        var json = System.Text.Json.JsonSerializer.Serialize(save);
        save = System.Text.Json.JsonSerializer.Deserialize<Game.Core.Persistence.CampaignSave>(json)!;
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
        Assert.Equal(legacy ? 0 : 2, restored.CompletedBattleCount);
        Assert.Equal(!legacy, restored.IsNight);
        Assert.Equal(3, restored.RecruitmentSites.Single(s => s.Id == site.Id).BattlesUntilRestock);
        Assert.Equal(17, restored.RecruitmentSites.Single(s => s.Id == site.Id).Offers[0].RemainingStock);
    }

    [Fact]
    public void SavedApproachPosition_RestoresBesideLandmarkWithItsLogicalQuestAnchor()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        var nav = definition.Map.Navigation!;
        var point = definition.Map.PointsOfInterest.Single(point => point.Id == "pasture-request");
        var travel = new AdventureTravel(new(nav, campaign.IsUnlocked), nav.Start);
        travel.SelectApproach(nav.Points[point.Id]);
        Assert.True(travel.SelectApproach(nav.Points[point.Id]));
        travel.Advance(100);
        travel.Stop();
        Assert.NotEqual(nav.Points[point.Id], travel.Position);
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, point.Coordinate) with
            { AdventurePosition = travel.Position };
        Assert.True(definition.CreateGameState().TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
    }

    [Fact]
    public void FloraLandmarks_HaveReachableStandingSpotsIncludingOffsetGuide()
    {
        var result = new MapLoader().Load(Path.Combine(AppContext.BaseDirectory, "content", "maps", "flora-01.json"));
        var map = result.Map!;
        var nav = map.Navigation!;
        var surface = new AdventureSurface(nav, _ => true);
        var travel = new AdventureTravel(surface, nav.Start);
        var projection = new AdventureMapProjection(map, 88, 40, 5, 2);
        foreach (var point in map.PointsOfInterest.Where(point => point.Type != "gate"))
        {
            var landmark = projection.ToArt(projection.ProjectPoint(point) + AdventureMapRenderer.IdleActorOffset(point.Id));
            travel.Stop();
            travel.SelectApproach(landmark);
            Assert.True(travel.Preview.IsReachable, $"No standing spot beside '{point.Id}'.");
            Assert.InRange(MapPosition.Distance(travel.Destination!.Value, landmark), 19.99f, 20.01f);
        }
    }

    private static AdventureNavigation Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "maps", "flora-01.json");
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var navigation = System.Text.Json.JsonSerializer.Deserialize<AdventureNavigation>(
            document.RootElement.GetProperty("navigation").GetRawText(),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var surface = new AdventureSurface(navigation, _ => true);
        var blocked = navigation.Points.Where(point => !surface.IsWalkable(point.Value)).ToArray();
        Assert.True(blocked.Length == 0, "Blocked landmarks: " + string.Join("; ", blocked));
        var result = new MapLoader().Load(path);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return Assert.IsType<AdventureNavigation>(result.Map!.Navigation);
    }

    [Fact]
    public void FloraMap_ContainsAuthoredWalkRegionsAndAllLandmarks()
    {
        var nav = Load();
        Assert.Null(nav.Validate());
        Assert.True(nav.WalkableAreas.Count >= 5);
        Assert.True(nav.BlockedAreas.Count >= 15);
        Assert.Equal(1862, nav.Width);
        Assert.True(new AdventureSurface(nav).IsWalkable(nav.Start));
    }

    [Fact]
    public void FloraMap_AllLandmarksAreReachableAfterUnlockingRoutes()
    {
        var nav = Load();
        var surface = new AdventureSurface(nav, _ => true);
        var finder = new AdventurePathfinder(surface);
        foreach (var point in nav.Points)
        {
            var path = finder.FindPath(nav.Start, point.Value);
            Assert.True(path.IsReachable, $"Cannot reach '{point.Key}' at {point.Value}.");
            Assert.All(path.Points.Zip(path.Points.Skip(1)), s =>
                Assert.True(surface.IsSegmentWalkable(s.First, s.Second)));
        }
    }

    [Fact]
    public void FloraMap_NorthRequiresChoiceBattleButMountainApproachIsOpen()
    {
        var nav = Load();
        var finder = new AdventurePathfinder(new(nav));
        Assert.True(finder.FindPath(nav.Start, nav.Points["pasture-request"]).IsReachable);
        Assert.False(finder.FindPath(nav.Start, nav.Points["burned-forest"]).IsReachable);
        Assert.True(finder.FindPath(nav.Start, nav.Points["mountain-outpost"]).IsReachable);
        Assert.False(finder.FindPath(nav.Start, nav.Points["artifact-ash-guard"]).IsReachable);
        finder = new(new(nav, id => id == "north-gate"));
        Assert.True(finder.FindPath(nav.Start, nav.Points["burned-forest"]).IsReachable);
        Assert.True(finder.FindPath(nav.Start, nav.Points["mountain-outpost"]).IsReachable);
        finder = new(new(nav, id => id is "north-gate" or "burnt-cleared"));
        Assert.True(finder.FindPath(nav.Start, nav.Points["mountain-outpost"]).IsReachable);
        Assert.False(finder.FindPath(nav.Start, nav.Points["mushroom-outpost"]).IsReachable);
        finder = new(new(nav, id => id == "mountain-route"));
        Assert.True(finder.FindPath(nav.Start, nav.Points["mushroom-outpost"]).IsReachable);
        Assert.False(finder.FindPath(nav.Start, nav.Points["burned-forest"]).IsReachable);
        Assert.False(finder.FindPath(nav.Start, nav.Points["final-landing"]).IsReachable);
    }

    [Theory]
    [InlineData("burned-forest", .590f, .334f)]
    [InlineData("mountain-outpost", .468f, .532f)]
    [InlineData("optional-patrol", .577f, .467f)]
    [InlineData("plants-pasture-battle", .711f, .648f)]
    [InlineData("mushroom-outpost", .425f, .662f)]
    [InlineData("artifact-ash-guard", .290f, .630f)]
    [InlineData("artifact-spore-guard", .339f, .444f)]
    [InlineData("final-landing", .188f, .501f)]
    public void MarkedBattlesMatchTheNineReferenceLocations(string id, float x, float y)
    {
        var nav = Load();
        // Percentages refer to the complete 1280x720 screenshot; the artwork
        // occupies 110,123,1060,462 inside it.
        var expected = new MapPosition((x * 1280 - 110) / 1060 * nav.Width,
            (y * 720 - 123) / 462 * nav.Height);
        // The southern plants stand just above the tree obstacle under the marker.
        Assert.InRange(MapPosition.Distance(nav.Points[id], expected), 0,
            id == "plants-pasture-battle" ? 16 : .02f);
    }

    [Fact]
    public void AggressivePlantsStandFurtherDownTheStartingTrail()
    {
        var nav = Load();
        var enemy = nav.Points["mad-forest-plants"];
        Assert.True(MapPosition.Distance(enemy, nav.Points["guide-dialogue"]) >= 130);
        Assert.True(new AdventurePathfinder(new(nav)).FindPath(nav.Start, enemy).IsReachable);
    }

    [Fact]
    public void NineMarkedBattlesHaveDistinctRolesAndInquisitorDebutsAtFinalLanding()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var loaded = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json"));
        Assert.True(loaded.Success, string.Join("; ", loaded.Errors));
        var encounters = loaded.Definition!.Encounters.ToDictionary(e => e.Id);
        Assert.Equal(10, encounters.Count); // Nine red markers plus the refusal fight at the peasants.
        Assert.Equal(3, encounters["burned-forest"].EnemyArmy.Count);
        Assert.Equal(3, encounters["mountain-outpost"].EnemyArmy.Single(t => t.UnitTypeId == "human.banner-knight").Count);
        Assert.Equal(2, encounters["mountain-outpost"].EnemyArmy.Single(t => t.UnitTypeId == "human.order-hunter").Count);
        Assert.Equal(2, encounters["optional-patrol"].EnemyArmy.Count);
        Assert.All(encounters["optional-patrol"].EnemyArmy, t => Assert.Equal("human.militia", t.UnitTypeId));
        Assert.All(encounters["plants-pasture-battle"].EnemyArmy, t => Assert.StartsWith("flora.", t.UnitTypeId));
        Assert.All(encounters["mad-forest-plants"].EnemyArmy, t => Assert.StartsWith("flora.", t.UnitTypeId));
        Assert.Equal(4, encounters["mushroom-outpost"].EnemyArmy.Count);
        Assert.All(encounters.Values.Where(e => e.Id != "final-landing"), e =>
            Assert.DoesNotContain(e.EnemyArmy, t => t.UnitTypeId == "human.inquisitor"));
        Assert.Equal(5, encounters["final-landing"].EnemyArmy.Count);
        Assert.Contains(encounters["final-landing"].EnemyArmy, t => t.UnitTypeId == "human.inquisitor");
        Assert.Equal(loaded.Definition.Map.PointsOfInterest.Single(p => p.Id == "pasture-request").Coordinate,
            loaded.Definition.Map.PointsOfInterest.Single(p => p.Id == "farmers-pasture-battle").Coordinate);
        Assert.NotEqual(loaded.Definition.Map.PointsOfInterest.Single(p => p.Id == "pasture-request").Coordinate,
            loaded.Definition.Map.PointsOfInterest.Single(p => p.Id == "plants-pasture-battle").Coordinate);
    }

    [Theory]
    [InlineData(1320.5f, 545.25f, true)]
    [InlineData(1100, 247, false)]
    [InlineData(1572, 220, false)]
    public void Restore_ValidatesExactPositionBeforeMutatingHero(float x, float y, bool expected)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value) with
            { AdventurePosition = new(x, y), Gold = 123 };
        var restored = definition.CreateGameState();
        Assert.Equal(expected, restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out _));
        Assert.Equal(expected ? 123 : campaign.Hero.Gold, restored.Hero.Gold);
    }

    [Fact]
    public void Save_CannotAddPeasantsBeforeTheirRecruitmentIsUnlocked()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value) with
            { Army = [new Game.Core.Persistence.SavedTroopStack("human.militia", 1)] };
        Assert.False(campaign.TryRestoreSave(save, definition.Id, definition.PlayerFactionId, definition.Map, units, out _));
    }

    [Fact]
    public void Save_WithLegitimatelyHiredPeasantsRestoresAfterHelpingThem()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("pasture-choice", "help").Success);
        Assert.True(campaign.TryRestoreProgress(new Game.Core.Campaigns.CampaignProgressSnapshot(["plants-pasture-battle"], false)));
        var site = campaign.RecruitmentSites.Single(s => s.Id == "peasant-recruitment");
        Assert.True(new Game.Core.Economy.EconomyRules().TryRecruit(campaign.Hero, site, "human.militia", 1).Success);
        var save = campaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId, definition.Map, units,
            out var error), error);
        Assert.Contains(restored.Hero.Army.Stacks, s => s.UnitTypeId == "human.militia");
    }

    [Theory]
    [InlineData(1572, 220)]
    [InlineData(459, 437)]
    [InlineData(1408, 660)]
    [InlineData(1540, 647)]
    [InlineData(400, 250)]
    [InlineData(500, 100)]
    public void FloraMap_GreenMarkedObstaclesAndOutsideAreasAreNotWalkable(float x, float y) =>
        Assert.False(new AdventureSurface(Load(), _ => true).IsWalkable(new(x, y)));
}
