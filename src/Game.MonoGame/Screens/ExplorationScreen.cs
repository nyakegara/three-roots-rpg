using Game.Core.Characters;
using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Geometry;
using Game.Core.Persistence;
using Game.Core.World;
using Game.Core.Navigation;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using NumericsVector2 = System.Numerics.Vector2;

namespace Game.MonoGame.Screens;

/// <summary>Scrollable campaign view with two-click travel and a fixed fantasy HUD.</summary>
internal sealed class ExplorationScreen : IGameScreen
{
    public static readonly Color Background = new(63, 76, 44);
    private const int MapViewportHeight = 596;
    private static readonly Color Bronze = new(141, 107, 59);

    private readonly PixelCanvas _canvas;
    private readonly AssetCatalog _assets;
    private readonly PixelFont _font;
    private readonly CampaignEndingRenderer _ending;
    private readonly NecropolisOverlay _necropolis;
    private readonly AdventureMapPoints _points;
    private readonly WorldMap _map;
    private readonly IReadOnlyList<WorldTile> _tiles;
    private readonly IReadOnlyDictionary<HexCoord, IReadOnlyList<WorldPointOfInterest>> _pointsByCoordinate;
    private readonly AdventureMapProjection _projection;
    private AdventureMapCamera _camera;
    private float _mapRatio = 1;
    private float _mapScale = 1;

    private readonly MapZoom _zoom;

    internal void ResizeMap(float uiScale)
    {
        var world = _projection.WorldSize;
        var minimum = Math.Max(1280 / world.X, MapViewportHeight / world.Y);
        var zoom = _travel is null ? 1f : Math.Max(minimum, _zoom.Percent / 100f);
        _mapScale = uiScale * zoom;
        var ratio = 1f / zoom;
        if (ratio == _mapRatio) return;
        var center = _camera.ToWorld(new NumericsVector2(1280, MapViewportHeight) * (_mapRatio / 2));
        _mapRatio = ratio;
        var size = new NumericsVector2(1280, MapViewportHeight) * ratio;
        _camera = new AdventureMapCamera(size, world, center - size / 2);
        _renderer.MapRatio = _points.MapRatio = ratio;
    }
    private readonly AdventureMapRenderer _renderer;
    private readonly ExplorationHud _hud;
    private readonly ArmyDragPanel _armyDrag;
    private readonly Hero _hero;
    private readonly Campaign? _campaign;
    private readonly UnitCatalog? _units;
    private MovementSelection _movement;
    private readonly Action _exit;
    private readonly Action<Campaign, HexCoord, MapPosition?>? _saveProgress;
    private AdventureTravel? _travel;
    private AdventureSurface? _surface;
    private readonly AdventureTravelInput _travelInput;
    private readonly string? _campaignId;
    private readonly bool _previewNorthTrail;
    private MouseState _currentMouse;
    private KeyboardState _currentKeyboard;
    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private HexCoord? _hover;
    private string? _interactionMessage;
    private RecruitmentScreen? _recruitmentScreen;
    private EncounterScreen? _encounterScreen;
    private BattleScreen? _battleScreen;
    private QuestChoiceScreen? _questScreen;
    private FerryScreen? _ferryScreen;
    private CryptExplorationScreen? _cryptScreen, _pausedCrypt;
    private int _morwenEpiloguePage;
    private bool _showResults;
    private WorldPointOfInterest? _siegeIntro;
    private readonly ExplorationPanels _panels;
    private float _idleSeconds;
    public bool ShowNavigation { get; set; }

    internal string Music
    {
        get
        {
            var theme = _map.Id switch { "human-01" => "river", "undead-01" => "garden", _ => "island" };
            if (_campaign is { IsVictory: true } or { IsDefeated: true }) return "ending";
            if (_siegeIntro is not null || _battleScreen?.IsSiege == true) return "siege";
            if (_battleScreen is not null || _encounterScreen is not null) return theme + "-war";
            if (_cryptScreen is not null || _pausedCrypt is not null) return "crypt";
            if (_questScreen is not null) return "parley";
            return _campaign?.IsNight == true ? "dusk" : theme;
        }
    }

    internal string? TakeSound() => _battleScreen?.TakeSound();
    internal string? DestinationId => _travelInput.Destination?.Id;
    internal bool TeachNewPlayer { get; init; }
    internal string? RecruitLesson => _recruitmentScreen?.SelectedUnit;
    internal Lesson? CurrentLesson => IsCampaignDefeated || IsCampaignVictory || _siegeIntro != null ? null :
        _battleScreen != null ? Lesson.Battle : _recruitmentScreen != null ? Lesson.Hire :
        HasOpenModal ? null : Lesson.Map;
    public bool HasOpenRecruitmentScreen => _recruitmentScreen is not null;
    public bool IsCampaignDefeated => _campaign?.IsDefeated == true;
    public bool IsCampaignVictory => _campaign?.IsVictory == true;
    internal bool CanPause => _battleScreen?.CanPause ?? !HasOpenModal;
    internal string CampaignId => _map.Id;
    internal CampaignSlot CurrentSlot(string path) => new(_map.Id, path, DateTime.UtcNow, _hero.Level,
        _campaign?.CompletedEncounterIds.Count ?? 0, _campaign?.CompletedQuestIds.Count ?? 0, true);
    public bool HasOpenModal => _armyDrag.Active || _ferryScreen is not null || _recruitmentScreen is not null || _encounterScreen is not null ||
                                _battleScreen is not null || _questScreen is not null ||
                                _cryptScreen is not null ||
                                _panels.ActivePanel != ExplorationPanelKind.None;

    public ExplorationScreen(PixelCanvas canvas, AssetCatalog assets, WorldMap map,
        bool previewQuestHover = false)
        : this(canvas, assets, map, new Hero("tutorial-hero", "Путник", 250), null, null, previewQuestHover)
    {
    }

    public ExplorationScreen(PixelCanvas canvas, AssetCatalog assets, CampaignDefinition definition,
        UnitCatalog units, bool previewQuestHover = false, string? previewRecruitmentSiteId = null,
        Action? exit = null, CampaignCaptureStage capture = CampaignCaptureStage.None,
        bool previewNorthTrail = false,
        bool previewIdleMap = false,
        bool previewMapPanel = false, bool previewJournalPanel = false,
        CampaignSave? restoreSave = null, Action<Campaign, HexCoord, MapPosition?>? saveProgress = null,
        string? startupMessage = null, string? inheritedEdricEnding = null)
        : this(canvas, assets, definition.Map,
            definition.CreateGameState(restoreSave?.InheritedEdricEnding ?? inheritedEdricEnding), units,
            previewQuestHover, previewRecruitmentSiteId, exit, capture, previewNorthTrail, previewIdleMap,
            previewMapPanel, previewJournalPanel,
            restoreSave, definition.Id, definition.PlayerFactionId, saveProgress, startupMessage, inheritedEdricEnding)
    {
    }

