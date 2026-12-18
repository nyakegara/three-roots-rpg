using Game.MonoGame;
using Xunit;

namespace Game.Tests;

public sealed class GameLaunchOptionsTests
{
    [Fact]
    public void InteractiveHumanMapLaunchDoesNotUseFloraCampaignSave()
    {
        var options = GameLaunchOptions.Parse(["--human-map"]);
        Assert.True(options.PreviewHumanCampaign);
        Assert.Null(options.ScreenshotPath);
        Assert.False(options.UseCampaignSave);
        Assert.True(GameLaunchOptions.Parse([]).UseCampaignSave);
    }

    [Fact]
    public void ExplicitHumanCampaignLaunchUsesItsOwnPlayableSaveSlot()
    {
        var options = GameLaunchOptions.Parse(["--campaign", "human-01"]);

        Assert.Equal("human-01", options.CampaignId);
        Assert.False(options.PreviewHumanCampaign);
        Assert.Null(options.ScreenshotPath);
        Assert.True(options.UseCampaignSave);
    }

    [Fact]
    public void ExplicitUndeadCampaignLaunchUsesItsOwnPlayableSaveSlot()
    {
        var options = GameLaunchOptions.Parse(["--campaign", "undead-01"]);

        Assert.Equal("undead-01", options.CampaignId);
        Assert.Null(options.ScreenshotPath);
        Assert.True(options.UseCampaignSave);
    }

    [Fact]
    public void NormalLaunchShowsCampaignSelectorWhileExplicitAndCaptureLaunchesDoNot()
    {
        Assert.True(GameLaunchOptions.Parse([]).ShowCampaignSelector);
        Assert.True(GameLaunchOptions.Parse([]).UseCampaignSave);
        Assert.False(GameLaunchOptions.Parse(["--campaign", "flora-01"]).ShowCampaignSelector);
        Assert.False(GameLaunchOptions.Parse(["--screenshot", Path.Combine(Path.GetTempPath(), "map.png")])
            .ShowCampaignSelector);
    }

    [Theory]
    [InlineData("--screenshot-human-map", false, false)]
    [InlineData("--screenshot-human-overview", true, false)]
    [InlineData("--screenshot-human-navigation", true, true)]
    [InlineData("--screenshot-human-dam", false, false)]
    [InlineData("--screenshot-human-dialogue", false, false)]
    public void HumanMapCaptureLoadsHumanCampaignWithOptionalOverviewAndDiagnosticOutline(
        string mode, bool overview, bool navigation)
    {
        var options = GameLaunchOptions.Parse([mode, Path.Combine(Path.GetTempPath(), "human-map.png")]);
        Assert.True(options.PreviewHumanCampaign);
        Assert.Equal(overview, options.PreviewMapPanel);
        Assert.Equal(navigation, options.PreviewNavigation);
        Assert.Equal(mode == "--screenshot-human-dam", options.PreviewHumanDam);
        Assert.False(options.PlayableCombat);
    }

    [Theory]
    [InlineData("--screenshot-encounter-empty", CampaignCaptureStage.EmptyEncounter)]
    [InlineData("--screenshot-encounter", CampaignCaptureStage.ReadyEncounter)]
    [InlineData("--screenshot-campaign-battle", CampaignCaptureStage.Combat)]
    [InlineData("--screenshot-campaign-result", CampaignCaptureStage.Result)]
    [InlineData("--screenshot-after-encounter", CampaignCaptureStage.Returned)]
    [InlineData("--screenshot-after-choice", CampaignCaptureStage.AfterChoice)]
    [InlineData("--screenshot-map-after-choice", CampaignCaptureStage.AfterChoice)]
    public void CampaignCaptureRemainsExplorationMode(string mode, CampaignCaptureStage stage)
    {
        var options = GameLaunchOptions.Parse([mode, Path.Combine(Path.GetTempPath(), "campaign.png")]);
        Assert.Equal(stage, options.CampaignCapture);
        Assert.False(options.PlayableCombat);
        Assert.False(options.BattlePreview);
    }

