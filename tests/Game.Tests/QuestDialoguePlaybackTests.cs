using System.Runtime.CompilerServices;
using Game.Core.Campaigns;
using Game.MonoGame;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class QuestDialoguePlaybackTests
{
    [Fact]
    public void ChoicesStayHiddenUntilTheLastLineAndCanOnlyBeSelectedOnce()
    {
        var choices = new[]
        {
            new QuestChoice("continue", "Continue", 0, 0),
            new QuestChoice("leave", "Leave", 0, 0)
        };
        var quest = new Quest("quest", "Scene", choices);
        var dialogue = new QuestDialogue("scene.test",
            [new DialogueParticipant("hero", "Hero", "portrait.human"),
             new DialogueParticipant("witness", "Witness", "portrait.human.caretaker", 1)],
            [new DialogueLine("hero", "First."), new DialogueLine("witness", "Last.")]);
        var playback = new QuestDialoguePlayback(quest, dialogue);

        Assert.False(playback.ChoicesVisible);
        Assert.Equal("hero", playback.CurrentSpeaker!.Id);
        Assert.False(playback.TrySelectChoice("continue", out _));
        Assert.True(playback.Advance());
        Assert.Equal("witness", playback.CurrentSpeaker!.Id);
        Assert.False(playback.ChoicesVisible);
        Assert.True(playback.Advance());
        Assert.True(playback.ChoicesVisible);
        Assert.Null(playback.CurrentLine);
        Assert.False(playback.Advance());
        Assert.False(playback.TrySelectChoice("unknown", out _));

        Assert.True(playback.TrySelectChoice("leave", out var selected));
        Assert.Equal("leave", selected!.Id);
        Assert.True(playback.ChoiceMade);
        Assert.False(playback.TrySelectChoice("continue", out _));
    }

    [Fact]
    public void FastForwardPreviewOpensChoicesWithoutChangingTheQuest()
    {
        var quest = new Quest("quest", "Scene", [new QuestChoice("accept", "Accept", 0, 1)]);
        var dialogue = new QuestDialogue("scene.test",
            [new DialogueParticipant("hero", "Hero", "portrait.human")],
            [new DialogueLine("hero", "One."), new DialogueLine("hero", "Two.")]);
        var playback = new QuestDialoguePlayback(quest, dialogue);

        playback.FastForwardToChoices();

        Assert.True(playback.ChoicesVisible);
        Assert.False(playback.ChoiceMade);
        Assert.Single(quest.Choices);
    }

    [Fact]
    public void WrapTextKeepsLongLinesInsideTheDialogueColumn()
    {
        const int columns = 22;
        const string longWord = "безпробеловбезпробеловбезпробелов";
        var lines = QuestChoiceScreen.WrapText(
            "Длинная реплика должна разбиваться на строки и оставаться целиком видимой даже при очень длинном слове " + longWord,
            columns);

        Assert.True(lines.Count > 3);
        Assert.All(lines, line => Assert.InRange(line.Length, 1, columns));
        Assert.Contains("безпробеловбезпробелов", string.Concat(lines));
    }

    [Fact]
    public void LongDialogueLinesPageWithoutRevealingChoicesEarly()
    {
        var quest = new Quest("quest", "Scene", [new QuestChoice("accept", "Accept", 0, 0)]);
        var dialogue = new QuestDialogue("scene.test",
            [new DialogueParticipant("speaker", "Speaker", "portrait.human")],
            [new DialogueLine("speaker", string.Join(' ', Enumerable.Repeat("длинная", 200)))]);
        var screen = CreateScreen(quest, dialogue);

        Press(screen, Keys.Enter);

        Assert.Equal(1, screen.DialoguePageIndex);
        Assert.False(screen.ChoicesVisible);
        for (var page = 0; page < 8 && !screen.ChoicesVisible; page++) Press(screen, Keys.Enter);
        Assert.True(screen.ChoicesVisible);
        Assert.Equal(0, screen.DialoguePageIndex);
    }

    [Fact]
    public void MouseWheelMovesTheSelectedChoiceWithTheVisibleWindow()
    {
        var quest = CreateQuest(4);
        var screen = CreateScreen(quest, SimpleDialogue());
        screen.PrepareChoicePreview();

        screen.Update(Pointer(-120), default);
        screen.Update(Pointer(-240), default);
        screen.Update(Pointer(-360), default);

        Assert.Equal(3, screen.ChoiceOffset);
        Assert.Equal(3, screen.SelectedChoiceIndex);

        screen.Update(Pointer(-240), default);
        screen.Update(Pointer(-120), default);

        Assert.Equal(1, screen.ChoiceOffset);
        Assert.Equal(1, screen.SelectedChoiceIndex);
    }

    [Fact]
    public void ChoicesBeyondTheFirstNineRemainSelectableByKeyboard()
    {
        var quest = CreateQuest(12);
        string? selected = null;
        var screen = CreateScreen(quest, SimpleDialogue(), id => selected = id);
        screen.PrepareChoicePreview();

        for (var index = 0; index < 11; index++) Press(screen, Keys.Down);

        Assert.Equal(12, screen.ChoiceCount);
        Assert.Equal(11, screen.SelectedChoiceIndex);
        Assert.True(screen.ChoiceOffset > 0);
        Press(screen, Keys.Enter);
        Assert.Equal("choice-11", selected);
    }

    [Fact]
    public void ScreenRejectsChoiceThatWouldOverflowItsVisibleRows()
    {
        var description = string.Join(' ', Enumerable.Repeat(new string('x', 38), 9));
        var quest = new Quest("quest", "Scene", [new QuestChoice("long", description, 0, 0)]);

        Assert.Throws<ArgumentException>(() => CreateScreen(quest, SimpleDialogue()));
    }

    [Fact]
    public void LegacyNarrativeUsesNeutralNarratorInsteadOfHeroPortrait()
    {
        var quest = new Quest("quest", "Scene", [new QuestChoice("accept", "Accept", 0, 0)],
            narrative: "Кабачок-проводник: Лиара, послушай.");
        var screen = CreateScreen(quest, dialogue: null);

        Assert.Equal("Рассказчик", screen.CurrentSpeaker!.Name);
        Assert.Empty(screen.CurrentSpeaker.PortraitKey);
    }

    [Fact]
    public void ActorSlotsStayInsideTheWindowForNineParticipants()
    {
        var actorBounds = typeof(QuestChoiceScreen).GetMethod("ActorBounds",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var window = new Microsoft.Xna.Framework.Rectangle(0, 0, 1280, 720);

        for (var index = 0; index < 9; index++)
        {
            var bounds = (Microsoft.Xna.Framework.Rectangle)actorBounds.Invoke(null, [index, 9])!;
            Assert.True(window.Contains(bounds), $"Participant {index} is outside the window: {bounds}.");
        }
    }

    [Theory]
    [InlineData(1, 0, 528)]
    [InlineData(2, 0, 320)]
    [InlineData(2, 1, 736)]
    [InlineData(3, 0, 160)]
    [InlineData(3, 1, 528)]
    [InlineData(3, 2, 896)]
    public void ChapterTwoActorSlotsUseOnePixelScaleAndSharedPanelBaseline(int count, int index, int x)
    {
        var actorBounds = typeof(QuestChoiceScreen).GetMethod("ActorBounds",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var bounds = (Microsoft.Xna.Framework.Rectangle)actorBounds.Invoke(null, [index, count])!;

        Assert.Equal(new Microsoft.Xna.Framework.Rectangle(x, 138, 224, 288), bounds);
        Assert.Equal(426, bounds.Bottom);
    }

    [Theory]
    [InlineData("commander")]
    [InlineData("caretaker")]
    [InlineData("morwen")]
    [InlineData("scribe")]
    [InlineData("pilot")]
    [InlineData("keeper")]
    [InlineData("mother")]
    [InlineData("watchman")]
    [InlineData("ferryman")]
    [InlineData("gardener")]
    public void FullLengthActorsHideLowerLegsBehindPanel(string actor)
    {
        Assert.Equal(426, QuestChoiceScreen.StagePlacement(0, 2, "vn.actor.edric").Bounds.Bottom);
        foreach (var count in new[] { 2, 3 })
        {
            var (bounds, scale) = QuestChoiceScreen.StagePlacement(count - 1, count, "vn.actor." + actor);
            Assert.Equal(40 * scale, bounds.Bottom - 426);
            Assert.Equal(0, bounds.X % scale);
            Assert.Equal(0, bounds.Y % scale);
        }
    }

    [Fact]
    public void SquashGuideSharesLiarasStageHeightAndHidesRootsBelowThePanel()
    {
        var guide = QuestChoiceScreen.StagePlacement(1, 2, "unit.flora.thorn-guard").Bounds;
        var liara = QuestChoiceScreen.StagePlacement(0, 2, "hero.flora").Bounds;
        Assert.InRange(guide.Top, liara.Top, liara.Top + 4);
        Assert.Equal(138, guide.Bottom - 426);
        Assert.Equal(liara.Right, guide.Left);
        Assert.False(guide.Intersects(liara));
    }

    [Fact]
    public void LiaraKeepsStaffVisibleAndLowerQuarterBehindDialoguePanel()
    {
        var (bounds, scale) = QuestChoiceScreen.StagePlacement(1, 3, "hero.flora");

        Assert.Equal(360, bounds.Width);
        Assert.Equal(480, bounds.Height);
        Assert.Equal(66, bounds.Top);
        Assert.Equal(120, bounds.Bottom - 426);
        Assert.Equal(1, scale);
    }

    [Fact]
    public void StageActorsAndSpeakerAvatarFaceTheirConversationPartner()
    {
        var cast = new[]
        {
            new DialogueParticipant("edric", "Эдрик", "portrait.human", actorSpriteKey: "vn.actor.edric"),
            new DialogueParticipant("caretaker", "Смотрительница", "portrait.human.caretaker",
                actorSpriteKey: "vn.actor.caretaker"),
            new DialogueParticipant("morwen", "Морвен", "portrait.undead", actorSpriteKey: "vn.actor.morwen")
        };

        Assert.False(QuestChoiceScreen.ShouldFlipStageActor(0, cast, "edric"));
        Assert.True(QuestChoiceScreen.ShouldFlipStageActor(1, cast, "edric"));
        Assert.True(QuestChoiceScreen.ShouldFlipStageActor(2, cast, "edric"));

        Assert.False(QuestChoiceScreen.ShouldFlipStageActor(0, cast, "morwen"));
        Assert.False(QuestChoiceScreen.ShouldFlipStageActor(1, cast, "morwen"));
        Assert.True(QuestChoiceScreen.ShouldFlipStageActor(2, cast, "morwen"));

        Assert.False(QuestChoiceScreen.ShouldFlipStageActor(0, cast, "caretaker"));
        Assert.True(QuestChoiceScreen.ShouldFlipStageActor(1, cast, "caretaker"));
        Assert.True(QuestChoiceScreen.ShouldFlipStageActor(2, cast, "caretaker"));
        Assert.True(QuestChoiceScreen.ShouldFlipSpeakerAvatar(1, cast, "caretaker"));

        var legacyCast = new[]
        {
            new DialogueParticipant("edric", "Эдрик", "portrait.human"),
            new DialogueParticipant("witness", "Свидетель", "portrait.human.witness")
        };
        Assert.False(QuestChoiceScreen.ShouldFlipSpeakerAvatar(1, legacyCast, "witness"));
    }

    private static Quest CreateQuest(int choiceCount) => new("quest", "Scene",
        Enumerable.Range(0, choiceCount).Select(index =>
            new QuestChoice($"choice-{index}", $"Choice {index}", 0, 0)));

    private static QuestDialogue SimpleDialogue() => new("scene.test",
        [new DialogueParticipant("speaker", "Speaker", "portrait.human")],
        [new DialogueLine("speaker", "Line.")]);

    private static QuestChoiceScreen CreateScreen(Quest quest, QuestDialogue? dialogue,
        Action<string>? choose = null)
    {
        if (dialogue is not null)
            quest = new Quest(quest.Id, quest.Title, quest.Choices, quest.PointOfInterestId,
                quest.Narrative, quest.IsOptional, dialogue);
        return new((PixelCanvas)RuntimeHelpers.GetUninitializedObject(typeof(PixelCanvas)),
            (AssetCatalog)RuntimeHelpers.GetUninitializedObject(typeof(AssetCatalog)),
            quest, choose ?? (_ => { }), () => { }, default, default);
    }

    private static void Press(QuestChoiceScreen screen, Keys key)
    {
        screen.Update(default, default);
        screen.Update(default, new KeyboardState(key));
    }

    private static MouseState Pointer(int scrollWheelValue) => new(0, 0, scrollWheelValue,
        ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released,
        ButtonState.Released);
}