    private ExplorationScreen(PixelCanvas canvas, AssetCatalog assets, WorldMap map, Campaign campaign,
        UnitCatalog units, bool previewQuestHover, string? previewRecruitmentSiteId, Action? exit,
        CampaignCaptureStage capture, bool previewNorthTrail = false,
        bool previewIdleMap = false,
        bool previewMapPanel = false, bool previewJournalPanel = false,
        CampaignSave? restoreSave = null, string? campaignId = null, string? playerFactionId = null,
        Action<Campaign, HexCoord, MapPosition?>? saveProgress = null, string? startupMessage = null,
        string? inheritedEdricEnding = null)
        : this(canvas, assets, map, campaign.Hero, campaign, units, previewQuestHover, previewRecruitmentSiteId,
            exit, capture, previewNorthTrail, previewIdleMap, previewMapPanel, previewJournalPanel,
            restoreSave, campaignId, playerFactionId,
            saveProgress, startupMessage, inheritedEdricEnding)
    {
    }

    private ExplorationScreen(PixelCanvas canvas, AssetCatalog assets, WorldMap map, Hero hero,
        Campaign? campaign, UnitCatalog? units, bool previewQuestHover, string? previewRecruitmentSiteId = null,
        Action? exit = null, CampaignCaptureStage capture = CampaignCaptureStage.None,
        bool previewNorthTrail = false,
        bool previewIdleMap = false,
        bool previewMapPanel = false, bool previewJournalPanel = false,
        CampaignSave? restoreSave = null, string? campaignId = null, string? playerFactionId = null,
        Action<Campaign, HexCoord, MapPosition?>? saveProgress = null, string? startupMessage = null,
        string? inheritedEdricEnding = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        _canvas = canvas;
        _assets = assets;
        _map = map;
        _zoom = new MapZoom(map.Id);
        _hero = hero;
        _campaign = campaign;
        _units = units;
        _previewNorthTrail = previewNorthTrail;
        _exit = exit ?? (() => { });
        _saveProgress = saveProgress;
        _campaignId = campaignId;
        _font = new PixelFont(canvas);
        _ending = new CampaignEndingRenderer(canvas, assets, _font, map.Id, campaign);
        _tiles = map.Tiles.ToArray();
        _pointsByCoordinate = map.PointsOfInterest.GroupBy(point => point.Coordinate)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<WorldPointOfInterest>)group.ToArray());
        var floraMap = map.Id == "flora-01";
        // Flora's commissioned island is a wide 2.2:1 map. Widen the horizontal
        // projection to preserve its coastline and biome proportions at runtime.
        _projection = new AdventureMapProjection(map, floraMap ? 88 : 112, floraMap ? 40 : 56,
            floraMap ? 5 : 10, floraMap ? 2 : 7);
        _points = new AdventureMapPoints(map, campaign, units, _projection);
        _travelInput = new AdventureTravelInput(_points);
        _necropolis = new NecropolisOverlay(canvas, map, _projection);
        var start = map.StartPosition ?? throw new ArgumentException("The map needs a starting position.", nameof(map));
        string? restoreWarning = null;
        if (restoreSave is not null && campaign is not null && units is not null && campaignId is not null &&
            playerFactionId is not null && capture == CampaignCaptureStage.None && !previewNorthTrail)
        {
            if (campaign.TryRestoreSave(restoreSave, campaignId, playerFactionId, map, units, out var error))
                start = restoreSave.HeroPosition;
            else
                restoreWarning = "СОХРАНЕНИЕ НЕ ЗАГРУЖЕНО: " + error.ToUpperInvariant();
        }
        var startTile = map.GetTile(start)!;
        var startPosition = _projection.Project(start, startTile.Height);
        _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight),
            _projection.WorldSize,
            new NumericsVector2(startPosition.X - 640, startPosition.Y - 300));
        _renderer = new AdventureMapRenderer(canvas, assets);
        _hud = new ExplorationHud(canvas, assets, units);
        _armyDrag = new ArmyDragPanel(canvas, assets, units, hero, SaveProgress);
        _panels = new ExplorationPanels(canvas, assets);
        _panels.MapSidebar = previewMapPanel && Environment.GetEnvironmentVariable("THREEROOTS_MAP_SIDEBAR") == "1";
        _panels.ActivePanel = previewMapPanel ? ExplorationPanelKind.Map :
            previewJournalPanel ? ExplorationPanelKind.Journal : ExplorationPanelKind.None;
        _movement = new MovementSelection(CreateMovementMap(start), start);
        if (previewNorthTrail && campaign is not null && floraMap)
        {
            var trail = map.PointsOfInterest.Single(point => point.Id == "north-gate");
            var gatePosition = _projection.Project(trail.Coordinate, map.GetTile(trail.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(gatePosition.X - 640, gatePosition.Y - 300));
        }
        if (campaign?.EdricStandPending == true)
            VisitPoint(map.PointsOfInterest.Single(p => p.Id == "final-resolution"));
        if (previewQuestHover)
            _hover = map.PointsOfInterest.FirstOrDefault(point =>
                !point.Type.Equals("treasure", StringComparison.OrdinalIgnoreCase))?.Coordinate;
        if (previewRecruitmentSiteId is not null && campaign is not null && units is not null)
        {
            previewRecruitmentSiteId = previewRecruitmentSiteId switch
            {
                "sunny-clearing" => "flora-tier-two",
                "spore-circle" => "flora-tier-three",
                _ => previewRecruitmentSiteId
            };
            var recruitmentPoint = map.PointsOfInterest.FirstOrDefault(point =>
                point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) &&
                point.RecruitmentSiteId == previewRecruitmentSiteId);
            if (recruitmentPoint is not null &&
                campaign.RecruitmentSites.FirstOrDefault(s => s.Id == previewRecruitmentSiteId) is { } site)
            {
                _movement = new MovementSelection(CreateMovementMap(recruitmentPoint.Coordinate), recruitmentPoint.Coordinate);
                _recruitmentScreen = new RecruitmentScreen(canvas, hero, site, units, assets, recruitmentPoint.Name,
                    () => _recruitmentScreen = null);
            }
        }

        if (capture != CampaignCaptureStage.None && campaign is not null)
            PrepareCapture(capture, campaign, units, campaignId);
        else if (campaignId == "undead-01" && !previewIdleMap && !previewMapPanel && !previewJournalPanel &&
                 previewRecruitmentSiteId is null && !previewQuestHover &&
                 campaign?.CanAccessQuest("arrival") == true && !campaign.CompletedQuestIds.Contains("arrival"))
            OpenQuestDialogue(campaign.Quests.Single(q => q.Id == "arrival"));
        else if (campaignId == "human-01" && restoreSave is null && previewRecruitmentSiteId is null &&
                 !previewIdleMap && !previewMapPanel && !previewJournalPanel && !previewQuestHover)
            VisitPoint(map.PointsOfInterest.Single(point => point.Id == "citadel-briefing"));
        else if (previewRecruitmentSiteId is null && !previewNorthTrail && !previewIdleMap && !previewMapPanel && !previewJournalPanel &&
                 restoreSave is null && startupMessage is null && floraMap && campaign is not null && units is not null &&
                 _pointsByCoordinate.Values.SelectMany(points => points).FirstOrDefault(point => point.Id == "guide-dialogue") is { } guide)
        {
            _movement = new MovementSelection(CreateMovementMap(start), start);
            VisitPoint(guide);
        }

        InitializeTravel(restoreWarning is null ? restoreSave?.AdventurePosition : null, capture);
        _nightBlend = _campaign?.IsNight == true ? 1f : 0f;
        if (restoreWarning is not null) _interactionMessage = restoreWarning;
        if (startupMessage is not null) _interactionMessage = startupMessage;
        if ((restoreSave is null || _campaign?.IsVictory == true) && campaign is not null &&
            _saveProgress is not null && campaignId is not null)
            SaveProgress();
    }

    private void InitializeTravel(MapPosition? savedPosition, CampaignCaptureStage capture)
    {
        if (_map.Navigation is not { } navigation) return;
        _surface = new(navigation, _campaign is not null ? _campaign.IsUnlocked : null);
        var initial = savedPosition ?? _projection.ToArt(
            _projection.Project(_movement.Position, _map.GetTile(_movement.Position)!.Height));
        initial = new AdventurePathfinder(_surface).FindNearestWalkable(initial);
        _travel = new(_surface, initial);
        if (capture == CampaignCaptureStage.HumanDialogueBeforeMorwen &&
            Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") is "archive" or "crypt")
        {
            _travel = new(_surface, navigation.Points["eastern-watch"]);
            _camera.CenterOn(_projection.FromArt(initial));
            return;
        }
        if (capture == CampaignCaptureStage.AfterChoice)
        {
            _travel = new(_surface, navigation.Start);
            var landmark = _points.InteractionPosition(_map.PointsOfInterest.Single(point => point.Id == "pasture-request"));
            _travel.SelectApproach(landmark);
            if (!_travel.SelectApproach(landmark))
                throw new InvalidOperationException("Cannot confirm the capture landmark approach.");
            for (var step = 0; step < 10000 && _travel.IsMoving; step++) _travel.Advance(0.1f);
            if (_travel.IsMoving || !_travel.CanInteractWith(landmark))
                throw new InvalidOperationException("Cannot complete the capture landmark approach.");
            initial = _travel.Position;
        }
        if (!_previewNorthTrail)
        {
            var world = _projection.FromArt(initial);
            _camera = new(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(world.X - 640, world.Y - 300));
        }
    }

    private void PlacePreview(WorldPointOfInterest point, bool center = false)
    {
        _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
        if (!center) return;
        var position = _projection.Project(point.Coordinate, _map.GetTile(point.Coordinate)!.Height);
        _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
            new NumericsVector2(position.X - 640, position.Y - 300));
    }

    private void PrepareCapture(CampaignCaptureStage capture, Campaign campaign, UnitCatalog? units, string? campaignId)
    {
        var map = _map;
        if (capture == CampaignCaptureStage.HumanDialogueBeforeMorwen && campaignId == "human-01" &&
            Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") is "archive" or "crypt")
        {
            EdricPreviewSetup.PrepareDamBattle(campaign);
            if (!campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road", "dam-guard", "eastern-watch"], false)))
                throw new InvalidOperationException("Archive preview unavailable.");
            var id = Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") == "archive"
                ? "citadel-archive" : "dam-asura-recruitment";
            PlacePreview(map.PointsOfInterest.Single(p => p.Id == id));
            return;
        }
        if (capture == CampaignCaptureStage.HumanDialogueBeforeMorwen && campaignId == "human-01" &&
            Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") == "shop")
        {
            campaign.ApplyChoice("citadel-briefing", "begin");
            var barracks = map.PointsOfInterest.Single(p => p.RecruitmentSiteId == "citadel-recruitment");
            PlacePreview(barracks);
            VisitPoint(barracks);
            if (_recruitmentScreen is null) throw new InvalidOperationException("Citadel recruitment unavailable.");
            _recruitmentScreen.CapturePurchasePreview();
            return;
        }
        if (capture == CampaignCaptureStage.HumanUndeadBattle &&
            units is not null && campaignId == "human-01")
        {
            EdricPreviewSetup.PrepareDamBattle(campaign);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "dam-guard");
            PlacePreview(point);
            if (StartEncounter(point) is null)
                throw new InvalidOperationException("Cannot start the undead branch battle capture.");
        }
        else if (capture == CampaignCaptureStage.HumanSafetyPreview &&
            units is not null && campaignId == "human-01")
        {
            var point = EdricPreviewSetup.PrepareSafety(campaign, map, units);
            PlacePreview(point, center: true);
            _hover = point.Coordinate;
            VisitPoint(point);
        }
        else if ((capture is CampaignCaptureStage.HumanDialogue or CampaignCaptureStage.HumanDialogueBeforeMorwen or
            CampaignCaptureStage.HumanDialogueAfterMorwen or CampaignCaptureStage.HumanDialogueChoices) &&
            units is not null && campaignId == "human-01")
        {
            var point = EdricPreviewSetup.PrepareDialogue(campaign, map, capture);
            PlacePreview(point);
            VisitPoint(point);
            if (capture == CampaignCaptureStage.HumanDialogueBeforeMorwen)
            {
                if (Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") == "pilot")
                    OpenQuestDialogue(campaign.Quests.Single(q => q.Id == "boat-manifest"));
                _questScreen?.PrepareDialogueLinePreview(0);
            }
            else if (capture == CampaignCaptureStage.HumanDialogueAfterMorwen)
                _questScreen?.PrepareDialogueLinePreview(3);
            else
                _questScreen?.PrepareChoicePreview();
        }
        else if (capture == CampaignCaptureStage.HumanJournalSummary &&
            campaignId == "human-01")
        {
            EdricPreviewSetup.PrepareJournal(campaign);
            _panels.SelectQuestDetails("old-customs");
        }
        else if ((capture is CampaignCaptureStage.MorwenBattle or CampaignCaptureStage.MorwenSiege or
                  CampaignCaptureStage.MorwenSiegePreview) &&
            units is not null && campaignId == "undead-01")
            PrepareMorwenBattle(capture, campaign, units);
        else if (campaignId == "undead-01" && capture is CampaignCaptureStage.MorwenCrypt or
                 CampaignCaptureStage.MorwenRootsMap or CampaignCaptureStage.MorwenDialogue or
                 CampaignCaptureStage.MorwenEpilogue or CampaignCaptureStage.MorwenEpilogueSecond or
                 CampaignCaptureStage.MorwenEpilogueThird)
            PrepareMorwenScene(capture, campaign);
        else if (capture == CampaignCaptureStage.AfterChoice)
        {
            if (!campaign.ApplyChoice("guide-introduction", "begin").Success ||
                !campaign.ApplyChoice("pasture-choice", "help").Success)
                throw new InvalidOperationException("Cannot prepare the completed-choice capture.");
            var point = map.PointsOfInterest.Single(point => point.Id == "pasture-request");
            PlacePreview(point);
        }
        else if (units is not null)
            PrepareEncounter(capture, campaign);
    }

    private void PrepareEncounter(CampaignCaptureStage capture, Campaign campaign)
    {
        var map = _map;
        var encounter = campaign.Encounters.First(candidate => campaign.CanAccessEncounter(candidate.Id));
        var point = map.PointsOfInterest.Single(candidate => candidate.Id == encounter.PointOfInterestId);
        if (capture != CampaignCaptureStage.EmptyEncounter) CampaignCaptureSetup.RecruitParty(campaign);
        PlacePreview(point, center: true);
        _hover = point.Coordinate;
        VisitPoint(point);
        if (capture is CampaignCaptureStage.Combat or CampaignCaptureStage.Result or CampaignCaptureStage.Returned)
        {
            var session = StartEncounter(point);
            if (session is null) throw new InvalidOperationException("Cannot start campaign capture encounter.");
            if (capture is CampaignCaptureStage.Result or CampaignCaptureStage.Returned)
            {
                BattleCaptureSetup.Advance(session.Battle, BattleCaptureStage.Result);
                if (capture == CampaignCaptureStage.Returned && !ReturnFromBattle(session).Success)
                    throw new InvalidOperationException("Cannot resolve campaign capture encounter.");
            }
        }
    }

    private void PrepareMorwenBattle(CampaignCaptureStage capture, Campaign campaign, UnitCatalog units)
    {
        var map = _map;
        if (capture is CampaignCaptureStage.MorwenSiege or CampaignCaptureStage.MorwenSiegePreview)
            CampaignCaptureSetup.PrepareMorwenSiege(campaign, map, units);
        else if (!campaign.ApplyChoice("arrival", "begin").Success)
            throw new InvalidOperationException("Cannot prepare the Morwen opening battle capture.");

        var siegeCapture = capture is CampaignCaptureStage.MorwenSiege or CampaignCaptureStage.MorwenSiegePreview;
        var encounterId = siegeCapture ? "last-grove" : "roots-at-gate";
        var encounter = campaign.Encounters.Single(candidate => candidate.Id == encounterId);
        var point = map.PointsOfInterest.Single(candidate => candidate.Id == encounter.PointOfInterestId);
        PlacePreview(point, center: true);
        if (capture == CampaignCaptureStage.MorwenSiegePreview)
        {
            VisitPoint(point);
            if (Environment.GetEnvironmentVariable("THREEROOTS_ENDING_PREVIEW") == "siege")
                _siegeIntro = point;
        }
        else
        {
            if (StartEncounter(point) is not { } session)
                throw new InvalidOperationException("Cannot start the Morwen battle capture.");
            if (siegeCapture)
            {
                var battle = session.Battle;
                while (battle.ActiveUnit is not null) battle.EndActivation();
                battle.StartRound();
                return;
            }
            CampaignCaptureSetup.AdvanceToMorwenAbility(session);
            if (!_battleScreen!.PrepareMorwenRaisePreview())
                throw new InvalidOperationException("The Morwen battle capture has no casualties to raise.");
        }
    }

    private void PrepareMorwenScene(CampaignCaptureStage capture, Campaign campaign)
    {
        var map = _map;
        if (capture == CampaignCaptureStage.MorwenCrypt)
        {
            CampaignCaptureSetup.PrepareMorwenCrypt(campaign);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "root-vault");
            PlacePreview(point);
            VisitPoint(point);
            if (int.TryParse(Environment.GetEnvironmentVariable("THREEROOTS_MEMORY_PAGE"), out var page))
                _cryptScreen?.PreviewMemory(page);
        }
        else if (capture == CampaignCaptureStage.MorwenRootsMap)
        {
            if (Environment.GetEnvironmentVariable("THREEROOTS_MORWEN_SCENE") == "army" && _units != null)
            {
                CampaignCaptureSetup.PrepareMorwenSiege(campaign, map, _units);
                var site = campaign.RecruitmentSites.Single(s => s.Id == "undead-bell-t3");
                _recruitmentScreen = new RecruitmentScreen(_canvas, _hero, site, _units, _assets,
                    map.PointsOfInterest.Single(p => p.RecruitmentSiteId == site.Id).Name,
                    () => _recruitmentScreen = null);
                return;
            }
            if (Environment.GetEnvironmentVariable("THREEROOTS_MORWEN_SCENE") == "edric-stand")
            {
                CampaignCaptureSetup.PrepareMorwenEpilogue(campaign, execute: true, beforeEdric: true);
                var crossing = map.PointsOfInterest.Single(p => p.Id == "final-resolution");
                PlacePreview(crossing, center: true);
                if (StartEncounter(crossing) is null)
                    throw new InvalidOperationException("Cannot preview the crossing.");
                return;
            }
            CampaignCaptureSetup.PrepareMorwenRootsMap(campaign);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "root-vault");
            PlacePreview(point, center: true);
            var mode = Environment.GetEnvironmentVariable("THREEROOTS_MORWEN_SCENE");
            if (mode is "delivery" or "delivery-map")
            {
                campaign.ApplyChoice("seed-cart", "let-seeds-pass");
                foreach (var location in map.PointsOfInterest.Where(p => p.RecruitmentSiteId is not null))
                    campaign.VisitRecruitmentSite(location, location.Coordinate);
                if (mode == "delivery") OpenDelivery();
            }
        }
        else if (capture == CampaignCaptureStage.MorwenDialogue)
        {
            CampaignCaptureSetup.PrepareMorwenDialogue(campaign);
            var preview = Environment.GetEnvironmentVariable("THREEROOTS_MORWEN_SCENE");
            if (preview == "ferry-trip")
            {
                if (!campaign.ApplyChoice("ferryman", "release-ferryman").Success)
                    throw new InvalidOperationException("Cannot prepare the ferry preview.");
                VisitFerry();
                return;
            }
            var scene = preview switch
            {
                "choir" or "choir-before" or "voices" => "last-refrain",
                "mother" => "arrival",
                "scribe" => "scribe-ledger",
                "gardener" => "seed-cart",
                "ferryman" => "ferryman",
                _ => "fugitives"
            };
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == scene);
            PlacePreview(point);
            OpenQuestDialogue(campaign.Quests.Single(quest => quest.Id == scene));
            _questScreen?.PrepareDialogueLinePreview(preview switch
            {
                "voices" => 8,
                "watchman" => 2,
                "choir" => 6,
                "choir-before" => 5,
                _ => 0
            });
        }
        else
        {
            var ending = Environment.GetEnvironmentVariable("THREEROOTS_ENDING_PREVIEW");
            CampaignCaptureSetup.PrepareMorwenEpilogue(campaign, ending == "execute", ending == "exchange");
            _showResults = ending == "results";
            _morwenEpiloguePage = capture switch
            {
                CampaignCaptureStage.MorwenEpilogueSecond => 1,
                CampaignCaptureStage.MorwenEpilogueThird => 2,
                _ => 0
            };
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "final-resolution");
            PlacePreview(point, center: true);
        }
    }

    private bool? _islandEndingPreview;

    internal void PrepareIslandPreview(string scene)
    {
        _questScreen = null;
        if (scene == "split")
        {
            var down = new MouseState(521, 644, 0, ButtonState.Pressed, 0, 0, 0, 0);
            var up = new MouseState(765, 644, 0, ButtonState.Released, 0, 0, 0, 0);
            _armyDrag.Update(down, default, new KeyboardState(Keys.LeftShift), default);
            _armyDrag.Update(up, down, default, default);
            return;
        }
        if (scene is "help" or "refuse") _islandEndingPreview = scene == "help";
        else if (scene == "landing") _siegeIntro = _map.PointsOfInterest.Single(p => p.Id == "final-landing");
        else OpenQuestDialogue(_campaign!.Quests.Single(q => q.Id == scene));
    }

    internal void PrepareSitePlacementPreview(string siteId)
    {
        _questScreen = null;
        _encounterScreen = null;
        if (_map.Navigation is not { } navigation || !navigation.Points.TryGetValue(siteId, out var anchor)) return;
        _camera.CenterOn(_projection.FromArt(anchor) + new NumericsVector2(0, -40));
    }

    internal void PrepareHumanDamPreview()
    {
        _questScreen = null;
        _encounterScreen = null;
        _camera.CenterOn(_projection.FromArt(new MapPosition(770, 690)));
        if (_travel is not null) _travelInput.Hover(_travel, new MapPosition(770, 690));
    }

    internal void CaptureRecruitmentPurchasePreview() => _recruitmentScreen?.CapturePurchasePreview();

    private float _nightBlend;
    private bool _previewNight;
    internal void PrepareNightPreview() { _previewNight = true; _nightBlend = 1f; }

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {
        _nightBlend = BattleLighting.AdvanceFade(_nightBlend,
            _previewNight || _campaign?.IsNight == true ? 1f : 0f, elapsedSeconds);
        _idleSeconds = (_idleSeconds + Math.Clamp(elapsedSeconds, 0f, 0.1f)) % 60f;
        var zoomChanged = _zoom.Update(mouse.ScrollWheelValue,
            _travel is not null && !HasOpenModal && _siegeIntro is null &&
            mouse.X is >= 0 and < 1280 && mouse.Y is >= 0 and < MapViewportHeight);
        if (zoomChanged) ResizeMap(_canvas.UiScale);
        _currentMouse = mouse;
        _currentKeyboard = keyboard;
        if (_siegeIntro is not null)
        {
            if (ContinueScene(mouse, keyboard))
            {
                var point = _siegeIntro;
                _siegeIntro = null;
                StartEncounter(point);
            }
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }
        IGameScreen? modal = (IGameScreen?)_ferryScreen ?? _battleScreen ?? (IGameScreen?)_encounterScreen ?? _recruitmentScreen;
        if (modal is not null)
        {
            modal.Update(mouse, keyboard, elapsedSeconds);
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }
        if (_cryptScreen is not null)
        {
            _cryptScreen.Update(mouse, keyboard, elapsedSeconds);
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }
        if (_questScreen is not null)
        {
            _questScreen.Update(mouse, keyboard);
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        var clicked = mouse.LeftButton == ButtonState.Pressed &&
                      _previousMouse.LeftButton == ButtonState.Released;
        if (_panels.ActivePanel == ExplorationPanelKind.None && _campaign is { IsVictory: false, IsDefeated: false } &&
            _armyDrag.Update(mouse, _previousMouse, keyboard, _previousKeyboard))
        {
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }
        if (IsPressed(keyboard, _previousKeyboard, Keys.F3)) ShowNavigation = !ShowNavigation;
        if (_panels.HandleInput(_campaign, mouse, clicked, keyboard, _previousKeyboard))
        {
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        if (_campaign?.IsDefeated == true || _campaign?.IsVictory == true)
        {
            if (_campaign.IsVictory && _map.Id == "undead-01" && !_showResults)
                UpdateMorwenEpilogue(mouse, keyboard);
            else if (_showResults && IsPressed(keyboard, _previousKeyboard, Keys.Left))
                _showResults = false;
            else if (IsPressed(keyboard, _previousKeyboard, Keys.Enter) ||
                     clicked && CampaignEndingRenderer.MenuButton.Contains(mouse.Position))
                _exit();
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        var pointer = new NumericsVector2(mouse.X, mouse.Y);
        if (_travel is not null)
        {
            UpdateFreeTravel(pointer, clicked, keyboard, elapsedSeconds);
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }
        _camera.CenterOn(_projection.Project(_movement.Position, _map.GetTile(_movement.Position)!.Height));
        if (mouse.Y < MapViewportHeight && mouse.X >= 0 && mouse.X < 1280)
        {
            _hover = _projection.TryPick(_camera.ToWorld(pointer), out var coordinate) ? coordinate : null;
        }
        else _hover = null;

        if (IsPressed(keyboard, _previousKeyboard, Keys.E)) InspectCurrentPointOfInterest();
        if (clicked && mouse.Y < MapViewportHeight && _hover is { } target)
        {
            _interactionMessage = null;
            if (target == _movement.Position && _pointsByCoordinate.ContainsKey(target))
                VisitPointAt(target);
            else if (_movement.Select(target))
            {
                SaveProgress();
                if (_pointsByCoordinate.ContainsKey(target)) VisitPointAt(target);
            }
        }

        _previousMouse = mouse;
        _previousKeyboard = keyboard;
    }

    private static bool IsPressed(KeyboardState current, KeyboardState previous, Keys key) =>
        current.IsKeyDown(key) && !previous.IsKeyDown(key);

    private void InspectCurrentPointOfInterest()
    {
        if (_pointsByCoordinate.ContainsKey(_movement.Position))
            VisitPointAt(_movement.Position);
        else
            _interactionMessage = null;
    }

    private void VisitPoint(WorldPointOfInterest point)
    {
        if (_travel is not null)
        {
            _travel.Stop();
            _travelInput.ClearDestination();
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
        }
        if (_campaign is not null && _units is not null)
        {
            if (point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase))
            {
                if (point.Id == "ferryman" && _campaign.CanVisitFerry)
                {
                    VisitFerry();
                    return;
                }
                var quest = _campaign.Quests.FirstOrDefault(candidate => candidate.PointOfInterestId == point.Id);
                if (quest is not null && (quest.Id == "root-vault" || !_campaign.CompletedQuestIds.Contains(quest.Id)))
                {
                    if (!_campaign.CompletedQuestIds.Contains(quest.Id) && !_campaign.CanAccessQuest(quest.Id))
                    {
                        _interactionMessage = quest.Id switch
                        {
                            "bell-house" => "СНАЧАЛА НУЖНО ПРОЙТИ СЕВЕРНУЮ ПЕРЕПРАВУ.",
                            "old-customs" => "СНАЧАЛА ЗАПИШИТЕ ПОКАЗАНИЯ В ДОМЕ КОЛОКОЛА.",
                            "dam-approach" => "ПЛОТИНА ОТКРОЕТСЯ ТОЛЬКО ПОСЛЕ ВЫБОРА В ТАМОЖНЕ.",
                            _ => "СНАЧАЛА ВЫПОЛНИТЕ ПРЕДЫДУЩЕЕ УСЛОВИЕ КАМПАНИИ."
                        };
                        return;
                    }
                    if (quest.Id == "root-vault" && _map.Id == "undead-01")
                    {
                        _cryptScreen = new CryptExplorationScreen(_canvas, _assets,
                            () =>
                            {
                                _pausedCrypt = _cryptScreen;
                                _cryptScreen = null;
                                OpenQuestDialogue(quest);
                            },
                            () => _cryptScreen = null, _currentMouse, _currentKeyboard,
                            _campaign.CryptMemoryRead, () =>
                            {
                                _campaign.FinishCryptMemory();
                                SaveProgress();
                            });
                        if (_campaign.SelectedChoiceIds.TryGetValue(quest.Id, out var previous))
                            _cryptScreen.Resume(true, _currentMouse, _currentKeyboard, previous == "seal-path");
                        return;
                    }
                    OpenQuestDialogue(quest);
                    return;
                }
            }
            var encounter = _campaign.Encounters.FirstOrDefault(candidate => candidate.PointOfInterestId == point.Id);
            if (encounter is not null && _campaign.CompletedEncounterIds.Contains(encounter.Id))
            {
                _interactionMessage = "ДОЗОР УЖЕ ПОБЕЖДЁН. ПУТЬ СВОБОДЕН.";
                return;
            }
            if (encounter is not null && _campaign.CanAccessEncounter(encounter.Id))
            {
                var safetyPreview = _campaign.PreviewEncounterSafetySupply(encounter.Id, _units, _movement.Position);
                if (!safetyPreview.Success)
                {
                    _interactionMessage = safetyPreview.Message;
                    return;
                }
                _encounterScreen = new EncounterScreen(_canvas, _assets, _units, safetyPreview, encounter, _hero.Army.Formation,
                    () =>
                    {
                        if (encounter.Id is "last-grove" or "final-landing") _siegeIntro = point;
                        else StartEncounter(point);
                    },
                    () => _encounterScreen = null, _currentMouse, _currentKeyboard);
                return;
            }
            if (encounter is not null && !_campaign.CanAccessEncounter(encounter.Id))
            {
                _interactionMessage = "ПРОХОД ПОКА ЗАКРЫТ. НУЖНО ВЫПОЛНИТЬ УСЛОВИЕ КАМПАНИИ.";
                return;
            }
        }
        if (point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) &&
            _campaign is not null && _units is not null &&
            _campaign.TryGetRecruitmentSiteAt(point, _movement.Position, out var site) && site is not null)
        {
            if (_map.Id == "undead-01" && _campaign.VisitRecruitmentSite(point, _movement.Position))
                SaveProgress();
            _recruitmentScreen = new RecruitmentScreen(_canvas, _hero, site, _units, _assets, point.Name,
                () => _recruitmentScreen = null, SaveProgress, _currentMouse, _currentKeyboard);
            return;
        }

        _interactionMessage = $"ВЫ ПОДОШЛИ К МЕСТУ: {point.Name}";
    }

    private void VisitFerry()
    {
        var campaign = _campaign!;
        if (campaign.Ferry is not { } trip || campaign.FerryBattlesLeft > 0)
        {
            _ferryScreen = new FerryScreen(_canvas, _assets, _units!, campaign, () =>
            {
                _ferryScreen = null;
                SaveProgress();
            }, _currentMouse, _currentKeyboard);
            return;
        }

        var original = campaign.Quests.Single(q => q.Id == "ferryman").Dialogue!;
        var scene = new QuestDialogue(original.BackgroundKey, original.Participants,
        [
            new("ferryman", "Пересчитай их, пока я лодку привязываю. В два захода вёз. Чуть бортом воды не зачерпнули."),
            new("morwen", "Все нашли своих?"),
            new("ferryman", "Все. Один ещё на берегу за весло ухватился. Думал, товарища его оставлю."),
            new("morwen", "Отпусти верёвку. Я привяжу. Ступай к дочери.")
        ], original.StageBackgroundKey);
        var label = $"Принять в армию. {_units!.Get(trip.UnitId)!.Name} — {trip.Count * 2}";
        var quest = new Quest("ferry-return", "У старой пристани", [new("collect", label, 0, 0)], dialogue: scene);
        _questScreen = new QuestChoiceScreen(_canvas, _assets, quest, _ =>
        {
            _questScreen = null;
            if (campaign.CollectFerry()) SaveProgress();
            else _interactionMessage = "НУЖНО СВОБОДНОЕ МЕСТО В АРМИИ.";
        }, () => _questScreen = null, _currentMouse, _currentKeyboard);
    }

    private void OpenQuestDialogue(Game.Core.Campaigns.Quest quest) =>
        _questScreen = new QuestChoiceScreen(_canvas, _assets, quest,
            choiceId => ResolveQuestChoice(quest, choiceId),
            () => CloseQuest(false), _currentMouse, _currentKeyboard);

    private void CloseQuest(bool resolved)
    {
        _questScreen = null;
        if (_pausedCrypt is null) return;
        _cryptScreen = _pausedCrypt;
        _pausedCrypt = null;
        _cryptScreen.Resume(resolved, _currentMouse, _currentKeyboard,
            _campaign!.SelectedChoiceIds.GetValueOrDefault("root-vault") == "seal-path");
    }

    private void VisitPointAt(HexCoord coordinate)
    {
        if (!_pointsByCoordinate.TryGetValue(coordinate, out var points)) return;
        var quest = points.FirstOrDefault(point => point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase) &&
            _campaign?.Quests.Any(candidate => candidate.PointOfInterestId == point.Id &&
                !_campaign.CompletedQuestIds.Contains(candidate.Id)) == true);
        if (quest is not null) { VisitPoint(quest); return; }
        var encounterPoint = _campaign?.FindEncounterPointAt(_map, coordinate);
        if (encounterPoint is not null) { VisitPoint(encounterPoint); return; }
        var recruitment = points.FirstOrDefault(point => point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase));
        if (recruitment is not null) { VisitPoint(recruitment); return; }
        VisitPoint(points[0]);
    }

    private void ResolveQuestChoice(Game.Core.Campaigns.Quest quest, string choiceId)
    {
        var result = _campaign!.ApplyChoice(quest.Id, choiceId);
        CloseQuest(result.Success);
        if (!result.Success)
        {
            _interactionMessage = result.Message;
            return;
        }
        RefreshCampaignNavigation();
        SaveProgress();
        if (_cryptScreen is not null) return;
        if (quest.Id == "ferryman" && _campaign.CanVisitFerry) { VisitFerry(); return; }
        var branchBattle = _campaign.Encounters.FirstOrDefault(encounter =>
            _campaign.CanAccessEncounter(encounter.Id) &&
            _map.PointsOfInterest.Any(point => point.Id == encounter.PointOfInterestId &&
                                               point.Coordinate == _movement.Position));
        if (branchBattle is not null)
        {
            var point = _map.PointsOfInterest.Single(candidate => candidate.Id == branchBattle.PointOfInterestId);
            VisitPoint(point);
        }
        else if (quest.Id == "guide-introduction")
            _interactionMessage = "КРЕСТЬЯНСКОЕ ПАСТБИЩЕ — К ЮГУ ПО ТРОПЕ.";
        else if (_map.Id == "human-01" && quest.Id == "old-customs")
            _interactionMessage = choiceId == "raise-watch"
                ? "ЖИВЫЕ УШЛИ С БЕЖЕНЦАМИ. ЭДРИК ОСТАЛСЯ С ПОГИБШИМ ДОЗОРОМ."
                : "ЭДРИК СОХРАНИЛ ОТРЯД. ДО НЕКРОПОЛЯ ЕЩЁ ПРЕДСТОИТ ДОЙТИ.";
        else
            _interactionMessage = "РЕШЕНИЕ ПРИНЯТО.";
    }

    private BattleMap CreateMovementMap(HexCoord currentPosition) => _campaign?.CreateTravelMap(_map, currentPosition) ??
        new BattleMap(_tiles.Select(tile => new BattleTile(tile.Coordinate, tile.Height, tile.IsPassable)));

    private CampaignBattle? StartEncounter(WorldPointOfInterest point)
    {
        var result = _campaign!.TryStartEncounter(point, _movement.Position, _units!);
        if (!result.Success || result.Session is null)
        {
            _encounterScreen?.ShowError();
            return null;
        }
        var session = result.Session;
        _encounterScreen = null;
        _battleScreen = new BattleScreen(_canvas, _assets, _units!, session,
            () => ReturnFromBattle(session), _exit, _currentMouse, _currentKeyboard);
        return session;
    }

    private EncounterResolution ReturnFromBattle(CampaignBattle session)
    {
        var result = _campaign!.ResolveEncounter(session);
        if (!result.Success) return result;
        _battleScreen = null;
        RefreshCampaignNavigation();
        _interactionMessage = result.Victory
            ? $"ПОБЕДА: +{result.GoldAwarded} ЗОЛОТА, +{result.ExperienceAwarded} ОПЫТА. ПОТЕРИ СОХРАНЕНЫ."
            : _campaign.IsDefeated
                ? "ПОРАЖЕНИЕ. АРМИЯ УНИЧТОЖЕНА. КАМПАНИЯ ЗАВЕРШЕНА."
                : "ПОРАЖЕНИЕ. ПОТЕРИ СОХРАНЕНЫ. МОЖНО ВЕРНУТЬСЯ К ПОСЕЛЕНИЮ И ПОПОЛНИТЬ ОТРЯД.";
        SaveProgress();
        return result;
    }

    private void RefreshCampaignNavigation()
    {
        var movementPosition = _movement.Position;
        _movement = new MovementSelection(CreateMovementMap(movementPosition), movementPosition);
        if (_travel is null) return;
        _travel.RefreshNavigation();
        _surface = _travel.Surface;
        _travelInput.ClearDestination();
    }

    private void SaveProgress()
    {
        if (_campaign is not null) _saveProgress?.Invoke(_campaign, _movement.Position, _travel?.Position);
    }

    public void Draw()
    {
        if (_islandEndingPreview is { } helped)
        {
            _ending.DrawIslandVictory(helped);
            return;
        }
        if (_cryptScreen is not null)
        {
            _cryptScreen.Draw();
            return;
        }
        if (_siegeIntro is not null)
        {
            if (_map.Id == "flora-01")
            {
                StoryFrame.Draw(_canvas, _assets, _font, "cut.landing",
                    "— Видишь знамя у воды? Там их предводитель.",
                    "— Вижу. Оставьте им дорогу к лодкам. Пусть уходят.", "ENTER — В БОЙ");
                return;
            }
            StoryFrame.Draw(_canvas, _assets, _font, "cut.siege",
                "— За ворота! Я их задержу! — крикнула Лиара стражам.",
                "Она ударила посохом о камень. Под ногами переднего ряда вздыбились корни.",
                "ENTER — В БОЙ");
            return;
        }
        if (_battleScreen is not null)
        {
            _battleScreen.Draw();
            return;
        }
        if (_recruitmentScreen is not null)
        {
            _recruitmentScreen.Draw();
            return;
        }

        _canvas.SwitchLayer(_mapScale);
        using (_canvas.PushTint(BattleLighting.ExplorationTint(_nightBlend)))
            _renderer.Draw(_map, _projection, _camera, _movement.Position,
                _movement.Path.IsReachable ? _movement.Path.Coordinates : Array.Empty<HexCoord>(), _hover,
                _points.VisibleIdleActors(), _idleSeconds,
                drawHero: !_previewNorthTrail, travel: _travel,
                hoverPosition: HasOpenModal || _travelInput.HoverPoint is not null ? null : _travelInput.HoverPosition, showNavigation: ShowNavigation,
                cryptResolved: _campaign?.CompletedQuestIds.Contains("root-vault") == true,
                hoverRoute: HasOpenModal ? null : _travelInput.HoverRoute,
                detailedTerrain: _currentKeyboard.IsKeyDown(Keys.LeftAlt) || _currentKeyboard.IsKeyDown(Keys.RightAlt),
                activeQuestPoints: _points.ActiveQuestPoints(), activeEncounterPoints: _points.ActiveEncounterPoints(),
                activeRecruitmentPoints: _points.ActiveRecruitmentPoints());
        _necropolis.Draw(_campaign, _camera);
        _canvas.SwitchLayer(_canvas.UiScale);
        _hud.DrawPlaque(_hero, _map.Name, _previewNight || _campaign?.IsNight == true, _campaign?.CompletedBattleCount ?? 0);
        if (CanOrder)
        {
            var r = DeliveryButton;
            _canvas.Rect(r.X, r.Y, r.Width, r.Height, new Color(34, 25, 40));
            _canvas.Frame(r.X, r.Y, r.Width, r.Height, new Color(215, 169, 97), 2);
            _font.Draw("N — ПОДКРЕПЛЕНИЯ", r.X + 32, r.Y + 13, Color.Wheat, 2);
        }
        if (!HasOpenModal && Shortcut() is { } route)
        {
            _canvas.Rect(450, 537, 380, 40, new Color(34, 25, 40));
            _canvas.Frame(450, 537, 380, 40, new Color(215, 169, 97), 2);
            _font.Draw("T — " + route.Label, 470, 550, Color.Wheat, 2);
        }
        var hoveredPoint = _travel is not null ? _travelInput.HoverPoint : _hover is { } coordinate && _pointsByCoordinate.TryGetValue(coordinate, out var points)
            ? points.FirstOrDefault() : null;
        _hud.Draw(_hero, hoveredPoint, CurrentActionText(hoveredPoint));
        if (_campaign?.IsDefeated == true || _campaign?.IsVictory == true)
        {
            _ending.Draw(_morwenEpiloguePage, _showResults);
            if (!_campaign.IsVictory || _map.Id != "undead-01" || _showResults)
                _ending.DrawMenuButton();
        }
        _encounterScreen?.Draw();
        _questScreen?.Draw();
        _ferryScreen?.Draw();
        _armyDrag.Draw();
        if (_panels.ActivePanel == ExplorationPanelKind.Map)
            _panels.DrawMap(_map, _projection, _campaign, _movement.Position, _travel?.Position, ShowNavigation, _nightBlend);
        else if (_panels.ActivePanel == ExplorationPanelKind.Journal)
            _panels.DrawJournal(_campaign, _map);
    }

    private void UpdateMorwenEpilogue(MouseState mouse, KeyboardState keyboard)
    {
        if (IsPressed(keyboard, _previousKeyboard, Keys.Left))
        {
            if (_showResults) _showResults = false;
            else _morwenEpiloguePage = Math.Max(0, _morwenEpiloguePage - 1);
        }
        else if (ContinueScene(mouse, keyboard))
        {
            if (_morwenEpiloguePage < 2) _morwenEpiloguePage++;
            else _showResults = true;
        }
    }

    private bool ContinueScene(MouseState mouse, KeyboardState keyboard) =>
        IsPressed(keyboard, _previousKeyboard, Keys.Right) ||
        IsPressed(keyboard, _previousKeyboard, Keys.Enter) ||
        IsPressed(keyboard, _previousKeyboard, Keys.Space) ||
        mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Released;

    private string CurrentActionText(WorldPointOfInterest? hoveredPoint)
    {
        if (_interactionMessage is not null) return _interactionMessage;
        if (_travel is not null)
        {
            if (_travel.IsMoving) return "В ПУТИ. ЛКМ — ВЫБРАТЬ НОВЫЙ МАРШРУТ.";
            if (_travel.Destination is not null)
                return _travel.Preview.IsReachable ? "ЛКМ ЕЩЁ РАЗ — ИДТИ ПО МАРШРУТУ" : "ПУТЬ ПЕРЕКРЫТ";
            if (_points.NearestVisiblePoint(_travel, _travel.Position, AdventureTravel.InteractionRadius) is { } nearby)
                return hoveredPoint?.Id == nearby.Id
                    ? "ЛКМ / E — ОСМОТРЕТЬ МЕСТО" : "E — ОСМОТРЕТЬ БЛИЖАЙШЕЕ МЕСТО";
            return hoveredPoint is not null ? "ЛКМ — ПОДОЙТИ К МЕСТУ" : "ЛКМ — ВЫБРАТЬ ЛЮБУЮ ТОЧКУ ТРОПЫ";
        }
        if (hoveredPoint is not null && hoveredPoint.Coordinate != _movement.Position)
            return "ЛКМ — ПУТЬ  /  ЕЩЁ РАЗ — ИДТИ";
        if (_movement.Destination is not null)
            return _movement.Path.IsReachable ? $"МАРШРУТ: {_movement.Path.Cost} ШАГОВ" : "ПУТЬ ПЕРЕКРЫТ";
        return _pointsByCoordinate.ContainsKey(_movement.Position) ? "E — ОСМОТРЕТЬ МЕСТО" : "ЛКМ — ВЫБРАТЬ ЦЕЛЬ";
    }

    private static readonly Rectangle DeliveryButton = new(24, 537, 272, 40);
    private bool CanOrder => _map.Id == "undead-01" && _campaign?.HasDelivery == true &&
        _travel is { IsMoving: false } && !HasOpenModal;

    private void OpenDelivery(int index = 0)
    {
        if (_campaign is null || _units is null) return;
        var sites = _campaign.RecruitmentSites.Where(site => _campaign.CanDeliverFrom(site.Id)).ToArray();
        if (sites.Length == 0)
        {
            _interactionMessage = "СНАЧАЛА ПОСЕТИТЕ МЕСТО НАЙМА.";
            return;
        }
        index %= sites.Length;
        var site = sites[index];
        var point = _map.PointsOfInterest.First(p => p.RecruitmentSiteId == site.Id);
        _interactionMessage = null;
        _recruitmentScreen = new RecruitmentScreen(_canvas, _hero, site, _units, _assets, point.Name,
            () => _recruitmentScreen = null, SaveProgress, _currentMouse, _currentKeyboard)
        {
            DeliveryLabel = sites.Length == 1 ? "ДОСТАВКА   1/1" : $"ДОСТАВКА  {index + 1}/{sites.Length}   TAB  СМЕНИТЬ",
            NextSite = sites.Length == 1 ? null : () => OpenDelivery(index + 1)
        };
    }

    private static readonly Rectangle ShortcutButton = new(450, 537, 380, 40);

    private (string To, string Label)? Shortcut()
    {
        if (_map.Id != "undead-01" || _travel is not { IsMoving: false } || _campaign is null) return null;
        bool Near(string id) => _travel.CanInteractWith(
            _points.InteractionPosition(_map.PointsOfInterest.Single(p => p.Id == id)), 38);
        if (_campaign.IsUnlocked("ferryman-shortcut") && _campaign.Ferry is null)
        {
            if (Near("ferryman")) return ("undead-gate-t1", "ЛОДКА К ВОРОТАМ");
            if (Near("undead-gate-t1")) return ("ferryman", "ЛОДКА К ПРИСТАНИ");
        }
        if (_campaign.IsUnlocked("gardener-shortcut"))
        {
            if (Near("seed-cart")) return ("undead-burial-yard-t2", "ТРОПА КО ДВОРУ НАЙМА");
            if (Near("undead-burial-yard-t2")) return ("seed-cart", "ТРОПА К ПОЛЯМ");
        }
        return null;
    }

    private void UpdateFreeTravel(NumericsVector2 pointer, bool clicked, KeyboardState keyboard, float elapsedSeconds)
    {
        var travel = _travel!;
        if (CanOrder && (IsPressed(keyboard, _previousKeyboard, Keys.N) ||
            clicked && DeliveryButton.Contains((int)pointer.X, (int)pointer.Y)))
        {
            OpenDelivery();
            return;
        }
        if (Shortcut() is { } route && (IsPressed(keyboard, _previousKeyboard, Keys.T) ||
            clicked && ShortcutButton.Contains((int)pointer.X, (int)pointer.Y)))
        {
            var point = _map.PointsOfInterest.Single(p => p.Id == route.To);
            var arrival = new AdventurePathfinder(travel.Surface).FindNearestWalkable(_points.InteractionPosition(point));
            _travel = new AdventureTravel(travel.Surface, arrival);
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            _travelInput.ClearDestination();
            _travelInput.Hover(_travel, null);
            _camera.CenterOn(_projection.FromArt(arrival));
            _interactionMessage = null;
            SaveProgress();
            return;
        }
        var saveDue = _travelInput.Advance(travel, elapsedSeconds, out var target);
        _camera.CenterOn(_projection.FromArt(travel.Position));
        if (target is not null) VisitPointAt(target.Coordinate);
        if (saveDue) SaveProgress();
        if (HasOpenModal) return;

        _hover = null;
        _travelInput.Hover(travel, pointer.X >= 0 && pointer.X < 1280 && pointer.Y >= 0 && pointer.Y < MapViewportHeight
            ? _projection.ToArt(_camera.ToWorld(pointer * _mapRatio)) : null, elapsedSeconds);
        if (IsPressed(keyboard, _previousKeyboard, Keys.E) &&
            _points.NearestVisiblePoint(travel, travel.Position, AdventureTravel.InteractionRadius) is { } current)
        {
            VisitPointAt(current.Coordinate);
            SaveProgress();
        }
        if (!clicked || _travelInput.HoverPosition is not { } position || HasOpenModal) return;
        _interactionMessage = null;
        var targetPosition = _travelInput.HoverPoint is not null ? _points.InteractionPosition(_travelInput.HoverPoint) : position;
        if (_travelInput.HoverPoint is not null && travel.CanInteractWith(targetPosition))
        {
            VisitPointAt(_travelInput.HoverPoint.Coordinate);
            SaveProgress();
            return;
        }
        SaveProgress();
        _travelInput.SelectDestination(travel, targetPosition);
    }

    internal void PrepareTravelPreview()
    {
        if (_map.Navigation is not { } navigation) return;
        _surface = new(navigation);
        _travel = new(_surface, new(1290, 545));
        _travel.Select(new(1485, 545));
        var world = _projection.FromArt(_travel.Position);
        _camera.CenterOn(world);
        _questScreen = null;
    }
}