    [Theory]
    [InlineData("--combat")]
    [InlineData("--combat-undead")]
    [InlineData("--screenshot-combat-undead")]
    [InlineData("--screenshot-combat")]
    [InlineData("--screenshot-combat-night")]
    [InlineData("--screenshot-combat-heal")]
    [InlineData("--screenshot-combat-result")]
    [InlineData("--screenshot-combat-arrow")]
    [InlineData("--screenshot-combat-magic")]
    [InlineData("--screenshot-combat-holy-fire")]
    [InlineData("--screenshot-combat-blocked")]
    [InlineData("--screenshot-combat-after-attack")]
    [InlineData("--screenshot-combat-sprite-target")]
    [InlineData("--screenshot-combat-initiative")]
    [InlineData("--screenshot-combat-action")]
    [InlineData("--screenshot-combat-hunter")]
    [InlineData("--screenshot-combat-hunter-rest")]
    [InlineData("--screenshot-combat-arrow-impact")]
    [InlineData("--screenshot-combat-magic-impact")]
    [InlineData("--screenshot-combat-melee")]
    [InlineData("--screenshot-combat-range")]
    [InlineData("--screenshot-combat-ranged-target")]
    public void PlayableCombatIsDistinctFromTerrainPreview(string mode)
    {
        var args = mode is "--combat" or "--combat-undead" ? new[] { mode, "--seed", "42" }
            : new[] { mode, Path.Combine(Path.GetTempPath(), "combat.png"), "--seed", "42" };
        var options = GameLaunchOptions.Parse(args);
        Assert.True(options.PlayableCombat);
        Assert.False(options.BattlePreview);
        Assert.Equal(42, options.BattleSeed);
        Assert.Equal(mode.EndsWith("-night"), options.Night);
        Assert.Equal(mode.EndsWith("-heal") ? BattleCaptureStage.Healing :
            mode.EndsWith("-result") ? BattleCaptureStage.Result :
            mode.EndsWith("-arrow-impact") ? BattleCaptureStage.ArrowImpact :
            mode.EndsWith("-magic-impact") ? BattleCaptureStage.MagicImpact :
            mode.EndsWith("-melee") ? BattleCaptureStage.Melee :
            mode.EndsWith("-range") ? BattleCaptureStage.Range :
            mode.EndsWith("-ranged-target") ? BattleCaptureStage.RangedTarget :
            mode.EndsWith("-arrow") ? BattleCaptureStage.Arrow :
            mode.EndsWith("-magic") ? BattleCaptureStage.Magic :
            mode.EndsWith("-holy-fire") ? BattleCaptureStage.HolyFire :
            mode.EndsWith("-blocked") ? BattleCaptureStage.BlockedShot :
            mode.EndsWith("-after-attack") ? BattleCaptureStage.AfterAttack :
            mode.EndsWith("-sprite-target") ? BattleCaptureStage.SpriteTarget :
            mode.EndsWith("-initiative") ? BattleCaptureStage.Initiative :
            mode.EndsWith("-action") ? BattleCaptureStage.ActionLock :
            mode.EndsWith("-hunter") ? BattleCaptureStage.HunterAttack :
            mode.EndsWith("-hunter-rest") ? BattleCaptureStage.HunterRest :
            mode.EndsWith("-undead") ? BattleCaptureStage.Undead : BattleCaptureStage.Opening,
            options.CombatCapture);
    }

    [Fact]
    public void HolyFireScreenshot_SelectsSpecializedPosePreview()
    {
        var options = GameLaunchOptions.Parse(["--screenshot-combat-holy-fire", Path.Combine(Path.GetTempPath(), "holy-fire.png")]);
        Assert.Equal(BattleCaptureStage.HolyFire,
            options.CombatCapture);
    }

    [Fact]
    public void NoArgumentsKeepsExplorationAsDefault()
    {
        var options = GameLaunchOptions.Parse([]);
        Assert.False(options.BattlePreview);
        Assert.Null(options.ScreenshotPath);
        Assert.False(options.Night);
    }

    [Fact]
    public void InteractiveBattleAcceptsNightAndExtremeSeedInAnyOrder()
    {
        var options = GameLaunchOptions.Parse(["--night", "--seed", "-2147483648", "--battle"]);
        Assert.True(options.BattlePreview);
        Assert.True(options.Night);
        Assert.Equal(int.MinValue, options.BattleSeed);
        Assert.Null(options.ScreenshotPath);
    }

