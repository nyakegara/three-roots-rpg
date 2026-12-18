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
    private readonly WorldMap _map;
    private readonly IReadOnlyList<WorldTile> _tiles;
    private readonly IReadOnlyDictionary<HexCoord, IReadOnlyList<WorldPointOfInterest>> _pointsByCoordinate;
    private readonly AdventureMapProjection _projection;
    private AdventureMapCamera _camera;
    private float _mapRatio = 1;
    private float _mapScale = 1;

    internal void ResizeMap(float uiScale)
    {
        var world = _projection.WorldSize;
        _mapScale = _travel is null ? uiScale :
            Math.Max(1f, MathF.Ceiling(Math.Max(1280 * uiScale / world.X, MapViewportHeight * uiScale / world.Y)));
        var ratio = uiScale / _mapScale;
        if (ratio == _mapRatio) return;
        _mapRatio = ratio;
        var size = new NumericsVector2(1280, MapViewportHeight) * ratio;
        _camera = new AdventureMapCamera(size, world, _projection.FromArt(_travel!.Position) - size / 2);
        _renderer.MapRatio = ratio;
    }
    private readonly AdventureMapRenderer _renderer;
    private readonly ExplorationHud _hud;
    private readonly Hero _hero;
    private readonly Campaign? _campaign;
    private readonly UnitCatalog? _units;
    private MovementSelection _movement;
    private readonly Action _exit;
    private readonly Action<Campaign, HexCoord, MapPosition?>? _saveProgress;
    private AdventureTravel? _travel;
    private AdventureSurface? _surface;
    private MapPosition? _hoverPosition;
    private WorldPointOfInterest? _hoverPoint;
    private WorldPointOfInterest? _travelPoint;
    private float _travelSaveSeconds;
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
    private CryptExplorationScreen? _cryptScreen;
    private int _morwenEpiloguePage;
    private bool _showResults;
    private WorldPointOfInterest? _siegeIntro;
    private readonly ExplorationPanels _panels;
    private ExplorationPanelKind _openPanel;
    private float _idleSeconds;
    public bool ShowNavigation { get; set; }

    public bool HasOpenRecruitmentScreen => _recruitmentScreen is not null;
    public bool IsCampaignDefeated => _campaign?.IsDefeated == true;
    public bool IsCampaignVictory => _campaign?.IsVictory == true;
    public bool HasOpenModal => _recruitmentScreen is not null || _encounterScreen is not null ||
                                _battleScreen is not null || _questScreen is not null ||
                                _cryptScreen is not null ||
                                _openPanel != ExplorationPanelKind.None;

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
        _hero = hero;
        _campaign = campaign;
        _units = units;
        _previewNorthTrail = previewNorthTrail;
        _exit = exit ?? (() => { });
        _saveProgress = saveProgress;
        _campaignId = campaignId;
        _font = new PixelFont(canvas);
        _tiles = map.Tiles.ToArray();
        _pointsByCoordinate = map.PointsOfInterest.GroupBy(point => point.Coordinate)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<WorldPointOfInterest>)group.ToArray());
        var floraMap = map.Id == "flora-01";
        // Flora's commissioned island is a wide 2.2:1 map. Widen the horizontal
        // projection to preserve its coastline and biome proportions at runtime.
        _projection = new AdventureMapProjection(map, floraMap ? 88 : 112, floraMap ? 40 : 56,
            floraMap ? 5 : 10, floraMap ? 2 : 7);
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
        _panels = new ExplorationPanels(canvas, assets);
        _panels.MapSidebar = previewMapPanel && Environment.GetEnvironmentVariable("THREEROOTS_MAP_SIDEBAR") == "1";
        _openPanel = previewMapPanel ? ExplorationPanelKind.Map :
            previewJournalPanel ? ExplorationPanelKind.Journal : ExplorationPanelKind.None;
        _movement = new MovementSelection(CreateMovementMap(start), start);
        if (previewNorthTrail && campaign is not null && floraMap)
        {
            var trail = map.PointsOfInterest.Single(point => point.Id == "north-gate");
            var gatePosition = _projection.Project(trail.Coordinate, map.GetTile(trail.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(gatePosition.X - 640, gatePosition.Y - 300));
        }
        if (previewQuestHover)
            _hover = map.PointsOfInterest.FirstOrDefault(point =>
                !point.Type.Equals("treasure", StringComparison.OrdinalIgnoreCase))?.Coordinate;
        if (previewRecruitmentSiteId is not null && campaign is not null && units is not null)
        {
            var recruitmentPoint = map.PointsOfInterest.FirstOrDefault(point =>
                point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) &&
                point.RecruitmentSiteId == previewRecruitmentSiteId);
            if (recruitmentPoint is not null &&
                campaign.TryGetRecruitmentSiteAt(recruitmentPoint, recruitmentPoint.Coordinate, out var site) &&
                site is not null)
            {
                _movement = new MovementSelection(CreateMovementMap(recruitmentPoint.Coordinate), recruitmentPoint.Coordinate);
                VisitPoint(recruitmentPoint);
            }
        }
        if (capture == CampaignCaptureStage.HumanUndeadBattle && campaign is not null &&
            units is not null && campaignId == "human-01")
        {
            if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
                !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                    ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
                !campaign.ApplyChoice("old-customs", "raise-watch").Success ||
                !campaign.ApplyChoice("dam-approach", "mark-crossing").Success)
                throw new InvalidOperationException("Cannot prepare the undead branch battle capture.");
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "dam-guard");
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            if (StartEncounter(point) is null)
                throw new InvalidOperationException("Cannot start the undead branch battle capture.");
        }
        else if (capture == CampaignCaptureStage.HumanSafetyPreview && campaign is not null &&
            units is not null && campaignId == "human-01")
        {
            if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
                !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                    ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
                !campaign.ApplyChoice("old-customs", "stand-with-living").Success)
                throw new InvalidOperationException("Cannot prepare the human campaign safety preview.");
            if (!campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                    ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)))
                throw new InvalidOperationException("Cannot prepare the human campaign final battle preview.");
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "western-necropolis");
            var previewSave = campaign.CreateSave(campaignId, map.Id, point.Coordinate) with
            {
                Gold = 0,
                Army = [new SavedTroopStack("human.militia", 1)]
            };
            if (!campaign.TryRestoreSave(previewSave, campaignId, campaign.Hero.FactionId!, map, units, out var error))
                throw new InvalidOperationException("Cannot prepare the human campaign safety army: " + error);
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            var position = _projection.Project(point.Coordinate, map.GetTile(point.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(position.X - 640, position.Y - 300));
            _hover = point.Coordinate;
            VisitPoint(point);
        }
        else if ((capture is CampaignCaptureStage.HumanDialogue or CampaignCaptureStage.HumanDialogueBeforeMorwen or
            CampaignCaptureStage.HumanDialogueAfterMorwen or CampaignCaptureStage.HumanDialogueChoices) && campaign is not null &&
            units is not null && campaignId == "human-01")
        {
            var bell = capture == CampaignCaptureStage.HumanDialogueBeforeMorwen &&
                Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") == "bell";
            if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
                !bell && (!campaign.ApplyChoice("bell-house", "take-testimony").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                    ["silent-ford", "flooded-road", "evacuation-road"], false))))
                throw new InvalidOperationException("Cannot prepare the human dialogue capture.");
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == (bell ? "bell-house" : "old-customs"));
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            VisitPoint(point);
            if (capture == CampaignCaptureStage.HumanDialogueBeforeMorwen)
                _questScreen?.PrepareDialogueLinePreview(0);
            else if (capture == CampaignCaptureStage.HumanDialogueAfterMorwen)
                _questScreen?.PrepareDialogueLinePreview(3);
            else
                _questScreen?.PrepareChoicePreview();
        }
        else if (capture == CampaignCaptureStage.HumanJournalSummary && campaign is not null &&
            campaignId == "human-01")
        {
            if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
                !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
                !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                    ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
                !campaign.ApplyChoice("old-customs", "raise-watch").Success)
                throw new InvalidOperationException("Cannot prepare the human journal summary capture.");
            _panels.SelectQuestDetails("old-customs");
        }
        else if ((capture is CampaignCaptureStage.MorwenBattle or CampaignCaptureStage.MorwenSiege or
                  CampaignCaptureStage.MorwenSiegePreview) &&
            campaign is not null && units is not null && campaignId == "undead-01")
        {
            if (capture is CampaignCaptureStage.MorwenSiege or CampaignCaptureStage.MorwenSiegePreview)
                CampaignCaptureSetup.PrepareMorwenSiege(campaign, map, units);
            else if (!campaign.ApplyChoice("arrival", "begin").Success)
                throw new InvalidOperationException("Cannot prepare the Morwen opening battle capture.");

            var siegeCapture = capture is CampaignCaptureStage.MorwenSiege or CampaignCaptureStage.MorwenSiegePreview;
            var encounterId = siegeCapture ? "last-grove" : "roots-at-gate";
            var encounter = campaign.Encounters.Single(candidate => candidate.Id == encounterId);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == encounter.PointOfInterestId);
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            var position = _projection.Project(point.Coordinate, map.GetTile(point.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(position.X - 640, position.Y - 300));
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
                CampaignCaptureSetup.AdvanceToMorwenAbility(session);
                if (!_battleScreen!.PrepareMorwenRaisePreview())
                    throw new InvalidOperationException("The Morwen battle capture has no casualties to raise.");
            }
        }
        else if (capture == CampaignCaptureStage.MorwenCrypt && campaign is not null &&
                 campaignId == "undead-01")
        {
            CampaignCaptureSetup.PrepareMorwenCrypt(campaign);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "root-vault");
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            VisitPoint(point);
            if (int.TryParse(Environment.GetEnvironmentVariable("THREEROOTS_MEMORY_PAGE"), out var page))
                _cryptScreen?.PreviewMemory(page);
        }
        else if (capture == CampaignCaptureStage.MorwenRootsMap && campaign is not null &&
                 campaignId == "undead-01")
        {
            CampaignCaptureSetup.PrepareMorwenRootsMap(campaign);
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == "root-vault");
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            var position = _projection.Project(point.Coordinate, map.GetTile(point.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(position.X - 640, position.Y - 300));
        }
        else if (capture == CampaignCaptureStage.MorwenDialogue && campaign is not null &&
                 campaignId == "undead-01")
        {
            CampaignCaptureSetup.PrepareMorwenDialogue(campaign);
            var preview = Environment.GetEnvironmentVariable("THREEROOTS_MORWEN_SCENE");
            var scene = preview switch
            {
                "choir" or "choir-before" or "voices" => "last-refrain",
                "mother" => "arrival",
                "gardener" => "seed-cart",
                "ferryman" => "ferryman",
                _ => "fugitives"
            };
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == scene);
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            OpenQuestDialogue(campaign.Quests.Single(quest => quest.Id == scene));
            _questScreen?.PrepareDialogueLinePreview(preview switch
            {
                "voices" => 8,
                "watchman" => 2, "choir" => 6, "choir-before" => 5, _ => 0
            });
        }
        else if ((capture is CampaignCaptureStage.MorwenEpilogue or CampaignCaptureStage.MorwenEpilogueSecond or
                  CampaignCaptureStage.MorwenEpilogueThird) && campaign is not null && campaignId == "undead-01")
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
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            var position = _projection.Project(point.Coordinate, map.GetTile(point.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(position.X - 640, position.Y - 300));
        }
        else if (capture == CampaignCaptureStage.AfterChoice && campaign is not null)
        {
            if (!campaign.ApplyChoice("guide-introduction", "begin").Success ||
                !campaign.ApplyChoice("pasture-choice", "help").Success)
                throw new InvalidOperationException("Cannot prepare the completed-choice capture.");
            var point = map.PointsOfInterest.Single(point => point.Id == "pasture-request");
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
        }
        else if (capture != CampaignCaptureStage.None && campaign is not null && units is not null)
        {
            var encounter = campaign.Encounters.First(candidate => campaign.CanAccessEncounter(candidate.Id));
            var point = map.PointsOfInterest.Single(candidate => candidate.Id == encounter.PointOfInterestId);
            if (capture != CampaignCaptureStage.EmptyEncounter) CampaignCaptureSetup.RecruitParty(campaign);
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
            var position = _projection.Project(point.Coordinate, map.GetTile(point.Coordinate)!.Height);
            _camera = new AdventureMapCamera(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                new NumericsVector2(position.X - 640, position.Y - 300));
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
        else if (campaignId == "human-01" && restoreSave is null && previewRecruitmentSiteId is null &&
                 !previewIdleMap && !previewMapPanel && !previewJournalPanel && !previewQuestHover)
            VisitPoint(map.PointsOfInterest.Single(point => point.Id == "citadel-briefing"));
        else if (!previewNorthTrail && !previewIdleMap && !previewMapPanel && !previewJournalPanel &&
                 restoreSave is null && startupMessage is null && floraMap && campaign is not null && units is not null &&
                 _pointsByCoordinate.Values.SelectMany(points => points).FirstOrDefault(point => point.Id == "guide-dialogue") is { } guide)
        {
            _movement = new MovementSelection(CreateMovementMap(start), start);
            VisitPoint(guide);
        }
        if (map.Navigation is { } navigation)
        {
            _surface = new(navigation, campaign is not null ? campaign.IsUnlocked : null);
            var initial = restoreWarning is null && restoreSave?.AdventurePosition is { } saved
                ? saved : _projection.ToArt(_projection.Project(_movement.Position, map.GetTile(_movement.Position)!.Height));
            initial = new AdventurePathfinder(_surface).FindNearestWalkable(initial);
            _travel = new(_surface, initial);
            if (capture == CampaignCaptureStage.AfterChoice)
            {
                _travel = new(_surface, navigation.Start);
                var landmark = InteractionPosition(map.PointsOfInterest.Single(point => point.Id == "pasture-request"));
                _travel.SelectApproach(landmark);
                if (!_travel.SelectApproach(landmark))
                    throw new InvalidOperationException("Cannot confirm the capture landmark approach.");
                for (var step = 0; step < 10000 && _travel.IsMoving; step++) _travel.Advance(0.1f);
                if (_travel.IsMoving || !_travel.CanInteractWith(landmark))
                    throw new InvalidOperationException("Cannot complete the capture landmark approach.");
                initial = _travel.Position;
            }
            if (!previewNorthTrail)
            {
                var world = _projection.FromArt(initial);
                _camera = new(new NumericsVector2(1280, MapViewportHeight), _projection.WorldSize,
                    new NumericsVector2(world.X - 640, world.Y - 300));
            }
        }
        _nightBlend = _campaign?.IsNight == true ? 1f : 0f;
        if (restoreWarning is not null) _interactionMessage = restoreWarning;
        if (startupMessage is not null) _interactionMessage = startupMessage;
        if ((restoreSave is null || _campaign?.IsVictory == true) && campaign is not null &&
            _saveProgress is not null && campaignId is not null)
            SaveProgress();
    }

    private bool? _islandEndingPreview;

    internal void PrepareIslandPreview(string scene)
    {
        _questScreen = null;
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
        IGameScreen? modal = _battleScreen ?? (IGameScreen?)_encounterScreen ?? _recruitmentScreen;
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
        if (IsPressed(keyboard, _previousKeyboard, Keys.F3)) ShowNavigation = !ShowNavigation;
        if (_openPanel != ExplorationPanelKind.None)
        {
            var escapePressed = IsPressed(keyboard, _previousKeyboard, Keys.Escape) ||
                                IsPressed(keyboard, _previousKeyboard, Keys.Back);
            if (_openPanel == ExplorationPanelKind.Journal && _panels.HasQuestDetails && escapePressed)
            {
                _panels.CloseQuestDetails();
            }
            else if (escapePressed ||
                clicked && ExplorationPanels.CloseButton.Contains(mouse.Position) ||
                _openPanel == ExplorationPanelKind.Map && IsPressed(keyboard, _previousKeyboard, Keys.M) ||
                _openPanel == ExplorationPanelKind.Journal && IsPressed(keyboard, _previousKeyboard, Keys.J))
                _openPanel = ExplorationPanelKind.None;
            else if (_openPanel == ExplorationPanelKind.Map &&
                     IsPressed(keyboard, _previousKeyboard, Keys.Tab)) _panels.MapSidebar = !_panels.MapSidebar;
            else if (IsPressed(keyboard, _previousKeyboard, Keys.M)) _openPanel = ExplorationPanelKind.Map;
            else if (IsPressed(keyboard, _previousKeyboard, Keys.J)) _openPanel = ExplorationPanelKind.Journal;
            if (_openPanel == ExplorationPanelKind.Journal)
                _panels.UpdateJournalInput(_campaign, mouse.Position, mouse.ScrollWheelValue, clicked);
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        if (IsPressed(keyboard, _previousKeyboard, Keys.M) ||
            clicked && ExplorationHud.MapButton.Contains(mouse.Position))
            _openPanel = ExplorationPanelKind.Map;
        else if (IsPressed(keyboard, _previousKeyboard, Keys.J) ||
                 clicked && ExplorationHud.JournalButton.Contains(mouse.Position))
            _openPanel = ExplorationPanelKind.Journal;
        if (_openPanel != ExplorationPanelKind.None)
        {
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        if (_campaign?.IsDefeated == true || _campaign?.IsVictory == true)
        {
            if (_campaign.IsVictory && _map.Id == "undead-01") UpdateMorwenEpilogue(mouse, keyboard);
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
            _travelPoint = null;
            _movement = new MovementSelection(CreateMovementMap(point.Coordinate), point.Coordinate);
        }
        if (_campaign is not null && _units is not null)
        {
            if (point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase))
            {
                var quest = _campaign.Quests.FirstOrDefault(candidate => candidate.PointOfInterestId == point.Id);
                if (quest is not null && !_campaign.CompletedQuestIds.Contains(quest.Id))
                {
                    if (!_campaign.CanAccessQuest(quest.Id))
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
                                _cryptScreen = null;
                                OpenQuestDialogue(quest);
                            },
                            () => _cryptScreen = null, _currentMouse, _currentKeyboard);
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
                _encounterScreen = new EncounterScreen(_canvas, _assets, _units, safetyPreview, encounter,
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
            _recruitmentScreen = new RecruitmentScreen(_canvas, _hero, site, _units, _assets, point.Name,
                () => _recruitmentScreen = null, SaveProgress, _currentMouse, _currentKeyboard);
            return;
        }

        _interactionMessage = $"ВЫ ПОДОШЛИ К МЕСТУ: {point.Name}";
    }

    private void OpenQuestDialogue(Game.Core.Campaigns.Quest quest) =>
        _questScreen = new QuestChoiceScreen(_canvas, _assets, quest,
            choiceId => ResolveQuestChoice(quest, choiceId),
            () => _questScreen = null, _currentMouse, _currentKeyboard);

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
        _questScreen = null;
        if (!result.Success)
        {
            _interactionMessage = result.Message;
            return;
        }
        RefreshCampaignNavigation();
        SaveProgress();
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
        _travelPoint = null;
    }

    private void SaveProgress()
    {
        if (_campaign is not null) _saveProgress?.Invoke(_campaign, _movement.Position, _travel?.Position);
    }

    public void Draw()
    {
        if (_islandEndingPreview is { } helped)
        {
            DrawIslandVictory(helped);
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
            VisibleIdleActors(), _idleSeconds,
            drawHero: !_previewNorthTrail, travel: _travel, hoverPosition: _hoverPosition, showNavigation: ShowNavigation,
            activeQuestPoints: ActiveQuestPoints(), activeEncounterPoints: ActiveEncounterPoints(),
            activeRecruitmentPoints: ActiveRecruitmentPoints());
        DrawUndeadWorldChanges();
        _canvas.SwitchLayer(_canvas.UiScale);
        DrawMapPlaque();
        var hoveredPoint = _travel is not null ? _hoverPoint : _hover is { } coordinate && _pointsByCoordinate.TryGetValue(coordinate, out var points)
            ? points.FirstOrDefault() : null;
        _hud.Draw(_hero, _hero.Army.Stacks, hoveredPoint, CurrentActionText(hoveredPoint));
        if (_campaign?.IsDefeated == true || _campaign?.IsVictory == true) DrawCampaignEndingPanel();
        _encounterScreen?.Draw();
        _questScreen?.Draw();
        if (_openPanel == ExplorationPanelKind.Map)
            _panels.DrawMap(_map, _projection, _campaign, _movement.Position, _travel?.Position, ShowNavigation, _nightBlend);
        else if (_openPanel == ExplorationPanelKind.Journal)
            _panels.DrawJournal(_campaign, _map);
    }

    private void DrawUndeadWorldChanges()
    {
        if (_map.Id != "undead-01" || _campaign is null) return;
        var choices = _campaign.SelectedChoiceIds;
        if (choices.GetValueOrDefault("root-vault") is { } rootChoice)
        {
            var vault = ScreenPoint("root-vault");
            if (rootChoice == "seal-path")
            {
                _canvas.Rect((int)vault.X - 15, (int)vault.Y - 19, 30, 17, new Color(83, 75, 63));
                _canvas.Frame((int)vault.X - 15, (int)vault.Y - 19, 30, 17, new Color(199, 183, 142), 2);
                DrawWorldLabel("НИЖНИЙ ХОД ЗАКРЫТ", vault, new Color(91, 83, 67));
            }
            else
            {
                var fields = ScreenPoint("seed-cart");
                var roots = new Color(118, 133, 73);
                var previous = vault;
                for (var i = 1; i <= 16; i++)
                {
                    var next = Vector2.Lerp(vault, fields, i / 16f);
                    next.X += MathF.Sin(i * 1.8f) * 11;
                    _canvas.Line(previous, next, roots, i < 8 ? 4 : 2);
                    _canvas.Line(next, next + new Vector2(i % 2 == 0 ? 17 : -19, 13), roots, 2);
                    previous = next;
                }
                DrawWorldLabel("КОРНИ ОТВЕДЕНЫ К ПОЛЯМ", fields, new Color(74, 84, 55));
            }
        }
        if (choices.GetValueOrDefault("name-garden") is { } namesChoice)
        {
            var garden = ScreenPoint("name-garden");
            var copies = namesChoice == "share-copy";
            var cardWidth = copies ? 7 : 12;
            var cardX = (int)garden.X - (copies ? 9 : 6);
            var cardY = (int)garden.Y - 24;
            _canvas.Rect(cardX, cardY, cardWidth, 14, new Color(205, 190, 145));
            _canvas.Frame(cardX, cardY, cardWidth, 14, new Color(83, 65, 45), 1);
            if (copies)
            {
                _canvas.Rect(cardX + 10, cardY + 2, 7, 14, new Color(218, 202, 158));
                _canvas.Frame(cardX + 10, cardY + 2, 7, 14, new Color(83, 65, 45), 1);
            }
            DrawWorldLabel(copies ? "КОПИИ У СЕМЕЙ" : "ОПИСЬ У МОРВЕН", garden,
                copies ? new Color(91, 82, 61) : new Color(70, 61, 48));
        }
        if (_campaign.CompletedEncounterIds.Contains("last-grove"))
        {
            var grove = ScreenPoint("last-grove");
            _canvas.Line(new Vector2(grove.X - 14, grove.Y - 9), new Vector2(grove.X + 11, grove.Y + 7),
                new Color(135, 91, 68), 4);
            _canvas.Line(new Vector2(grove.X - 11, grove.Y + 8), new Vector2(grove.X + 13, grove.Y - 8),
                new Color(135, 91, 68), 4);
            DrawWorldLabel("РОЩА ПОСЛЕ ОСАДЫ", grove, new Color(73, 52, 43));
        }
        if (choices.GetValueOrDefault("seed-cart") == "let-seeds-pass")
        {
            var seeds = ScreenPoint("seed-cart");
            _canvas.Line(new Vector2(seeds.X, seeds.Y - 8), new Vector2(seeds.X, seeds.Y - 28),
                new Color(131, 146, 81), 3);
            _canvas.Line(new Vector2(seeds.X, seeds.Y - 19), new Vector2(seeds.X - 10, seeds.Y - 24),
                new Color(148, 162, 94), 4);
            _canvas.Line(new Vector2(seeds.X, seeds.Y - 15), new Vector2(seeds.X + 10, seeds.Y - 22),
                new Color(148, 162, 94), 4);
        }
        if (_campaign.IsUnlocked("ferryman-shortcut"))
            DrawWorldLabel("ПРОТОКА ОТКРЫТА", ScreenPoint("ferryman"), new Color(67, 83, 80));
        if (_campaign.IsUnlocked("gardener-shortcut"))
            DrawWorldLabel("ПУТЬ КО ДВОРУ ОТКРЫТ", ScreenPoint("seed-cart"), new Color(74, 84, 55));

        Vector2 ScreenPoint(string pointId)
        {
            var point = _map.PointsOfInterest.Single(candidate => candidate.Id == pointId);
            return _camera.ToScreen(_projection.ProjectPoint(point));
        }

        void DrawWorldLabel(string text, Vector2 anchor, Color fill)
        {
            var width = text.Length * 6 + 12;
            var x = Math.Clamp((int)anchor.X - width / 2, 8, 1272 - width);
            var y = Math.Clamp((int)anchor.Y - 48, 76, 550);
            _canvas.Rect(x, y, width, 18, fill * .9f);
            _font.Draw(text, x + 6, y + 5, new Color(235, 222, 188), 1);
        }
    }

    private IReadOnlyDictionary<string, string> VisibleIdleActors()
    {
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (_map.Id == "flora-01")
        {
            actors["guide-dialogue"] = "unit.flora.thorn-guard.idle";
            if (_campaign is null) return actors;
            if (!_campaign.CompletedQuestIds.Contains("pasture-choice"))
                actors["pasture-request"] = "unit.human.militia.idle";
            if (_campaign.CanAccessRecruitmentSite("peasant-recruitment"))
                actors["peasant-recruitment"] = "unit.human.militia.idle";
        }
        if (_campaign is null || _units is null) return actors;

        foreach (var encounter in _campaign.Encounters.Where(encounter => _campaign.CanAccessEncounter(encounter.Id)))
        {
            var unit = encounter.EnemyArmy
                .Select(stack => _units.Get(stack.UnitTypeId))
                .Where(candidate => candidate is not null)
                .OrderByDescending(candidate => candidate!.RecruitmentCost)
                .FirstOrDefault();
            if (unit is not null) actors[encounter.PointOfInterestId] = unit.ArtKey + ".idle";
        }
        return actors;
    }

    private void DrawCampaignEndingPanel()
    {
        if (_map.Id == "flora-01" && _campaign?.IsVictory == true)
        {
            DrawIslandVictory(_campaign.SelectedChoiceIds.GetValueOrDefault("pasture-choice") == "help");
            return;
        }
        if (_map.Id == "human-01" && _campaign?.IsVictory == true)
        {
            var choices = _campaign.SelectedChoiceIds;
            var archive = choices.GetValueOrDefault("old-customs") == "raise-watch";
            _assets.TryDraw(_canvas, archive ? AssetCatalog.HumanCitadelScene : AssetCatalog.HumanBellHouseScene, new Rectangle(0, 0, 1280, 720));
            _canvas.Rect(0, 0, 1280, 720, Color.Black * .35f);
            _canvas.Rect(70, 235, 1140, 440, new Color(31, 24, 21) * .94f);
            _canvas.Frame(70, 235, 1140, 440, Bronze, 3);
            var paper = new Color(232, 214, 174);
            _font.Draw("ГЛАВА II     /     НА СЛЕДУЮЩЕЕ УТРО", 115, 267, Color.Wheat, 2);
            _font.Draw(archive ? "ИМЕНА ИЗ АРХИВА" : "ДВА ВЗМАХА ФАКЕЛОМ", 115, 308, paper, 3);
            string[] lines = archive ?
                ["Морвен вынесла из цитадели мокрую книгу. До утра они с Эдриком",
                 "сушили листы у печи. Первой зашла женщина, которая ждала сына.",
                 "Морвен нашла его имя среди погибших и придвинула ей стул.",
                 "К полудню у дверей стояла очередь. Эдрик сам читал имена."] :
                ["У некрополя стихло. Эдрик поднял факел и дважды махнул им.",
                 "От берега отошла лодка. Следом ещё одна. На последней плыла",
                 "смотрительница. Даже в лодке она пересчитывала детей.",
                 "Утром Эдрик отнёс приказ коменданту. Кто вычеркнул верхние дворы?"];
            var row = 370;
            foreach (var line in lines)
            {
                _font.Draw(line, 115, row, paper, 2);
                row += 30;
            }
            row += 14;
            foreach (var note in new[] {
                choices.GetValueOrDefault("refugee-roll") switch { "leave-copy" => "Семьи сами сверили список дворов.", "take-list" => "Писарь вычеркнул повторные записи.", _ => null },
                choices.GetValueOrDefault("boat-manifest") switch { "leave-copy" => "В Доме колокола лоцман прочёл имена пассажиров.", "sell-rivets" => "Скобы разбитой лодки забрал снабженец.", _ => null },
                choices.GetValueOrDefault("sluice-register") switch { "preserve-marks" => "У свидетелей осталась копия отметок воды.", "salvage-brass" => "На месте латунной шкалы осталась черта на камне.", _ => null }
            })
            {
                if (note is null) continue;
                _font.Draw(note, 115, row, Color.Wheat, 2);
                row += 29;
            }
            _font.Draw("R — НАЧАТЬ ЗАНОВО     ESC — ВЫХОД", 115, 627, paper, 1);
            return;
        }
        if (_map.Id == "undead-01" && _campaign is not null)
        {
            if (_campaign.IsVictory)
            {
                DrawMorwenEpilogue();
                return;
            }
            _canvas.Rect(0, 0, 1280, 720, new Color(24, 23, 21));
            _canvas.Rect(72, 54, 1136, 612, new Color(37, 34, 30));
            _canvas.Frame(72, 54, 1136, 612, Bronze, 3);
            _font.Draw("ГЛАВА III     /     АРМИЯ МОРВЕН РАЗБИТА", 118, 83, new Color(225, 203, 151), 2);
            _font.Draw("ЛИАРА УДЕРЖАЛА РОЩУ. ДОЛИНА НЕ ПОДЧИНЕНА.", 118, 150, new Color(233, 220, 184), 2);
            _font.Draw("Армия Морвен разбита.", 118, 224, new Color(217, 203, 161), 2);
            _font.Draw("Ключи от цитадели остались у коменданта.", 118, 264, new Color(217, 203, 161), 2);
            _font.Draw("R — НАЧАТЬ ЗАНОВО     ESC — ВЫХОД", 430, 621, new Color(181, 168, 137), 1);
            return;
        }
        const int x = 306;
        const int y = 250;
        const int width = 668;
        const int height = 172;
        _canvas.Rect(x, y, width, height, new Color(40, 29, 21));
        _canvas.Frame(x, y, width, height, Bronze, 4);
        _canvas.Rect(x + 10, y + 10, width - 20, height - 20, new Color(218, 202, 157));
        _canvas.Frame(x + 10, y + 10, width - 20, height - 20, new Color(83, 57, 34), 2);
        var victory = _campaign?.IsVictory == true;
        var humanCampaign = _map.Id == "human-01";
        var undeadEnding = humanCampaign && _campaign!.SelectedChoiceIds.GetValueOrDefault("old-customs") == "raise-watch";
        var title = humanCampaign
            ? victory ? undeadEnding ? "ОПИСЬ ВЫНЕСЕНА" : "НАБЕГИ ОСТАНОВЛЕНЫ" : "ДОЛИНА ОСТАЛАСЬ БЕЗ ЗАЩИТЫ"
            : victory ? "ОСТРОВ СПАСЁН" : "КАМПАНИЯ ЗАВЕРШЕНА";
        var body = humanCampaign
            ? victory
                ? undeadEnding ? "ВТОРАЯ ОПИСЬ СОХРАНЕНА. НИЖНИЕ ПОСЁЛКИ ОСТАЛИСЬ СУХИМИ."
                    : "НЕКРОПОЛЬ ЗАМОЛЧАЛ. КОМАНДОВАНИЮ ЕЩЁ ОТВЕЧАТЬ ЗА ПРИКАЗ."
                : "ОТРЯД РАЗБИТ. ПРИКАЗ И ИМЕНА НЕ ДОШЛИ ДО ВЫЖИВШИХ."
            : victory ? "ПРЕДВОДИТЕЛЬ ЛЮДЕЙ ПОБЕЖДЁН. ФЛОРА ЗАЩИТИЛА ОСТРОВ."
                : "АРМИЯ ЛИАРЫ ПАЛА. ОСТРОВ ОСТАЛСЯ БЕЗ ЗАЩИТЫ.";
        _font.Draw(title, x + 42, y + 35,
            new Color(58, 43, 28), 3);
        _font.Draw(body, x + 42, y + 88, new Color(76, 59, 37), 1);
        _font.Draw("R — НАЧАТЬ КАМПАНИЮ ЗАНОВО     ESC — ВЫХОД", x + 52, y + 126,
            new Color(76, 59, 37), 1);
    }

    private void DrawIslandVictory(bool helped)
    {
        StoryFrame.Draw(_canvas, _assets, _font, "cut.shore",
            helped ? "Когда корабли ушли, крестьяне с пастбища помогли Лиаре выкопать молодые яблони."
                   : "Когда корабли ушли, Лиара нашла у пустого загона несколько молодых яблонь.",
            "Часть она оставила на острове. Остальные весной высадила в долине.",
            "ОСТРОВ СПАСЁН    /    ГЛАВА II ОТКРЫТА    /    R — СНАЧАЛА    ESC — ВЫХОД");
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

    internal static string GroveArt(string? decision, string? passage) =>
        decision == "execute" ? "cut.sentence" : passage == "seal-path" ? "cut.exchange" : "cut.refusal";

    private void DrawMorwenEpilogue()
    {
        if (_showResults)
        {
            DrawCampaignResults();
            return;
        }

        var choices = _campaign!.SelectedChoiceIds;
        var grove = GroveArt(choices.GetValueOrDefault("final-resolution"), choices.GetValueOrDefault("root-vault"));
        var (art, first, second) = _morwenEpiloguePage switch
        {
            0 when grove == "cut.sentence" => (grove, "Лиару казнили у западных ворот.",
                "К тому времени, как стемнело, караул уже вели обратно в некрополь."),
            0 when grove == "cut.exchange" => (grove, "— Сначала вынесите раненых. Я хочу видеть, как они пройдут.",
                "Лиара держала створку, пока мимо неё шли те, кому она обещала защиту."),
            0 => (grove, "— Можешь оставить меня здесь. Караул я тебе не отдам.",
                "Пока Морвен слушала Лиару, последний страж скрылся в нижнем ходе."),
            1 => ("cut.boat", _campaign.InheritedEdricEnding == "raise-watch"
                ? "— Моё имя пиши первым. Это я отдал ей книгу, — сказал Эдрик."
                : "— Капитан, вы меня с крыши сняли. Помните? Я видел, кого они увели.",
                choices.GetValueOrDefault("name-garden") == "share-copy"
                ? "Вместе с показаниями смотрительница увезла копию описи."
                : "Смотрительница увезла показания. Единственная опись осталась у Морвен."),
            _ => ("cut.rollcall", "Морвен дочитала список мёртвых и перевернула лист.",
                "— Теперь по одному от каждого двора. Называйте имена.")
        };
        StoryFrame.Draw(_canvas, _assets, _font, art, first, second,
            _morwenEpiloguePage == 2 ? "ENTER — ИТОГИ ТРЁХ ГЛАВ" : "ENTER — ДАЛЬШЕ");
    }

    private void DrawCampaignResults()
    {
        _assets.TryDraw(_canvas, "cut.rollcall", new Rectangle(0, 0, 1280, 720));
        _canvas.Rect(0, 0, 1280, 720, new Color(14, 12, 19) * .88f);
        _font.Draw("ТРИ КОРНЯ     /     СУДЬБЫ ГЕРОЕВ", 60, 32, Color.Wheat, 3);
        string[] portraits = ["portrait.flora", "vn.avatar.edric", "vn.avatar.morwen"];
        for (var page = 0; page < 3; page++)
        {
            var top = 88 + page * 188;
            var (title, lines) = CampaignResults(page);
            _canvas.Rect(60, top, 1160, 2, Bronze);
            _assets.TryDraw(_canvas, portraits[page], new Rectangle(60, top + 24, 128, 128));
            _font.Draw(title, 212, top + 16, new Color(237, 199, 128), 2);
            var y = top + 49;
            foreach (var line in lines)
            {
                _font.Draw(line, 212, y, new Color(243, 234, 212), 2);
                y += 22;
            }
        }
        _font.Draw("ВЛЕВО — К ПЕРЕКЛИЧКЕ     R — СНАЧАЛА     ESC — ВЫХОД", 60, 675, Color.Wheat, 2);
    }

    private (string Title, string[] Lines) CampaignResults(int page)
    {
        var choices = _campaign!.SelectedChoiceIds;
        string title;
        string[] lines;
        if (page == 0)
        {
            title = "I    ЛИАРА     /     ЗАЩИТА ОСТРОВА";
            var finale = choices.GetValueOrDefault("final-resolution");
            var trapped = choices.GetValueOrDefault("root-vault") == "seal-path";
            var released = choices.GetValueOrDefault("first-watchman") == "return-sign";
            var copies = choices.GetValueOrDefault("name-garden") == "share-copy";
            var roster = copies
                ? "Эдрик по копии описи назвал при семьях всех, кого потребовала выдать Морвен."
                : "У ворот остались только Морвен, Лиара и караул. Родных за стену не пустили.";
            var seedlings = choices.GetValueOrDefault("seed-cart") switch
            {
                "let-seeds-pass" => "Весной за рекой на первом из спасённых деревьев распустились почки.",
                "take-supplies" => "Воз распродали. Когда садовник вернулся на пристань, саженцы уже засохли.",
                _ => "У колокольни так и осталась телега с засохшими саженцами."
            };
            lines = finale == "execute"
                ? ["По приказу Морвен Лиару казнили. Караул у западных ворот успел окружить беглецов.",
                    trapped ? "Смотрительница вывела часть людей. Остальных Эдрик потом искал поимённо."
                            : "К тому часу детей и раненых уже вывели через нижний ход.",
                    "Пленных по двое отвели в некрополь.", seedlings]
                : trapped
                    ? [roster, "Стражи просили Лиару передумать. Она молча показала на носилки.",
                        "Детей и раненых выпустили. Морвен забрала караул. Лиару оставили под стражей.", seedlings]
                    : [roster, "Лиара отказалась. Дети и раненые были уже далеко.",
                        released ? "Старый страж вернулся за товарищами и провёл их через нижний ход."
                                 : "Пока шёл разговор, старый страж увёл караул через нижний ход.",
                        "Когда Морвен послала за беглецами, в роще осталась одна Лиара. Её взяли в плен.", seedlings];
        }
        else if (page == 1)
        {
            title = "II    ЭДРИК     /     ГРАНИЦА РАССВЕТА";
            var edric = _campaign.InheritedEdricEnding == "raise-watch"
                ? "Эдрик признался семьям, что сам помог Морвен достать книгу из архива."
                : "Люди узнали капитана, который вывел их из низины, и сами дали показания.";
            var proof = choices.GetValueOrDefault("name-garden") == "share-copy"
                ? "Смотрительница зашила опись и показания в подкладку плаща."
                : "Смотрительница увезла показания. Опись осталась у Морвен.";
            var scribe = choices.GetValueOrDefault("scribe-ledger") switch
            {
                "tell-families" => "Писарь прочёл черновик вслух. Судить его пришли семьи из верхних дворов.",
                "sell-silence" => "Писарь заплатил Морвен. В таможне остался только чистовой список.",
                _ => "Эдрик так и не узнал, кто вычеркнул из списка верхние дворы."
            };
            var ferryman = choices.GetValueOrDefault("ferryman") switch
            {
                "release-ferryman" => "Кормчий вернулся домой. Первой на берег выбежала его дочь.",
                "keep-ferryman" => "По ночам кормчий по-прежнему перевозит отряды Морвен.",
                _ => "В Доме колокола кормчего всё ещё числят пропавшим."
            };
            lines = [edric, proof, scribe, ferryman];
        }
        else
        {
            title = "III    МОРВЕН     /     САД БЕЗ РАССВЕТА";
            var watch = choices.GetValueOrDefault("last-refrain") == "lay-to-rest"
                ? "Колокол ударил один раз. Мать похоронила сына в том самом плаще с синей лентой."
                : "Колокол ударил дважды. Наутро мать увидела сына в строю. Он прошёл мимо.";
            var firstWatchman = choices.GetValueOrDefault("first-watchman") switch
            {
                "return-sign" => "У двери в усыпальницу больше никто не стоял. Старый страж унёс свой знак с собой.",
                "destroy-record" => "От записи об увольнении остался пепел. У двери Морвен теперь дежурили две веталы.",
                _ => "На поясе Морвен среди ключей от цитадели по-прежнему висел старый знак увольнения."
            };
            lines = [watch, firstWatchman, "У ворот цитадели Морвен прочла имена мёртвых. На каждое ответили из строя.",
                "Комендант отдал ей ключи от цитадели. Вода в низине больше не поднималась.",
                "К вечеру у ворот выстроились живые. По одному от каждого двора."];
        }
        if (page == 0) lines = ["Лиара отстояла остров и успела высадить в долине первые ростки до потопа.", .. lines];
        return (title, lines);
    }

    private void DrawMapPlaque()
    {
        _canvas.Rect(18, 17, 348, 50, new Color(46, 35, 24) * 0.83f);
        _canvas.Rect(18, 17, 348, 2, Bronze);
        _canvas.Rect(18, 65, 348, 2, new Color(43, 34, 24));
        _font.Draw(_map.Name, 31, 27, new Color(231, 213, 164), 2);
        _font.Draw($"{(_previewNight || _campaign?.IsNight == true ? "НОЧЬ" : "ДЕНЬ")}   ЗАВЕРШЕНО БОЁВ: {_campaign?.CompletedBattleCount ?? 0}", 31, 49, new Color(187, 174, 137), 1);
    }

    private string CurrentActionText(WorldPointOfInterest? hoveredPoint)
    {
        if (_interactionMessage is not null) return _interactionMessage;
        if (_travel is not null)
        {
            if (_travel.IsMoving) return "В ПУТИ. ЛКМ — ВЫБРАТЬ НОВЫЙ МАРШРУТ.";
            if (_travel.Destination is not null)
                return _travel.Preview.IsReachable ? "ЛКМ ЕЩЁ РАЗ — ИДТИ ПО МАРШРУТУ" : "ПУТЬ ПЕРЕКРЫТ";
            if (NearestVisiblePoint(_travel.Position, AdventureTravel.InteractionRadius) is { } nearby)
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

    private void UpdateFreeTravel(NumericsVector2 pointer, bool clicked, KeyboardState keyboard, float elapsedSeconds)
    {
        var travel = _travel!;
        var arrived = travel.Advance(Math.Clamp(elapsedSeconds, 0, 0.1f));
        _camera.CenterOn(_projection.FromArt(travel.Position));
        if (arrived)
        {
            var target = _travelPoint;
            _travelPoint = null;
            if (target is not null) VisitPointAt(target.Coordinate);
            SaveProgress();
            if (HasOpenModal) return;
        }
        if (travel.IsMoving)
        {
            _travelSaveSeconds += elapsedSeconds;
            if (_travelSaveSeconds >= 2) { _travelSaveSeconds = 0; SaveProgress(); }
        }
        _hover = null;
        _hoverPosition = pointer.X >= 0 && pointer.X < 1280 && pointer.Y >= 0 && pointer.Y < MapViewportHeight
            ? _projection.ToArt(_camera.ToWorld(pointer * _mapRatio)) : null;
        _hoverPoint = _hoverPosition is { } hover ? NearestVisiblePoint(hover, 16, hitSprites: true) : null;
        if (IsPressed(keyboard, _previousKeyboard, Keys.E) &&
            NearestVisiblePoint(travel.Position, AdventureTravel.InteractionRadius) is { } current)
        {
            VisitPointAt(current.Coordinate);
            SaveProgress();
        }
        if (!clicked || _hoverPosition is not { } position || HasOpenModal) return;
        _interactionMessage = null;
        var targetPosition = _hoverPoint is not null ? InteractionPosition(_hoverPoint) : position;
        if (_hoverPoint is not null && travel.CanInteractWith(targetPosition))
        {
            VisitPointAt(_hoverPoint.Coordinate);
            SaveProgress();
            return;
        }
        SaveProgress();
        _travelPoint = _hoverPoint;
        if (_hoverPoint is not null) travel.SelectApproach(targetPosition);
        else travel.Select(targetPosition);
    }

    private WorldPointOfInterest? NearestVisiblePoint(MapPosition position, float radius, bool hitSprites = false)
    {
        var actors = VisibleIdleActors();
        var activeQuests = ActiveQuestPoints();
        var activeEncounters = ActiveEncounterPoints();
        var activeRecruitment = ActiveRecruitmentPoints();
        return _map.PointsOfInterest.Where(point => AdventureMapRenderer.IsPointVisible(point,
                _map.Id == "flora-01", actors, activeQuests, activeEncounters, activeRecruitment))
            .Select(point =>
            {
                var anchor = InteractionPosition(point);
                var artPosition = _projection.FromArt(position);
                var artAnchor = _projection.FromArt(anchor);
                var pointer = new Point((int)artPosition.X, (int)artPosition.Y);
                var ground = new Point((int)artAnchor.X, (int)artAnchor.Y);
                var actorHit = hitSprites && actors.ContainsKey(point.Id) && AdventureMapRenderer.IsIdleActorHit(
                    artPosition, artAnchor, _map.Id == "flora-01",
                    activeQuests?.Contains(point.Id) == true, actors[point.Id]);
                var buildingHit = hitSprites && point.Type == "recruitment" &&
                    RecruitmentPointArt.GetAssetKey(point.RecruitmentSiteId) is not null &&
                    RecruitmentPointArt.Bounds(ground, _map.Id == "flora-01", point.RecruitmentSiteId)
                    .Contains(pointer);
                var locationHit = hitSprites && point.Type == "quest" &&
                    HumanLocationArt.GetAssetKey(point.Id) is not null &&
                    HumanLocationArt.HitTest(ground, _map.Id == "flora-01", pointer);
                if (hitSprites) anchor = new(anchor.X, anchor.Y - 15);
                var distance = MapPosition.Distance(position, anchor);
                return (Point: point, Anchor: anchor, Distance: distance,
                    Hit: actorHit || buildingHit || locationHit || distance <= radius);
            })
            .Where(item => item.Hit && (hitSprites || _travel!.CanInteractWith(item.Anchor, radius)))
            .OrderBy(item => item.Distance)
            .ThenBy(item => item.Point.Type == "quest" ? 0 : 1)
            .Select(item => item.Point).FirstOrDefault();
    }

    private IReadOnlySet<string>? ActiveQuestPoints()
    {
        if (_campaign is null) return null;
        var completed = _campaign.CompletedQuestIds;
        return _campaign.Quests.Where(quest => !completed.Contains(quest.Id))
            .Where(quest => _campaign.CanAccessQuest(quest.Id))
            .Select(quest => quest.PointOfInterestId).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    private IReadOnlySet<string>? ActiveEncounterPoints() => _campaign?.Encounters
        .Where(encounter => _campaign.CanAccessEncounter(encounter.Id))
        .Select(encounter => encounter.PointOfInterestId).ToHashSet(StringComparer.Ordinal);

    private IReadOnlySet<string>? ActiveRecruitmentPoints()
    {
        if (_campaign is null) return null;
        var activeSiteIds = _campaign.RecruitmentSites.Where(site => _campaign.CanAccessRecruitmentSite(site.Id))
            .Select(site => site.Id).ToHashSet(StringComparer.Ordinal);
        return _map.PointsOfInterest.Where(point => point.Type == "recruitment" &&
                point.RecruitmentSiteId is { } siteId && activeSiteIds.Contains(siteId))
            .Select(point => point.Id).ToHashSet(StringComparer.Ordinal);
    }

    private MapPosition InteractionPosition(WorldPointOfInterest point) => _projection.ToArt(
        _projection.ProjectPoint(point) + AdventureMapRenderer.IdleActorOffset(point.Id));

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
