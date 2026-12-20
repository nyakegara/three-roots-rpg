using System.Reflection;
using Game.Core.Navigation;
using Game.Core.Content;
using Game.MonoGame;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class MorwenCampaignScreenFlowTests
{
    [Fact]
    public void BellCloseUpHoldsForTheReplyAndTheMothersReactionOnly()
    {
        var (definition, _) = LoadMorwenCampaign();
        var quest = definition.CreateGameState().Quests.Single(q => q.Id == "last-refrain");
        var scene = new QuestChoiceScreen(
            ScreenTestResources.CreateCanvas(),
            ScreenTestResources.CreateAssets(),
            quest, _ => Assert.Fail("Unexpected choice"), () => Assert.Fail("Cancelled"), default, default);
        scene.PrepareDialogueLinePreview(7);
        Assert.False(scene.ShowingChoirCloseUp);
        foreach (var speaker in new[] { "choir", "mother", "edric" })
        {
            scene.Update(Pointer(), new KeyboardState(Keys.Enter));
            scene.Update(Pointer(), default);
            Assert.Equal(speaker, scene.CurrentSpeaker?.Id);
            Assert.Equal(speaker != "edric", scene.ShowingChoirCloseUp);
        }
    }

    [Fact]
    public void MemoryCanBeRewoundFinishedAndDismissedWithoutLeavingTheCrypt()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenCrypt);
        var crypt = Field<CryptExplorationScreen>(screen, "_cryptScreen");
        Press(screen, Keys.Right);
        Press(screen, Keys.Up);
        Press(screen, Keys.Enter);
        Assert.Equal(0, crypt.MemoryPage);
        Press(screen, Keys.Space);
        Assert.Equal(1, crypt.MemoryPage);
        Press(screen, Keys.Left);
        Assert.Equal(0, crypt.MemoryPage);
        Press(screen, Keys.Right);
        Press(screen, Keys.Enter);
        Assert.Equal(2, crypt.MemoryPage);
        Press(screen, Keys.Enter);
        Assert.Null(crypt.MemoryPage);
        Press(screen, Keys.Enter);
        Press(screen, Keys.Escape);
        Assert.Null(crypt.MemoryPage);
        Assert.Same(crypt, Field<CryptExplorationScreen>(screen, "_cryptScreen"));
    }

    [Fact]
    public void CryptMapShowsBeforeRootVaultDialogueAndCanReachItsTwoOpenStairs()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenCrypt);
        Assert.NotNull(Field<CryptExplorationScreen?>(screen, "_cryptScreen"));
        Assert.Null(Field<QuestChoiceScreen?>(screen, "_questScreen"));
        Assert.Contains("crypt-breach", Field<Game.Core.Campaigns.Campaign>(screen, "_campaign").CompletedEncounterIds);

        Press(screen, Keys.Right); // East stair to the root hall.
        Press(screen, Keys.Enter); // Continue from the hall into the branch dialogue.

        Assert.Null(Field<CryptExplorationScreen?>(screen, "_cryptScreen"));
        Assert.NotNull(Field<QuestChoiceScreen?>(screen, "_questScreen"));
        Assert.False(Field<Game.Core.Campaigns.Campaign>(screen, "_campaign").SelectedChoiceIds
            .ContainsKey("root-vault"));
    }

    [Fact]
    public void MorwenVictoryUsesThreeSequentialEpilogueScenes()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenEpilogue);
        var campaign = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign");
        Assert.True(campaign.IsVictory);

        Press(screen, Keys.Right);
        Assert.Equal(1, Field<int>(screen, "_morwenEpiloguePage"));
        Press(screen, Keys.Enter);
        Assert.Equal(2, Field<int>(screen, "_morwenEpiloguePage"));
        Press(screen, Keys.Right);
        Assert.Equal(2, Field<int>(screen, "_morwenEpiloguePage"));
        Assert.True(Field<bool>(screen, "_showResults"));
        Press(screen, Keys.Left);
        Assert.False(Field<bool>(screen, "_showResults"));
        Assert.Equal(2, Field<int>(screen, "_morwenEpiloguePage"));
    }

    [Theory]
    [InlineData("execute", "seal-path", "cut.sentence")]
    [InlineData("execute", "divert-roots", "cut.sentence")]
    [InlineData("deal", "seal-path", "cut.exchange")]
    [InlineData("deal", "divert-roots", "cut.refusal")]
    public void GroveArtFollowsTheDecisionAndExit(string decision, string passage, string art) =>
        Assert.Equal(art, CampaignEndingRenderer.GroveArt(decision, passage));

    [Fact]
    public void CryptClicksOutsideNodesRemainAvailableToTheModalButtons()
    {
        Assert.Null(CryptExplorationScreen.FindNearestNode(new Point(1070, 583)));
        Assert.Equal(4, CryptExplorationScreen.FindNearestNode(new Point(1110, 348)));
    }

    [Fact]
    public void ConfirmedSiegeShowsLiaraBeforeStartingBattle()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenSiegePreview);
        Press(screen, Keys.Enter);
        Assert.NotNull(Field<object?>(screen, "_siegeIntro"));
        Assert.Null(Field<BattleScreen?>(screen, "_battleScreen"));
        Press(screen, Keys.Enter);
        Assert.Null(Field<object?>(screen, "_siegeIntro"));
        Assert.NotNull(Field<BattleScreen?>(screen, "_battleScreen"));
    }

    [Fact]
    public void MorwenSiegePreviewShowsBeforeTheFinalBattle()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenSiegePreview);

        Assert.NotNull(Field<EncounterScreen?>(screen, "_encounterScreen"));
        Assert.Equal(7, Field<Game.Core.Campaigns.Campaign>(screen, "_campaign").CompletedBattleCount);
    }

    private static (CampaignDefinition Definition, UnitCatalog Units) LoadMorwenCampaign()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "undead-01.json")).Definition!;
        return (definition, units);
    }

    private static ExplorationScreen CreateScreen(CampaignDefinition definition, UnitCatalog units,
        CampaignCaptureStage capture) => new(
        ScreenTestResources.CreateCanvas(),
        ScreenTestResources.CreateAssets(), definition, units,
        capture: capture);

    [Fact]
    public void FreshGameOpensArrivalAndEveryDecisionHasSpokenConsequences()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.None);
        Assert.NotNull(Field<QuestChoiceScreen?>(screen, "_questScreen"));
        foreach (var quest in definition.CreateGameState().Quests)
        foreach (var choice in quest.Choices)
        {
            var playback = new QuestDialoguePlayback(quest, quest.Dialogue!);
            playback.FastForwardToChoices();
            Assert.True(playback.TrySelectChoice(choice.Id, out _));
            var speakers = new HashSet<string>();
            while (!playback.ChoicesVisible)
            {
                speakers.Add(playback.CurrentSpeaker!.Id);
                Assert.True(playback.Advance());
            }
            Assert.True(speakers.Count >= 2, choice.Id);
        }
    }

    [Theory]
    [InlineData(Keys.D1)]
    [InlineData(Keys.D2)]
    public void RootDecisionReturnsToHallWithMemoryAndExitAvailable(Keys choice)
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenCrypt);
        var crypt = Field<CryptExplorationScreen>(screen, "_cryptScreen");
        Press(screen, Keys.Right);
        Press(screen, Keys.Enter);
        var dialogue = Field<QuestChoiceScreen>(screen, "_questScreen");
        dialogue.PrepareChoicePreview();
        Press(screen, choice);
        Assert.False(dialogue.ChoicesVisible);
        for (int i = 0; i < 10 && Field<QuestChoiceScreen?>(screen, "_questScreen") != null; i++)
            Press(screen, Keys.Enter);
        Assert.Same(crypt, Field<CryptExplorationScreen?>(screen, "_cryptScreen"));
        Assert.Contains("root-vault", Field<Game.Core.Campaigns.Campaign>(screen, "_campaign").CompletedQuestIds);
        Press(screen, Keys.Up);
        Press(screen, Keys.Enter);
        Assert.Equal(0, crypt.MemoryPage);
        Press(screen, Keys.Escape);
        Press(screen, Keys.Escape);
        Assert.False(screen.HasOpenModal);
    }

    [Theory]
    [InlineData("ferryman", "release-ferryman", "undead-gate-t1")]
    [InlineData("seed-cart", "let-seeds-pass", "undead-burial-yard-t2")]
    public void ShortcutRequiresChoiceAndSupportsReturnTrip(string start, string choice, string destination)
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenRootsMap);
        var campaign = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign");
        var points = definition.Map.Navigation!.Points;
        var travel = new AdventureTravel(Field<AdventureTravel>(screen, "_travel").Surface, points[start]);
        typeof(ExplorationScreen).GetField("_travel", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(screen, travel);
        Press(screen, Keys.T);
        Assert.Equal(points[start], Field<AdventureTravel>(screen, "_travel").Position);
        Assert.True(campaign.ApplyChoice(start, choice).Success);
        Press(screen, Keys.T);
        Assert.Equal(points[destination], Field<AdventureTravel>(screen, "_travel").Position);
        Press(screen, Keys.T);
        Assert.Equal(points[start], Field<AdventureTravel>(screen, "_travel").Position);
    }

    private static void Press(ExplorationScreen screen, Keys key)
    {
        screen.Update(Pointer(), default, 0.016f);
        screen.Update(Pointer(), new KeyboardState(key), 0.016f);
    }

    private static MouseState Pointer() => new(640, 650, 0, ButtonState.Released,
        ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
}
