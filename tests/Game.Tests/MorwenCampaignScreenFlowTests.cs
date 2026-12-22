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
    [Theory]
    [InlineData(635, "Map")]
    [InlineData(679, "Journal")]
    public void ExplorationCommandsFollowStackedButtons(int y, string expected)
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenRootsMap);
        screen.Update(new MouseState(1168, y, 0, ButtonState.Pressed, 0, 0, 0, 0), default, .016f);
        Assert.Equal(expected, Field<ExplorationPanels>(screen, "_panels").ActivePanel.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NegotiationsEndWithoutCrossing(bool trapped)
    {
        var (definition, _) = LoadMorwenCampaign();
        var game = definition.CreateGameState();
        CampaignCaptureSetup.PrepareMorwenEpilogue(game, trapped: trapped);
        Assert.True(game.IsVictory);
        Assert.False(game.EdricStandPending);
        Assert.False(game.CanAccessEncounter("edric-stand"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExecutionRequiresCrossingAndRestoresOutcome(bool win)
    {
        var (definition, units) = LoadMorwenCampaign();
        var game = definition.CreateGameState();
        CampaignCaptureSetup.PrepareMorwenEpilogue(game, execute: true, beforeEdric: true);
        var point = definition.Map.PointsOfInterest.Single(p => p.Id == "final-resolution");
        var save = game.CreateSave("undead-01", definition.Map.Id, point.Coordinate);
        Assert.False(game.IsVictory);
        var screen = new ExplorationScreen(ScreenTestResources.CreateCanvas(), ScreenTestResources.CreateAssets(),
            definition, units, restoreSave: save);
        Assert.NotNull(Field<EncounterScreen?>(screen, "_encounterScreen"));
        var legacy = definition.CreateGameState();
        Assert.True(legacy.TryRestoreSave(save with { EdricStandPending = false }, "undead-01", "undead",
            definition.Map, units, out var error), error);
        Assert.True(legacy.IsVictory);
        game = definition.CreateGameState();
        Assert.True(game.TryRestoreSave(save, "undead-01", "undead", definition.Map, units, out error), error);
        Assert.True(game.EdricStandPending);
        var session = game.TryStartEncounter(point, point.Coordinate, units).Session!;
        Assert.Equal("edric-stand", session.Encounter.Id);
        Assert.Equal(6, session.Battle.Units.Where(u => u.Side == Game.Core.Combat.BattleSide.Enemy)
            .Select(u => u.Position).Distinct().Count());
        var losingSide = win ? Game.Core.Combat.BattleSide.Enemy : Game.Core.Combat.BattleSide.Player;
        foreach (var unit in session.Battle.Units.Where(u => u.Side == losingSide))
            unit.ApplyDamage(int.MaxValue);
        game.ResolveEncounter(session);
        Assert.Equal(win, game.IsVictory);
        Assert.Equal(!win, game.IsDefeated);
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(game.CreateSave("undead-01", definition.Map.Id, point.Coordinate),
            "undead-01", "undead", definition.Map, units, out error), error);
        Assert.Equal(win, restored.IsVictory);
        Assert.Equal(!win, restored.IsDefeated);
        Assert.False(restored.CanAccessEncounter("edric-stand"));
    }

    [Fact]
    public void ShiftDragChoosesQuantityAndNormalDragSwapsOrMerges()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenRootsMap);
        var army = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign").Hero.Army;
        var slots = army.Formation.Positions;
        var first = slots[0]!;
        var second = slots[1]!;
        void Drag(int from, int to, bool shift = false)
        {
            var key = shift ? new KeyboardState(Keys.LeftShift) : default;
            screen.Update(new MouseState(447 + 77 * from, 650, 0, ButtonState.Pressed, 0, 0, 0, 0), key, .016f);
            screen.Update(new MouseState(447 + 77 * to, 650, 0, ButtonState.Released, 0, 0, 0, 0), default, .016f);
        }
        Drag(0, 4, true);
        Assert.True(screen.HasOpenModal);
        Press(screen, Keys.Escape);
        Assert.Null(slots[4]);
        Drag(0, 4, true);
        Press(screen, Keys.Home);
        Press(screen, Keys.Right);
        Press(screen, Keys.Enter);
        Assert.Equal(2, slots[4]!.Count);
        Assert.Equal(first.Count - 2, slots[0]!.Count);
        Drag(4, 1);
        Assert.Equal(second, slots[4]);
        Drag(1, 0);
        Assert.Equal(first, slots[0]);
        Assert.Null(slots[1]);
        Drag(4, 2);
        Assert.Null(slots[4]);
        Assert.Equal(second, slots[2]);
    }

    [Fact]
    public void SplitSurvivesSaveAndBattleWithRealLossesInOnlyOneSlot()
    {
        var (definition, units) = LoadMorwenCampaign();
        var game = definition.CreateGameState();
        Assert.True(game.ApplyChoice("arrival", "begin").Success);
        Assert.True(game.Hero.Army.Formation.Transfer(0, 4, 4));
        var save = game.CreateSave("undead-01", definition.Map.Id, definition.Map.StartPosition!.Value);
        var json = System.Text.Json.JsonSerializer.Serialize(save);
        save = System.Text.Json.JsonSerializer.Deserialize<Game.Core.Persistence.CampaignSave>(json)!;
        var loaded = definition.CreateGameState();
        Assert.True(loaded.TryRestoreSave(save, "undead-01", "undead", definition.Map, units, out var error), error);
        var point = definition.Map.PointsOfInterest.Single(p => p.Id == "roots-at-gate");
        var start = loaded.TryStartEncounter(point, point.Coordinate, units);
        Assert.True(start.Success, start.Message);
        var session = start.Session!;
        var battle = session.Battle;
        var front = battle.Units.Single(u => u.Id == "Player:0");
        var rear = battle.Units.Single(u => u.Id == "Player:4");
        Assert.Equal(8, front.Count);
        Assert.Equal(4, rear.Count);
        battle.StartRound();
        while (battle.ActiveUnit?.Side == Game.Core.Combat.BattleSide.Enemy) battle.EndActivation();
        Assert.Empty(session.GetMorwenRaiseOptions());
        rear.ApplyDamage(2 * rear.HitPointsPerCreature);
        Assert.Equal(rear.Id, Assert.Single(session.GetMorwenRaiseOptions()).BattleUnitId);
        Assert.False(session.TryUseMorwenAbility(front.UnitTypeId, front.Id).Success);
        Assert.True(session.TryUseMorwenAbility(rear.UnitTypeId, rear.Id).Success);
        foreach (var enemy in battle.GetEnemies(Game.Core.Combat.BattleSide.Player)) enemy.ApplyDamage(int.MaxValue);
        var result = loaded.ResolveEncounter(session);
        Assert.True(result.Success, result.Message);
        var after = loaded.Hero.Army.Formation.Positions;
        Assert.Equal(8, after[0]!.Count);
        Assert.Null(after[2]);
        Assert.Equal(2, after[4]!.Count);
        Assert.Equal(10, loaded.Hero.Army.Stacks.Single(s => s.UnitTypeId == rear.UnitTypeId).Count);
    }

    [Fact]
    public void DeliveryUsesVisitedStockAndKeepsMorwenInPlaceAcrossPurchases()
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenRootsMap);
        var game = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign");
        var gate = definition.Map.PointsOfInterest.Single(p => p.Id == "undead-gate-t1");
        var yard = definition.Map.PointsOfInterest.Single(p => p.Id == "undead-burial-yard-t2");
        var bell = definition.Map.PointsOfInterest.Single(p => p.Id == "undead-bell-t3");
        var start = Field<AdventureTravel>(screen, "_travel").Position;
        Assert.False(game.VisitRecruitmentSite(gate, yard.Coordinate));
        Assert.False(game.VisitRecruitmentSite(bell, bell.Coordinate));
        Assert.True(game.VisitRecruitmentSite(gate, gate.Coordinate));
        Press(screen, Keys.N);
        Assert.False(screen.HasOpenRecruitmentScreen);
        Assert.True(game.ApplyChoice("seed-cart", "let-seeds-pass").Success);
        Assert.True(game.CanDeliverFrom(gate.Id));
        Assert.False(game.CanDeliverFrom(yard.Id));
        Assert.False(game.CanDeliverFrom(bell.Id));
        var site = game.RecruitmentSites.Single(s => s.Id == gate.Id);
        var stock = site.Offers[0].RemainingStock;
        var gold = game.Hero.Gold;
        Press(screen, Keys.N);
        Assert.True(screen.HasOpenRecruitmentScreen);
        Press(screen, Keys.Enter);
        Assert.Equal(stock - 1, site.Offers[0].RemainingStock);
        Assert.True(game.Hero.Gold < gold);
        Press(screen, Keys.Escape);
        Assert.Equal(start, Field<AdventureTravel>(screen, "_travel").Position);
        Assert.True(game.VisitRecruitmentSite(yard, yard.Coordinate));
        Press(screen, Keys.N);
        Press(screen, Keys.Tab);
        var shop = Field<RecruitmentScreen>(screen, "_recruitmentScreen");
        Assert.Equal(yard.Id, Field<Game.Core.Economy.RecruitmentSite>(shop, "_site").Id);
        Press(screen, Keys.Escape);
        var save = game.CreateSave("undead-01", definition.Map.Id, definition.Map.StartPosition!.Value);
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(save, "undead-01", "undead", definition.Map, units, out var error), error);
        Assert.True(restored.CanDeliverFrom(gate.Id));
        Assert.True(restored.CanDeliverFrom(yard.Id));
        Assert.False(restored.CanDeliverFrom(bell.Id));
        Assert.Equal(stock - 1, restored.RecruitmentSites.Single(s => s.Id == gate.Id).Offers[0].RemainingStock);
    }

    [Theory]
    [InlineData("take-supplies", true)]
    [InlineData("let-seeds-pass", false)]
    public void DeliveryRequiresBothPassageAndVisit(string choice, bool visited)
    {
        var (definition, units) = LoadMorwenCampaign();
        var screen = CreateScreen(definition, units, CampaignCaptureStage.MorwenRootsMap);
        var game = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign");
        var gate = definition.Map.PointsOfInterest.Single(p => p.Id == "undead-gate-t1");
        if (visited) Assert.True(game.VisitRecruitmentSite(gate, gate.Coordinate));
        Assert.True(game.ApplyChoice("seed-cart", choice).Success);
        Press(screen, Keys.N);
        Assert.False(screen.HasOpenRecruitmentScreen);
    }

    [Fact]
    public void FerryRequiresTwoBattlesAndOneCollectionEvenAfterReload()
    {
        var (definition, units) = LoadMorwenCampaign();
        var game = definition.CreateGameState();
        CampaignCaptureSetup.PrepareMorwenRootsMap(game);
        Assert.False(game.SendWithFerryman(0, 2));
        Assert.True(game.ApplyChoice("ferryman", "release-ferryman").Success);
        var original = game.Hero.Army.Stacks[0].Count;
        Assert.False(game.SendWithFerryman(0, original + 1));
        Assert.True(game.SendWithFerryman(0, 2));
        Assert.False(game.SendWithFerryman(0, 1));
        Assert.Equal(original - 2, game.Hero.Army.Stacks[0].Count);
        Assert.False(game.CollectFerry());
        Assert.True(game.TryRestoreProgress(new([.. game.CompletedEncounterIds, "west-stairs"], false)));
        Assert.Equal(1, game.FerryBattlesLeft);
        Reload();
        Assert.False(game.CollectFerry());
        Assert.True(game.TryRestoreProgress(new([.. game.CompletedEncounterIds, "dock-raiders"], false)));
        Assert.Equal(0, game.FerryBattlesLeft);
        Assert.Equal(original - 2, game.Hero.Army.Stacks[0].Count);
        Assert.True(game.CollectFerry());
        Assert.Equal(original + 2, game.Hero.Army.Stacks[0].Count);
        Reload();
        Assert.False(game.CollectFerry());
        Assert.False(game.SendWithFerryman(0, 1));

        void Reload()
        {
            var save = game.CreateSave("undead-01", definition.Map.Id, definition.Map.StartPosition!.Value);
            game = definition.CreateGameState();
            Assert.True(game.TryRestoreSave(save, "undead-01", "undead", definition.Map, units, out var error), error);
        }
    }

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
        var campaign = Field<Game.Core.Campaigns.Campaign>(screen, "_campaign");
        Assert.True(campaign.CryptMemoryRead);
        Press(screen, Keys.Enter);
        Assert.Null(crypt.MemoryPage);
        Assert.Equal("К РАЗГОВОРУ", crypt.ActionLabel);
        var saved = campaign.CreateSave("undead-01", definition.Map.Id, definition.Map.StartPosition!.Value);
        var restored = definition.CreateGameState();
        Assert.True(restored.TryRestoreSave(saved, "undead-01", "undead", definition.Map, units, out var error), error);
        Assert.True(restored.CryptMemoryRead);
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
        Assert.Equal("К УСЫПАЛЬНИЦЕ", crypt.ActionLabel);
        Press(screen, Keys.Escape);
        var entrance = definition.Map.PointsOfInterest.Single(p => p.Id == "root-vault");
        Assert.Contains(entrance.Id, Field<AdventureMapPoints>(screen, "_points").ActiveQuestPoints()!);
        typeof(ExplorationScreen).GetMethod("VisitPoint", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(screen, [entrance]);
        crypt = Field<CryptExplorationScreen>(screen, "_cryptScreen");
        Assert.Equal("К УСЫПАЛЬНИЦЕ", crypt.ActionLabel);
        Press(screen, Keys.Enter);
        Assert.Null(Field<QuestChoiceScreen?>(screen, "_questScreen"));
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
