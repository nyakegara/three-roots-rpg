using Game.Core.Content;
using Game.Core.Persistence;
using Game.Core.Geometry;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame;

internal sealed class Game1 : Microsoft.Xna.Framework.Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly GameLaunchOptions _options;
    private readonly GameAudio _audio = new();
    private bool _mouseDown, _waitForRelease;
    private ExplorationScreen? _suspended;
    private readonly PausePanel _panel = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThreeRoots", "audio.json"));
    private KeyboardState _previousKeyboard;
    private SpriteBatch _spriteBatch = null!;
    private PixelCanvas _canvas = null!;
    private AssetCatalog _assets = null!;
    private IGameScreen _screen = null!;
    private RenderTarget2D? _frame;
    private readonly int _desktopWidth;
    private readonly int _desktopHeight;
    private CampaignDefinition? _campaignDefinition;
    private UnitCatalog? _campaignUnits;
    private string? _campaignInheritedEnding;
    private CampaignProgressWriter? _progressWriter;

    public Game1(GameLaunchOptions options)
    {
        _options = options;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            SynchronizeWithVerticalRetrace = true
        };
        var desktop = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        _desktopWidth = desktop.Width;
        _desktopHeight = desktop.Height;
        _graphics.HardwareModeSwitch = false;
        if (options.ScreenshotPath is null) ConfigureDisplay(true);
        else if (Environment.GetEnvironmentVariable("THREEROOTS_CAPTURE_HD") == "1")
        {
            _graphics.PreferredBackBufferWidth = 1920;
            _graphics.PreferredBackBufferHeight = 1080;
        }
        Content.RootDirectory = "Content";
        IsMouseVisible = options.ScreenshotPath is null;
        Window.AllowUserResizing = false;
        Window.Title = "Три корня";
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _canvas = new PixelCanvas(GraphicsDevice, _spriteBatch);
        _assets = new AssetCatalog(GraphicsDevice, _options.MapPixelSize, _options.MapDetailStyle,
            _options.PreviewHumanCampaign || _options.CampaignId == "human-01");
        if (_options.PlayableCombat)
        {
            var units = LoadUnitCatalog();
            _screen = new BattleScreen(_canvas, _assets, units, _options.BattleSeed, _options.Night, OpenMenu, _options.CombatCapture);
        }
        else if (_options.BattlePreview)
        {
            _screen = new BattlePreviewScreen(_canvas, _assets, Exit, true, _options.PreviewDescent, _options.BattleSeed, _options.Night);
        }
        else if (_options.CampaignCapture == CampaignCaptureStage.CampaignSelect)
        {
            _screen = CampaignSelectScreen.Preview(_canvas, _assets);
            if (Environment.GetEnvironmentVariable("THREEROOTS_MENU") == "sound") _panel.Open(false);
        }
        else if (_options.ShowCampaignSelector || _options.UseCampaignSave &&
                 !_options.PreviewHumanCampaign && !CanStart(_options.CampaignId))
        {
            OpenMenu();
        }
        else
        {
            var campaignId = _options.PreviewHumanCampaign ? "human-01" : _options.CampaignId;
            StartCampaign(campaignId);
        }
        if (_options.ScreenshotPath is not null && Environment.GetEnvironmentVariable("THREEROOTS_MENU") == "pause")
            _panel.Open(true);
        if (_options.ScreenshotPath is not null)
            _frame = new RenderTarget2D(GraphicsDevice, _graphics.PreferredBackBufferWidth,
                _graphics.PreferredBackBufferHeight, false, SurfaceFormat.Color, DepthFormat.None);
        UpdateLayout();
    }

    private void ConfigureDisplay(bool fullscreen)
    {
        _graphics.PreferredBackBufferWidth = fullscreen ? _desktopWidth : 1280;
        _graphics.PreferredBackBufferHeight = fullscreen ? _desktopHeight : 720;
        _graphics.IsFullScreen = fullscreen;
    }

    private void UpdateLayout()
    {
        var buffer = GraphicsDevice.PresentationParameters;
        _canvas.SetDisplay(buffer.BackBufferWidth, buffer.BackBufferHeight);
        if (_screen is ExplorationScreen exploration) exploration.ResizeMap(_canvas.UiScale);
    }

    private static (CampaignDefinition Campaign, UnitCatalog Units) LoadCampaign(string campaignId)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Content");
        var units = LoadUnitCatalog();
        var campaignPath = Path.Combine(root, "campaigns", campaignId + ".json");
        var campaignResult = new CampaignLoader(units).Load(campaignPath);
        if (campaignResult.Success && campaignResult.Definition is not null)
            return (campaignResult.Definition, units);

        throw new InvalidOperationException(
            "Cannot load campaign '" + campaignId + "': " + string.Join("; ", campaignResult.Errors));
    }

    private static UnitCatalog LoadUnitCatalog()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Content");
        var unitsPath = Path.Combine(root, "units", "units.json");
        var unitsResult = UnitCatalog.Load(unitsPath);
        if (!unitsResult.Success || unitsResult.Catalog is null)
            throw new InvalidOperationException("Cannot load troop catalog: " + string.Join("; ", unitsResult.Errors));

        return unitsResult.Catalog;
    }

    private static string CampaignSavePath(string campaignId) => CampaignSavePaths.GetCampaignSavePath(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThreeRoots", "saves"),
        campaignId);

    private static string LeaderboardPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThreeRoots", "leaderboard.json");

    private static string CampaignProfilePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThreeRoots", "campaign-profile.json");

    private CampaignProfileLoadResult ReadProgress()
    {
        var store = new CampaignProfileStore(CampaignProfilePath());
        var profile = store.Load();
        if (!profile.Success || profile.MorwenUnlocked) return profile;
        if (IsMorwenUnlocked()) return store.Load();
        if (!profile.FloraWon && ReadSavedCampaign("flora-01", null)?.IsVictory == true)
        {
            if (!store.RecordFloraVictory(out var error))
                return profile with { FloraWon = true, Message = error };
            return store.Load();
        }
        return profile;
    }

    private static Game.Core.Campaigns.Campaign? ReadSavedCampaign(string id, string? ending)
    {
        var path = CampaignSavePath(id);
        if (!File.Exists(path) || CampaignSerializer.Load(path).Save is not { } save) return null;
        var (definition, units) = LoadCampaign(id);
        var state = definition.CreateGameState(id == "undead-01" ? ending : null);
        return state.TryRestoreSave(save, id, definition.PlayerFactionId, definition.Map, units, out _) ? state : null;
    }

    private bool CanStart(string id) => id == "flora-01" ||
        CampaignSelectScreen.Chapters.Take(ReadProgress().OpenChapter).Contains(id);

    private void OpenMenu()
    {
        var profile = ReadProgress();
        var resume = _suspended?.CampaignId ?? CampaignSelectScreen.Chapters.Take(profile.OpenChapter)
            .OrderByDescending(id => File.GetLastWriteTimeUtc(CampaignSavePath(id)))
            .FirstOrDefault(id => ReadSavedCampaign(id, profile.HumanEndingId) is { IsVictory: false, IsDefeated: false });
        _screen = new CampaignSelectScreen(_canvas, _assets, profile, resume, new LeaderboardStore(LeaderboardPath()),
            StartCampaign, Exit, ToggleDisplay, () => _graphics.IsFullScreen) { OpenSound = () => _panel.Open(false) };
    }

    private void ToggleDisplay()
    {
        ConfigureDisplay(!_graphics.IsFullScreen);
        _graphics.ApplyChanges();
        UpdateLayout();
    }

    private bool IsMorwenUnlocked()
    {
        var store = new CampaignProfileStore(CampaignProfilePath());
        var profile = store.Load();
        if (!profile.Success || profile.MorwenUnlocked) return profile.MorwenUnlocked;
        var savePath = CampaignSavePath("human-01");
        if (!File.Exists(savePath)) return false;
        var saved = CampaignSerializer.Load(savePath);
        if (!saved.Success || saved.Save is null) return false;
        var (human, units) = LoadCampaign("human-01");
        var campaign = human.CreateGameState();
        if (!campaign.TryRestoreSave(saved.Save, human.Id, human.PlayerFactionId, human.Map, units, out _) ||
            !campaign.IsVictory || !campaign.SelectedChoiceIds.TryGetValue("old-customs", out var ending))
            return false;
        return store.RecordHumanEnding(ending, out _);
    }

    private void StartCampaign(string campaignId)
    {
        if (_suspended?.CampaignId == campaignId)
        {
            _screen = _suspended;
            _suspended = null;
            _waitForRelease = true;
            return;
        }
        if (_options.UseCampaignSave && !CanStart(campaignId)) return;
        _suspended = null;
        _campaignInheritedEnding = null;
        if (campaignId == "undead-01" && _options.UseCampaignSave)
            _campaignInheritedEnding = new CampaignProfileStore(CampaignProfilePath()).Load().HumanEndingId;
        var (campaign, units) = LoadCampaign(campaignId);
        _campaignDefinition = campaign;
        _campaignUnits = units;
        CampaignSave? restoreSave = null;
        string? saveWarning = null;
        var canWriteSave = true;
        var savePath = CampaignSavePath(campaign.Id);
        if (_options.UseCampaignSave && File.Exists(savePath))
        {
            var load = CampaignSerializer.Load(savePath);
            if (load.Success) restoreSave = load.Save;
            else
            {
                System.Diagnostics.Trace.TraceWarning("Campaign save was not loaded: {0}", load.Message);
                canWriteSave = PreserveInvalidSave(savePath);
                saveWarning = canWriteSave
                    ? "СТАРОЕ СОХРАНЕНИЕ НЕ ПРОЧИТАНО. НАЧИНАЕТСЯ НОВАЯ КАМПАНИЯ."
                    : "СОХРАНЕНИЕ ПОВРЕЖДЕНО. ФАЙЛ СОХРАНЁН БЕЗ ИЗМЕНЕНИЙ, НОВЫЙ ПРОГРЕСС НЕ АВТОСОХРАНЯЕТСЯ.";
            }
        }
        if (restoreSave is not null && !campaign.CreateGameState(_campaignInheritedEnding).TryRestoreSave(restoreSave,
                campaign.Id, campaign.PlayerFactionId, campaign.Map, units, out var restoreError))
        {
            System.Diagnostics.Trace.TraceWarning("Campaign save was rejected: {0}", restoreError);
            restoreSave = null;
            canWriteSave = PreserveInvalidSave(savePath);
            saveWarning = canWriteSave
                ? "СОХРАНЕНИЕ НЕ СОВПАДАЕТ С ЭТОЙ ВЕРСИЕЙ КАМПАНИИ. НАЧИНАЕТСЯ НОВАЯ ИГРА."
                : "СОХРАНЕНИЕ НЕ СОВПАДАЕТ С ВЕРСИЕЙ ИГРЫ И НЕ ИЗМЕНЕНО. НОВЫЙ ПРОГРЕСС НЕ АВТОСОХРАНЯЕТСЯ.";
        }
        _progressWriter = _options.UseCampaignSave && canWriteSave
            ? NewProgressWriter(campaign, restoreSave?.RunId) : null;
        _screen = new ExplorationScreen(_canvas, _assets, campaign, units,
            _options.PreviewQuestHover, _options.PreviewRecruitmentSiteId, OpenMenu, _options.CampaignCapture,
            _options.PreviewNorthTrail, _options.PreviewIdleMap,
            _options.PreviewMapPanel, _options.PreviewJournalPanel, restoreSave,
            _progressWriter is not null ? SaveCampaignProgress : null,
            saveWarning, _campaignInheritedEnding) { ShowNavigation = _options.PreviewNavigation };
        if (_options.ScreenshotPath is not null && _options.PreviewMapSiteId is { } sitePreview)
            ((ExplorationScreen)_screen).PrepareSitePlacementPreview(sitePreview);
        if (_options.ScreenshotPath is not null && campaignId == "flora-01" &&
            Environment.GetEnvironmentVariable("THREEROOTS_ISLAND_SCENE") is { } scene)
            ((ExplorationScreen)_screen).PrepareIslandPreview(scene);
        if (_options.PreviewHumanDam)
            ((ExplorationScreen)_screen).PrepareHumanDamPreview();
        if (_options.ScreenshotPath is not null && _options.PreviewRecruitmentSiteId is not null)
            ((ExplorationScreen)_screen).CaptureRecruitmentPurchasePreview();
        if (_options.Night) ((ExplorationScreen)_screen).PrepareNightPreview();
        if (_options.PreviewFreeTravel) ((ExplorationScreen)_screen).PrepareTravelPreview();
    }

    private static CampaignProgressWriter NewProgressWriter(CampaignDefinition campaign, string? runId = null) =>
        new(CampaignSavePath(campaign.Id), LeaderboardPath(), campaign.Id, campaign.Map.Id, runId);

    private static bool PreserveInvalidSave(string savePath)
    {
        try
        {
            var backupPath = savePath + ".invalid-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + ".bak";
            File.Copy(savePath, backupPath, overwrite: false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           ArgumentException or NotSupportedException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not preserve the invalid save: {0}", exception.Message);
            return false;
        }
    }

    private void SaveCampaignProgress(Game.Core.Campaigns.Campaign campaign, HexCoord position,
        Game.Core.Navigation.MapPosition? adventurePosition)
    {
        var result = _progressWriter!.Save(campaign, position, adventurePosition);
        if (!result.SaveSucceeded || campaign.IsVictory && !result.VictoryRecordSucceeded)
            System.Diagnostics.Trace.TraceWarning("Campaign progress write: {0}", result.Message);
        if (_campaignDefinition?.Id == "flora-01" && campaign.IsVictory &&
            !new CampaignProfileStore(CampaignProfilePath()).RecordFloraVictory(out var floraError))
            System.Diagnostics.Trace.TraceWarning("Flora victory: {0}", floraError);
        if (_campaignDefinition?.Id == "human-01" && campaign.IsVictory &&
            campaign.SelectedChoiceIds.TryGetValue("old-customs", out var ending) &&
            !new CampaignProfileStore(CampaignProfilePath()).RecordHumanEnding(ending, out var profileError))
            System.Diagnostics.Trace.TraceWarning("Campaign profile write: {0}", profileError);
        if (_campaignDefinition?.Id == "undead-01" && campaign.IsVictory)
        {
            var choices = campaign.SelectedChoiceIds;
            var achievements = new List<string>();
            var finalChoice = choices.GetValueOrDefault("final-resolution");
            if (finalChoice == "execute") achievements.Add("morwen-execute");
            else if (finalChoice == "deal")
                achievements.Add(choices.GetValueOrDefault("root-vault") == "seal-path"
                    ? "morwen-deal-accepted" : "morwen-deal-refused");
            var sideStories = new[] { "ferryman", "scribe-ledger", "seed-cart", "first-watchman" };
            if (sideStories.All(campaign.CompletedQuestIds.Contains)) achievements.Add("morwen-all-side-stories");
            if (!campaign.UsedEmergencySupply) achievements.Add("morwen-no-emergency-supply");
            if (!new CampaignProfileStore(CampaignProfilePath()).RecordAchievements(achievements, out var achievementError))
                System.Diagnostics.Trace.TraceWarning("Campaign achievements write: {0}", achievementError);
        }
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboard = Keyboard.GetState();
        if (IsActive && _frame is null && keyboard.IsKeyDown(Keys.F11) && _previousKeyboard.IsKeyUp(Keys.F11))
        {
            ToggleDisplay();
        }
        if (_options.ScreenshotPath is null)
        {
            var mouse = _canvas.ToUi(Mouse.GetState());
            var down = mouse.LeftButton == ButtonState.Pressed;
            var clicked = down && !_mouseDown;
            var elapsed = (float)gameTime.ElapsedGameTime.TotalSeconds;
            var preview = false;
            if (_waitForRelease)
                _waitForRelease = down || keyboard.GetPressedKeyCount() > 0;
            else if (_panel.Visible)
            {
                var action = _panel.Update(mouse, clicked, keyboard, _previousKeyboard);
                preview = _panel.PreviewEffect;
                if (action != PanelAction.None) _waitForRelease = true;
                if (action == PanelAction.MainMenu)
                {
                    _suspended = _screen as ExplorationScreen;
                    OpenMenu();
                }
            }
            else if (keyboard.IsKeyDown(Keys.F10) && _previousKeyboard.IsKeyUp(Keys.F10))
                _panel.Open(false);
            else if (keyboard.IsKeyDown(Keys.Escape) && _previousKeyboard.IsKeyUp(Keys.Escape) &&
                     _screen is ExplorationScreen { CanPause: true } or BattleScreen { CanPause: true } or BattlePreviewScreen)
                _panel.Open(true);
            else
                UpdateScreen(mouse, keyboard, elapsed);

            var adventure = _screen as ExplorationScreen;
            var battle = _screen as BattleScreen;
            var music = adventure?.Music ?? (battle is null ? "title" : "island-war");
            var confirm = clicked || keyboard.IsKeyDown(Keys.Enter) && _previousKeyboard.IsKeyUp(Keys.Enter);
            _mouseDown = down;
            var cue = preview ? "blade" : adventure?.TakeSound() ?? battle?.TakeSound();
            if (cue is null && confirm) cue = music == "parley" ? "page" : "click";
            _audio.Update(music, cue, elapsed, _panel.Settings);
        }
        _previousKeyboard = keyboard;

        base.Update(gameTime);
    }

    private void UpdateScreen(MouseState mouse, KeyboardState keyboard, float elapsed)
    {
        if (_screen is ExplorationScreen exploration &&
            (exploration.IsCampaignDefeated || exploration.IsCampaignVictory) &&
            keyboard.IsKeyDown(Keys.R) && _previousKeyboard.IsKeyUp(Keys.R) &&
            _campaignDefinition is not null && _campaignUnits is not null)
        {
            if (_progressWriter is not null) _progressWriter = NewProgressWriter(_campaignDefinition);
            _screen = new ExplorationScreen(_canvas, _assets, _campaignDefinition, _campaignUnits,
                exit: OpenMenu, saveProgress: _progressWriter is not null ? SaveCampaignProgress : null,
                inheritedEdricEnding: _campaignInheritedEnding);
        }
        if (_screen is ExplorationScreen current) current.ResizeMap(_canvas.UiScale);
        _screen.Update(mouse, keyboard, elapsed);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.SetRenderTarget(_frame);
        GraphicsDevice.Clear(Color.Black);
        _canvas.BeginLayer(_canvas.UiScale);
        _screen.Draw();
        if (_panel.Visible) _panel.Draw(_canvas);
        _spriteBatch.End();
        if (_frame is not null) GraphicsDevice.SetRenderTarget(null);
        base.Draw(gameTime);

        if (_frame is not null && _options.ScreenshotPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_options.ScreenshotPath)!);
            using var stream = File.Create(_options.ScreenshotPath);
            _frame.SaveAsPng(stream, _frame.Width, _frame.Height);
            Exit();
        }
    }

    protected override void UnloadContent()
    {
        if (_options.ScreenshotPath is null) _panel.Save();
        _audio.Dispose();
        _frame?.Dispose();
        _assets.Dispose();
        _canvas.Dispose();
        _spriteBatch.Dispose();
        base.UnloadContent();
    }
}