    [Fact]
    public void BattleScreenshotKeepsSeedAndAbsoluteOutputPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "battle-preview.png");
        var options = GameLaunchOptions.Parse(["--screenshot-grid", path, "--seed", "2147483647", "--night"]);
        Assert.Equal(Path.GetFullPath(path), options.ScreenshotPath);
        Assert.True(options.BattlePreview);
        Assert.Equal(int.MaxValue, options.BattleSeed);
        Assert.True(options.Night);
    }

    [Theory]
    [InlineData("--screenshot", false, false, null)]
    [InlineData("--screenshot-quest-hover", false, true, null)]
    [InlineData("--screenshot-north-trail", false, false, null)]
    [InlineData("--screenshot-recruitment", false, false, "starting-clearing")]
    [InlineData("--screenshot-recruitment-sun", false, false, "sunny-clearing")]
    [InlineData("--screenshot-recruitment-spore", false, false, "spore-circle")]
    [InlineData("--screenshot-grid-descent", true, false, null)]
    public void ExistingScreenshotModesRetainTheirScene(string mode, bool battle, bool hover, string? site)
    {
        var options = GameLaunchOptions.Parse([mode, Path.Combine(Path.GetTempPath(), "preview.png")]);
        Assert.Equal(battle, options.BattlePreview);
        Assert.Equal(hover, options.PreviewQuestHover);
        Assert.Equal(site, options.PreviewRecruitmentSiteId);
        Assert.Equal(mode == "--screenshot-grid-descent", options.PreviewDescent);
    }

    [Fact]
    public void NorthernTrailScreenshotSelectsThePassage()
    {
        var options = GameLaunchOptions.Parse(["--screenshot-north-trail", Path.Combine(Path.GetTempPath(), "trail.png")]);
        Assert.True(options.PreviewNorthTrail);
    }

    [Theory]
    [InlineData("--screenshot-map", true, false)]
    [InlineData("--screenshot-journal", false, true)]
    public void ExplorationPanelScreenshotOpensRequestedPanel(string mode, bool map, bool journal)
    {
        var options = GameLaunchOptions.Parse([mode, Path.Combine(Path.GetTempPath(), "panel.png")]);
        Assert.True(options.PreviewMapPanel == map);
        Assert.True(options.PreviewJournalPanel == journal);
        Assert.False(options.PlayableCombat);
    }

    [Theory]
    [InlineData("--seed")]
    [InlineData("--night")]
    [InlineData("--unknown")]
    [InlineData("--battle", "--seed")]
    [InlineData("--battle", "--seed", "2147483648")]
    [InlineData("--battle", "--seed", "abc")]
    [InlineData("--battle", "--night", "--night")]
    [InlineData("--battle", "--seed", "1", "--seed", "2")]
    [InlineData("--battle", "--battle")]
    [InlineData("--screenshot", "relative.png")]
    public void InvalidOrAmbiguousArgumentsAreRejected(params string[] args) =>
        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(args));

    [Theory]
    [InlineData("--campaign")]
    [InlineData("--campaign", "unlisted-campaign")]
    [InlineData("--campaign", "human-01", "--campaign", "flora-01")]
    [InlineData("--campaign", "human-01", "--human-map")]
    public void InvalidCampaignSelectionIsRejected(params string[] args) =>
        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(args));

    [Theory]
    [InlineData("human-01", "--screenshot-map-after-choice")]
    [InlineData("human-01", "--screenshot-after-choice")]
    [InlineData("flora-01", "--screenshot-human-map")]
    [InlineData("flora-01", "--screenshot-human-overview")]
    [InlineData("flora-01", "--screenshot-human-navigation")]
    [InlineData("flora-01", "--screenshot-human-dam")]
    [InlineData("flora-01", "--screenshot-human-safety")]
    [InlineData("flora-01", "--screenshot-human-undead-battle")]
    [InlineData("flora-01", "--screenshot-human-dialogue")]
    [InlineData("flora-01", "--screenshot-human-dialogue-before")]
    [InlineData("flora-01", "--screenshot-human-dialogue-after")]
    [InlineData("flora-01", "--screenshot-human-dialogue-choice")]
    [InlineData("flora-01", "--screenshot-human-journal")]
    public void CampaignSpecificCaptureRejectsIncompatibleExplicitCampaign(string campaignId, string mode)
    {
        var args = new[] { "--campaign", campaignId, mode, Path.Combine(Path.GetTempPath(), "campaign.png") };

        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(args));
    }

    [Theory]
    [InlineData("--screenshot-encounter-empty")]
    [InlineData("--screenshot-encounter")]
    [InlineData("--screenshot-campaign-battle")]
    [InlineData("--screenshot-campaign-result")]
    [InlineData("--screenshot-after-encounter")]
    [InlineData("--screenshot-site-t1")]
    [InlineData("--screenshot-site-t2")]
    [InlineData("--screenshot-site-t3")]
    [InlineData("--screenshot-recruitment")]
    [InlineData("--screenshot-recruitment-sun")]
    [InlineData("--screenshot-recruitment-spore")]
    [InlineData("--screenshot-quest-hover")]
    [InlineData("--screenshot-idle-map")]
    public void HumanCampaignRejectsFloraSpecificCaptureFixtures(string mode)
    {
        var args = new[] { "--campaign", "human-01", mode, Path.Combine(Path.GetTempPath(), "campaign.png") };

        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(args));
    }

    [Fact]
    public void HumanCampaignAllowsItsJournalCapture()
    {
        var options = GameLaunchOptions.Parse(["--campaign", "human-01", "--screenshot-journal",
            Path.Combine(Path.GetTempPath(), "journal.png")]);

        Assert.Equal("human-01", options.CampaignId);
        Assert.True(options.PreviewJournalPanel);
        Assert.False(options.UseCampaignSave);
    }

    [Fact]
    public void HumanSafetyCapturePreparesAChapterTwoEncounterWithoutUsingCampaignSave()
    {
        var path = Path.Combine(Path.GetTempPath(), "human-safety.png");
        var options = GameLaunchOptions.Parse(["--campaign", "human-01", "--screenshot-human-safety", path]);

        Assert.Equal(CampaignCaptureStage.HumanSafetyPreview, options.CampaignCapture);
        Assert.True(options.PreviewHumanCampaign);
        Assert.False(options.UseCampaignSave);
    }

    [Fact]
    public void HumanUndeadBattleCaptureUsesTheHumanCampaignWithoutSaving()
    {
        var path = Path.Combine(Path.GetTempPath(), "human-undead-battle.png");
        var options = GameLaunchOptions.Parse(["--screenshot-human-undead-battle", path]);

        Assert.Equal(CampaignCaptureStage.HumanUndeadBattle, options.CampaignCapture);
        Assert.True(options.PreviewHumanCampaign);
        Assert.False(options.UseCampaignSave);
    }

    [Fact]
    public void HumanDialogueCaptureOpensTheCustomsChoiceWithoutSaving()
    {
        var path = Path.Combine(Path.GetTempPath(), "human-dialogue.png");
        var options = GameLaunchOptions.Parse(["--campaign", "human-01", "--screenshot-human-dialogue", path]);

        Assert.Equal(CampaignCaptureStage.HumanDialogue, options.CampaignCapture);
        Assert.True(options.PreviewHumanCampaign);
        Assert.False(options.UseCampaignSave);
    }

    [Theory]
    [InlineData("--screenshot-human-dialogue-before", CampaignCaptureStage.HumanDialogueBeforeMorwen)]
    [InlineData("--screenshot-human-dialogue-after", CampaignCaptureStage.HumanDialogueAfterMorwen)]
    [InlineData("--screenshot-human-dialogue-choice", CampaignCaptureStage.HumanDialogueChoices)]
    public void HumanDialogueStageCapturesUseTheHumanCampaignWithoutSaving(string mode,
        CampaignCaptureStage expectedStage)
    {
        var path = Path.Combine(Path.GetTempPath(), "human-dialogue.png");
        var options = GameLaunchOptions.Parse([mode, path]);

        Assert.Equal(expectedStage, options.CampaignCapture);
        Assert.True(options.PreviewHumanCampaign);
        Assert.False(options.UseCampaignSave);
    }

    [Fact]
    public void HumanJournalCaptureShowsTheSelectedCustomsSummaryWithoutSaving()
    {
        var path = Path.Combine(Path.GetTempPath(), "human-journal.png");
        var options = GameLaunchOptions.Parse(["--campaign", "human-01", "--screenshot-human-journal", path]);

        Assert.Equal(CampaignCaptureStage.HumanJournalSummary, options.CampaignCapture);
        Assert.True(options.PreviewHumanCampaign);
        Assert.True(options.PreviewJournalPanel);
        Assert.False(options.UseCampaignSave);
    }

    [Theory]
    [InlineData("--screenshot-morwen-crypt", CampaignCaptureStage.MorwenCrypt)]
    [InlineData("--screenshot-morwen-siege-preview", CampaignCaptureStage.MorwenSiegePreview)]
    [InlineData("--screenshot-morwen-dialogue", CampaignCaptureStage.MorwenDialogue)]
    [InlineData("--screenshot-morwen-roots-map", CampaignCaptureStage.MorwenRootsMap)]
    [InlineData("--screenshot-morwen-epilogue", CampaignCaptureStage.MorwenEpilogue)]
    [InlineData("--screenshot-morwen-epilogue-2", CampaignCaptureStage.MorwenEpilogueSecond)]
    [InlineData("--screenshot-morwen-epilogue-3", CampaignCaptureStage.MorwenEpilogueThird)]
    public void MorwenSceneCaptureModesUseTheUndeadCampaignWithoutSaving(string mode,
        CampaignCaptureStage expectedStage)
    {
        var path = Path.Combine(Path.GetTempPath(), "morwen.png");
        var options = GameLaunchOptions.Parse(["--campaign", "undead-01", mode, path]);

        Assert.Equal(expectedStage, options.CampaignCapture);
        Assert.False(options.UseCampaignSave);
    }

    [Fact]
    public void BattleOnlyOptionsDoNotSilentlyChangeExploration()
    {
        var path = Path.Combine(Path.GetTempPath(), "preview.png");
        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(["--screenshot", path, "--night"]));
        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(["--screenshot-recruitment", path, "--seed", "42"]));
        Assert.Throws<ArgumentException>(() => GameLaunchOptions.Parse(["--screenshot-grid-descent", path, "--seed", "42"]));
    }
}
