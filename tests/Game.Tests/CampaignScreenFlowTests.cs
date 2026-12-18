using System.Reflection;
using System.Runtime.CompilerServices;
using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.Navigation;
using Game.Core.Persistence;
using Game.Core.World;
using Game.MonoGame;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class CampaignScreenFlowTests
{
    [Fact]
    public void MorwenBattle_UsesUndeadFactionWithEdricPortrait()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json")).Definition!;
        var campaign = definition.CreateGameState();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));
        Assert.True(campaign.ApplyChoice("old-customs", "raise-watch").Success);
        Assert.True(campaign.ApplyChoice("dam-approach", "mark-crossing").Success);
        var point = definition.Map.PointsOfInterest.Single(candidate => candidate.Id == "dam-guard");
        var start = campaign.TryStartEncounter(point, point.Coordinate, units);
        Assert.True(start.Success, start.Message);
        var session = start.Session!;
        Assert.Equal("edric", session.HeroId);
        Assert.All(session.Battle.Units.Where(unit => unit.Side == BattleSide.Player), unit =>
            Assert.StartsWith("undead.", unit.UnitTypeId, StringComparison.Ordinal));

        var battleScreen = new BattleScreen(
            (PixelCanvas)RuntimeHelpers.GetUninitializedObject(typeof(PixelCanvas)),
            (AssetCatalog)RuntimeHelpers.GetUninitializedObject(typeof(AssetCatalog)), units, session,
            () => campaign.ResolveEncounter(session), () => { }, default, default);
        var hud = typeof(BattleScreen).GetField("_hud", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(battleScreen)!;
        Assert.Equal("edric", hud.GetType().GetProperty("HeroId")!.GetValue(hud));
        var factionProperty = hud.GetType().GetProperty("HeroFactionId");
        Assert.NotNull(factionProperty);
        Assert.Equal("undead", factionProperty!.GetValue(hud));
    }

    [Fact]
    public void MorwenChoice_RefreshesCurrentTravelSurfaceAndPreservesPosition()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "human-01.json")).Definition!;
        var screen = new ExplorationScreen(
            (PixelCanvas)RuntimeHelpers.GetUninitializedObject(typeof(PixelCanvas)),
            (AssetCatalog)RuntimeHelpers.GetUninitializedObject(typeof(AssetCatalog)), definition, units);
        var campaign = Field<Campaign>(screen, "_campaign");
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)));
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["silent-ford", "flooded-road", "evacuation-road"], false)));

        var map = Field<WorldMap>(screen, "_map");
        var navigation = map.Navigation!;
        var position = navigation.Points["old-customs"];
        var surface = new AdventureSurface(navigation, campaign.IsUnlocked);
        var travel = new AdventureTravel(surface, position);
        SetField(screen, "_surface", surface);
        SetField(screen, "_travel", travel);
        var citadel = navigation.Points["citadel-archive"];
        var northernGate = surface.IsSegmentWalkable(new(850, 539), new(960, 539));
        var southernGate = surface.IsSegmentWalkable(new(770, 691), new(880, 694));
        Assert.True(campaign.IsUnlocked("northern-crossing"));
        Assert.False(campaign.IsUnlocked("southern-dam"));
        Assert.True(northernGate);
        Assert.True(southernGate);
        Assert.False(travel.Select(citadel));
        Assert.True(travel.Preview.IsReachable);
        Assert.True(travel.Select(citadel));
        Assert.True(travel.IsMoving);

        var quest = campaign.Quests.Single(candidate => candidate.Id == "old-customs");
        typeof(ExplorationScreen).GetMethod("ResolveQuestChoice", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(screen, [quest, "raise-watch"]);

        Assert.True(campaign.IsUnlocked("southern-dam"));
        Assert.False(campaign.IsUnlocked("northern-crossing"));
        Assert.Equal(position, travel.Position);
        Assert.Same(travel, Field<AdventureTravel>(screen, "_travel"));
        Assert.False(travel.IsMoving);
        Assert.Null(travel.Destination);
        Assert.False(surface.IsSegmentWalkable(new(850, 539), new(960, 539)));
        Assert.True(surface.IsSegmentWalkable(new(770, 691), new(880, 694)));
        Assert.False(travel.Select(citadel));
        Assert.True(travel.Preview.IsReachable);
        Assert.All(travel.Preview.Points.Zip(travel.Preview.Points.Skip(1)), segment =>
            Assert.True(surface.IsSegmentWalkable(segment.First, segment.Second)));
        Assert.True(travel.Select(citadel));
        Assert.True(travel.Advance(10000));
        Assert.Equal(citadel, travel.Position);
    }

    [Theory]
    [InlineData("help", "plants-pasture-battle")]
    [InlineData("refuse", "farmers-pasture-battle")]
    public void PastureChoice_ReachesBattleAndReturnsThroughScreen(string choice, string encounterId)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "flora-01.json")).Definition!;
        var screen = new ExplorationScreen(
            (PixelCanvas)RuntimeHelpers.GetUninitializedObject(typeof(PixelCanvas)),
            (AssetCatalog)RuntimeHelpers.GetUninitializedObject(typeof(AssetCatalog)), definition, units);
        var campaign = Field<Campaign>(screen, "_campaign");
        var map = Field<WorldMap>(screen, "_map");
        var travel = Field<AdventureTravel>(screen, "_travel");
        var economy = new EconomyRules();
        var site = campaign.RecruitmentSites.Single(site => site.Id == "starting-clearing");
        Assert.True(economy.TryRecruit(campaign.Hero, site, "flora.thorn-guard", 8).Success);
        Assert.True(economy.TryRecruit(campaign.Hero, site, "flora.sprout", 4).Success);

        AdvanceDialogue(screen);
        Press(screen, Keys.D1); // Accept the guide's one available choice.
        Assert.Contains("guide-introduction", campaign.CompletedQuestIds);
        Approach(screen, travel, map.Navigation!.Points["pasture-request"]);
        Press(screen, Keys.E);
        Assert.NotNull(Field<QuestChoiceScreen?>(screen, "_questScreen"));
        AdvanceDialogue(screen);
        Press(screen, choice == "help" ? Keys.D1 : Keys.D2);
        Assert.False(campaign.SelectedChoiceIds.ContainsKey("pasture-choice"));
        Assert.Equal("liara", Field<QuestChoiceScreen>(screen, "_questScreen").CurrentSpeaker?.Id);
        Press(screen, Keys.Enter);
        Assert.Equal("farmer", Field<QuestChoiceScreen>(screen, "_questScreen").CurrentSpeaker?.Id);
        Press(screen, Keys.Enter);
        Assert.Equal(choice, campaign.SelectedChoiceIds["pasture-choice"]);
        Assert.Contains(choice == "help" ? "растения" : "крестьян", CampaignJournalEntries.IslandObjective(campaign));
        Assert.Null(Field<BattleScreen?>(screen, "_battleScreen"));
        Assert.Equal(choice == "help", Field<EncounterScreen?>(screen, "_encounterScreen") is null);

        if (choice == "help")
        {
            Assert.DoesNotContain(encounterId, campaign.CompletedEncounterIds);
            Approach(screen, travel, map.Navigation.Points[encounterId]);
            Press(screen, Keys.E);
        }
        Assert.NotNull(Field<EncounterScreen?>(screen, "_encounterScreen"));
        Press(screen, Keys.Escape); // Leaving the confirmation must not count as a loss.
        Assert.Null(Field<EncounterScreen?>(screen, "_encounterScreen"));
        Assert.DoesNotContain(encounterId, campaign.CompletedEncounterIds);
        Press(screen, Keys.E);
        Assert.NotNull(Field<EncounterScreen?>(screen, "_encounterScreen"));
        Press(screen, Keys.Enter);
        Assert.Null(Field<EncounterScreen?>(screen, "_encounterScreen"));
        Assert.NotNull(Field<BattleScreen?>(screen, "_battleScreen"));

        var session = Field<CampaignBattle?>(campaign, "_activeEncounter");
        Assert.NotNull(session);
        SimulateBattle(session!.Battle);
        Assert.Equal(BattleSide.Player, session.Battle.Winner);
        Press(screen, Keys.Enter);
        Assert.Null(Field<BattleScreen?>(screen, "_battleScreen"));
        Assert.Contains(encounterId, campaign.CompletedEncounterIds);
        Assert.True(campaign.IsUnlocked("north-gate"));
        Assert.Contains("рыцарей", CampaignJournalEntries.IslandObjective(campaign));
        Assert.Contains(choice == "help" ? "нанять" : "скидку",
            CampaignJournalEntries.IslandOutcome(campaign, "pasture-choice", choice));
        Assert.False(screen.HasOpenModal);
    }

    private static void Approach(ExplorationScreen screen, AdventureTravel travel, MapPosition landmark)
    {
        travel.SelectApproach(landmark);
        Assert.True(travel.SelectApproach(landmark));
        for (var step = 0; step < 1000 && travel.IsMoving; step++) screen.Update(Pointer(), default, 0.1f);
        Assert.False(travel.IsMoving);
        Assert.True(travel.CanInteractWith(landmark));
    }

    private static void Press(ExplorationScreen screen, Keys key)
    {
        screen.Update(Pointer(), default, 0.016f);
        screen.Update(Pointer(), new KeyboardState(key), 0.016f);
    }

    private static void AdvanceDialogue(ExplorationScreen screen)
    {
        var questScreen = Field<QuestChoiceScreen?>(screen, "_questScreen");
        Assert.NotNull(questScreen);
        var playback = typeof(QuestChoiceScreen).GetField("_playback", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(questScreen)!;
        var dialogue = (Game.Core.Campaigns.QuestDialogue)playback.GetType()
            .GetProperty("Dialogue")!.GetValue(playback)!;
        for (var line = 0; line < dialogue.Lines.Count; line++) Press(screen, Keys.Enter);
    }

    // Keep the pointer off the battlefield: these tests exercise keyboard/modal flow,
    // not texture alpha picking, and intentionally have no GPU-backed asset catalog.
    private static MouseState Pointer() => new(640, 650, 0, ButtonState.Released,
        ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static void SimulateBattle(Battle battle)
    {
        var ai = new BattleAi();
        battle.StartRound();
        for (var step = 0; step < 10000 && !battle.IsFinished; step++)
        {
            var active = battle.ActiveUnit;
            if (active is null)
            {
                battle.StartRound();
                continue;
            }
            var action = ai.ChooseAction(battle, active.Id);
            var applied = action.Type switch
            {
                BattleActionType.Move => battle.Move(active.Id, action.Destination!.Value),
                BattleActionType.Attack => battle.Attack(active.Id, action.TargetId!),
                _ => EndActivation()
            };
            Assert.True(applied, $"AI action {action.Type} was rejected for {active.Id}.");

            bool EndActivation()
            {
                battle.EndActivation();
                return true;
            }
        }
        Assert.True(battle.IsFinished);
    }
}
