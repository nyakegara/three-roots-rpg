using System.Globalization;

namespace Game.MonoGame;

public enum BattleCaptureStage { Opening, Healing, Result, Arrow, Magic, ArrowImpact, MagicImpact, Melee, Range, Target, RangedTarget, HolyFire, BlockedShot, AfterAttack, SpriteTarget, Initiative, HunterAttack, HunterRest, ActionLock, Outpost, Undead }
public enum CampaignCaptureStage { None, EmptyEncounter, ReadyEncounter, Combat, Result, Returned, AfterChoice, HumanSafetyPreview, HumanUndeadBattle, HumanDialogue, HumanDialogueBeforeMorwen, HumanDialogueAfterMorwen, HumanDialogueChoices, HumanJournalSummary, CampaignSelect, MorwenBattle, MorwenSiege, MorwenSiegePreview, MorwenCrypt, MorwenDialogue, MorwenRootsMap, MorwenEpilogue, MorwenEpilogueSecond, MorwenEpilogueThird }

/// <summary>Launch settings shared by interactive previews and reproducible screenshots.</summary>
public sealed record GameLaunchOptions
{
    public string CampaignId { get; init; } = "flora-01";
    public bool CampaignIdExplicit { get; init; }
    public bool ShowCampaignSelector => ScreenshotPath is null && !PreviewHumanCampaign &&
        !BattlePreview && !PlayableCombat && !CampaignIdExplicit;
    public string? ScreenshotPath { get; init; }
    public bool BattlePreview { get; init; }
    public bool PlayableCombat { get; init; }
    public BattleCaptureStage CombatCapture { get; init; }
    public CampaignCaptureStage CampaignCapture { get; init; }
    public bool PreviewDescent { get; init; }
    public bool PreviewQuestHover { get; init; }
    public bool PreviewNorthTrail { get; init; }
    public bool PreviewIdleMap { get; init; }
    public bool PreviewMapPanel { get; init; }
    public bool PreviewJournalPanel { get; init; }
    public bool PreviewNavigation { get; init; }
    public bool PreviewFreeTravel { get; init; }
    public bool PreviewHumanCampaign { get; init; }
    public bool PreviewHumanDam { get; init; }
    public bool UseCampaignSave => ScreenshotPath is null && !PreviewHumanCampaign;
    public string? PreviewRecruitmentSiteId { get; init; }
    public string? PreviewMapSiteId { get; init; }
    public int BattleSeed { get; init; } = 1729;
    public bool Night { get; init; }
    public int MapPixelSize { get; init; }
    public string MapDetailStyle { get; init; } = "original";

    public static GameLaunchOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? mode = null;
        string? screenshot = null;
        var seed = 1729;
        var hasSeed = false;
        var night = false;
        var mapPixelSize = 0;
        var mapDetailStyle = "original";
        var campaignId = "flora-01";
        var hasCampaignId = false;
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "--campaign":
                    if (hasCampaignId || ++index >= args.Length ||
                        args[index] is not ("flora-01" or "human-01" or "undead-01"))
                        throw new ArgumentException("--campaign requires flora-01, human-01 or undead-01 and must not be repeated.");
                    campaignId = args[index];
                    hasCampaignId = true;
                    break;
                case "--map-detail":
                    if (mapDetailStyle != "original" || ++index >= args.Length ||
                        args[index] is not ("sharpen" or "pixel"))
                        throw new ArgumentException("--map-detail requires sharpen or pixel and must not be repeated.");
                    mapDetailStyle = args[index];
                    break;
                case "--map-pixels":
                    if (mapPixelSize != 0 || ++index >= args.Length ||
                        !int.TryParse(args[index], out mapPixelSize) || mapPixelSize is < 1 or > 2)
                        throw new ArgumentException("--map-pixels requires 1 or 2 and must not be repeated.");
                    break;
                case "--seed":
                    if (hasSeed || ++index >= args.Length ||
                        !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                        throw new ArgumentException("--seed requires one 32-bit integer and must not be repeated.");
                    hasSeed = true;
                    break;
                case "--night":
                    if (night) throw new ArgumentException("--night must not be repeated.");
                    night = true;
                    break;
                case "--battle":
                case "--combat":
                case "--combat-undead":
                case "--human-map":
                    SetMode(argument);
                    break;
                case "--screenshot-site-t1":
                case "--screenshot-site-t2":
                case "--screenshot-site-t3":
                case "--screenshot-site-peasants":
                case "--screenshot":
                case "--screenshot-quest-hover":
                case "--screenshot-north-trail":
                case "--screenshot-idle-map":
                case "--screenshot-map":
                case "--screenshot-human-map":
                case "--screenshot-human-overview":
                case "--screenshot-human-navigation":
                case "--screenshot-human-dam":
                case "--screenshot-navigation":
                case "--screenshot-travel":
                case "--screenshot-journal":
                case "--screenshot-grid":
                case "--screenshot-combat":
                case "--screenshot-combat-night":
                case "--screenshot-grid-descent":
                case "--screenshot-recruitment":
                case "--screenshot-recruitment-sun":
                case "--screenshot-recruitment-spore":
                case var _ when CampaignStage(argument) != CampaignCaptureStage.None ||
                                CombatStage(argument) != BattleCaptureStage.Opening:
                    SetMode(argument);
                    if (++index >= args.Length || !Path.IsPathFullyQualified(args[index]))
                        throw new ArgumentException(argument + " requires an absolute PNG output path.");
                    screenshot = Path.GetFullPath(args[index]);
                    break;
                default:
                    throw new ArgumentException("Unknown launch option: " + argument);
            }
        }

        var battle = mode is "--battle" or "--screenshot-grid" or "--screenshot-grid-descent";
        if (mapPixelSize > 0 && mapDetailStyle != "original")
            throw new ArgumentException("Choose --map-pixels or --map-detail, not both.");
        ValidateCampaignMode(mode, hasCampaignId, campaignId);
        var combatStage = CombatStage(mode);
        var combat = combatStage != BattleCaptureStage.Opening ||
            mode is "--combat" or "--screenshot-combat" or "--screenshot-combat-night";
        if ((hasSeed || night) && !battle && !combat && !(night && !hasSeed && mode == "--screenshot-idle-map"))
            throw new ArgumentException("--seed and --night require --battle, --combat or their screenshot modes.");
        if (hasSeed && mode == "--screenshot-grid-descent")
            throw new ArgumentException("The fixed descent fixture does not accept a generated seed.");

        return new GameLaunchOptions
        {
            CampaignId = campaignId,
            CampaignIdExplicit = hasCampaignId,
            ScreenshotPath = screenshot,
            MapPixelSize = mapPixelSize,
            MapDetailStyle = mapDetailStyle,
            BattlePreview = battle,
            PlayableCombat = combat,
            CampaignCapture = CampaignStage(mode),
            CombatCapture = combatStage,
            PreviewDescent = mode == "--screenshot-grid-descent",
            PreviewQuestHover = mode == "--screenshot-quest-hover",
            PreviewNorthTrail = mode == "--screenshot-north-trail",
            PreviewIdleMap = mode == "--screenshot-idle-map",
            PreviewMapPanel = mode is "--screenshot-map" or "--screenshot-navigation" or "--screenshot-map-after-choice"
                or "--screenshot-human-overview" or "--screenshot-human-navigation",
            PreviewNavigation = mode is "--screenshot-navigation" or "--screenshot-human-navigation",
            PreviewHumanCampaign = mode is "--human-map" or "--screenshot-human-map" or "--screenshot-human-overview"
                or "--screenshot-human-navigation" or "--screenshot-human-dam" or "--screenshot-human-safety"
                or "--screenshot-human-undead-battle" or "--screenshot-human-dialogue" or
                "--screenshot-human-dialogue-before" or "--screenshot-human-dialogue-after" or
                "--screenshot-human-dialogue-choice" or "--screenshot-human-journal",
            PreviewHumanDam = mode == "--screenshot-human-dam",
            PreviewFreeTravel = mode == "--screenshot-travel",
            PreviewJournalPanel = mode is "--screenshot-journal" or "--screenshot-human-journal",
            PreviewMapSiteId = mode switch
            {
                "--screenshot-site-t1" => "starting-clearing",
                "--screenshot-site-t2" => "flora-tier-two",
                "--screenshot-site-t3" => "flora-tier-three",
                "--screenshot-site-peasants" => "peasant-recruitment",
                _ => null
            },
            PreviewRecruitmentSiteId = mode switch
            {
                "--screenshot-recruitment" => "starting-clearing",
                "--screenshot-recruitment-sun" => "sunny-clearing",
                "--screenshot-recruitment-spore" => "spore-circle",
                _ => null
            },
            BattleSeed = seed,
            Night = night || mode == "--screenshot-combat-night"
        };

        void SetMode(string requested)
        {
            if (mode is not null) throw new ArgumentException("Choose one scene or screenshot mode.");
            mode = requested;
        }
    }

    private static void ValidateCampaignMode(string? mode, bool hasCampaignId, string campaignId)
    {
        if (mode is null) return;
        if (hasCampaignId && mode == "--human-map")
            throw new ArgumentException("--campaign cannot be combined with the diagnostic --human-map mode.");
        if (mode.StartsWith("--screenshot-morwen-", StringComparison.Ordinal) &&
            (!hasCampaignId || campaignId != "undead-01"))
            throw new ArgumentException("Morwen battle captures require --campaign undead-01.");
        var humanCapture = mode.StartsWith("--screenshot-human-", StringComparison.Ordinal);
        if (hasCampaignId && humanCapture && campaignId != "human-01")
            throw new ArgumentException("Human campaign screenshots cannot be combined with --campaign flora-01.");
        if (hasCampaignId && campaignId == "human-01" && !humanCapture &&
            mode is not ("--screenshot-map" or "--screenshot-navigation" or "--screenshot-journal"))
            throw new ArgumentException($"Launch fixture '{mode}' is not supported with --campaign human-01.");
    }

    private static CampaignCaptureStage CampaignStage(string? mode) => mode switch
    {
        "--screenshot-encounter-empty" => CampaignCaptureStage.EmptyEncounter,
        "--screenshot-encounter" => CampaignCaptureStage.ReadyEncounter,
        "--screenshot-campaign-battle" => CampaignCaptureStage.Combat,
        "--screenshot-campaign-result" => CampaignCaptureStage.Result,
        "--screenshot-after-encounter" => CampaignCaptureStage.Returned,
        "--screenshot-after-choice" or "--screenshot-map-after-choice" => CampaignCaptureStage.AfterChoice,
        "--screenshot-human-safety" => CampaignCaptureStage.HumanSafetyPreview,
        "--screenshot-human-undead-battle" => CampaignCaptureStage.HumanUndeadBattle,
        "--screenshot-human-dialogue" => CampaignCaptureStage.HumanDialogue,
        "--screenshot-human-dialogue-choice" => CampaignCaptureStage.HumanDialogueChoices,
        "--screenshot-human-dialogue-before" => CampaignCaptureStage.HumanDialogueBeforeMorwen,
        "--screenshot-human-dialogue-after" => CampaignCaptureStage.HumanDialogueAfterMorwen,
        "--screenshot-human-journal" => CampaignCaptureStage.HumanJournalSummary,
        "--screenshot-campaign-select" => CampaignCaptureStage.CampaignSelect,
        "--screenshot-morwen-battle" => CampaignCaptureStage.MorwenBattle,
        "--screenshot-morwen-siege" => CampaignCaptureStage.MorwenSiege,
        "--screenshot-morwen-siege-preview" => CampaignCaptureStage.MorwenSiegePreview,
        "--screenshot-morwen-crypt" => CampaignCaptureStage.MorwenCrypt,
        "--screenshot-morwen-dialogue" => CampaignCaptureStage.MorwenDialogue,
        "--screenshot-morwen-roots-map" => CampaignCaptureStage.MorwenRootsMap,
        "--screenshot-morwen-epilogue" => CampaignCaptureStage.MorwenEpilogue,
        "--screenshot-morwen-epilogue-2" => CampaignCaptureStage.MorwenEpilogueSecond,
        "--screenshot-morwen-epilogue-3" => CampaignCaptureStage.MorwenEpilogueThird,
        _ => CampaignCaptureStage.None
    };

    private static BattleCaptureStage CombatStage(string? mode) => mode switch
    {
        "--screenshot-combat-outpost" => BattleCaptureStage.Outpost,
        "--screenshot-combat-undead" or "--combat-undead" => BattleCaptureStage.Undead,
        "--screenshot-combat-heal" => BattleCaptureStage.Healing,
        "--screenshot-combat-result" => BattleCaptureStage.Result,
        "--screenshot-combat-arrow" => BattleCaptureStage.Arrow,
        "--screenshot-combat-magic" => BattleCaptureStage.Magic,
        "--screenshot-combat-holy-fire" => BattleCaptureStage.HolyFire,
        "--screenshot-combat-blocked" => BattleCaptureStage.BlockedShot,
        "--screenshot-combat-after-attack" => BattleCaptureStage.AfterAttack,
        "--screenshot-combat-sprite-target" => BattleCaptureStage.SpriteTarget,
        "--screenshot-combat-initiative" => BattleCaptureStage.Initiative,
        "--screenshot-combat-action" => BattleCaptureStage.ActionLock,
        "--screenshot-combat-hunter" => BattleCaptureStage.HunterAttack,
        "--screenshot-combat-hunter-rest" => BattleCaptureStage.HunterRest,
        "--screenshot-combat-arrow-impact" => BattleCaptureStage.ArrowImpact,
        "--screenshot-combat-magic-impact" => BattleCaptureStage.MagicImpact,
        "--screenshot-combat-melee" => BattleCaptureStage.Melee,
        "--screenshot-combat-range" => BattleCaptureStage.Range,
        "--screenshot-combat-target" => BattleCaptureStage.Target,
        "--screenshot-combat-ranged-target" => BattleCaptureStage.RangedTarget,
        _ => BattleCaptureStage.Opening
    };
}
