using Game.Core.Campaigns;
using Game.Core.Content;
using Game.Core.Persistence;
using Game.Core.Navigation;
using Xunit;

namespace Game.Tests.Content;

public sealed class UndeadCampaignProgressionTests
{
    [Fact]
    public void ArchiveRepliesFollowTheirSpeakersWhenDialogueGrows()
    {
        var (definition, _) = LoadUndead();
        var original = definition.Quests.Single(q => q.Quest.Id == "final-resolution").Quest.Dialogue!;
        var extra = new DialogueLine(original.Lines[0].SpeakerId, "Ещё одна реплика.");
        var edited = new QuestDialogue(original.BackgroundKey, original.Participants,
            [extra, .. original.Lines], original.StageBackgroundKey);

        var archive = edited.WithArchiveText();
        Assert.Same(extra, archive.Lines[0]);
        Assert.Contains(archive.Lines, line => line.SpeakerId == "edric" && line.Text.StartsWith("Я помог тебе"));
        Assert.Contains(archive.Lines, line => line.SpeakerId == "morwen" && line.Text.StartsWith("Скажи. Моего"));
        Assert.Contains(edited.Lines, line => line.Text.StartsWith("Я вывел часть людей"));
        Assert.Same(archive, archive.WithArchiveText());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndeadSaveRestoresAtAndAfterFinalResolution(bool chooseEnding)
    {
        var (definition, units) = LoadUndead();
        var completed = CreateFinalCampaign(definition, chooseEnding);
        var save = completed.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var restored = definition.CreateGameState();

        Assert.True(restored.TryRestoreSave(save, definition.Id, definition.PlayerFactionId,
            definition.Map, units, out var error), error);
        Assert.Equal("raise-watch", restored.InheritedEdricEnding);
        Assert.Equal(chooseEnding, restored.IsVictory);
        Assert.Equal(!chooseEnding, restored.IsFinalePending);
        Assert.Equal(chooseEnding, restored.SelectedChoiceIds.ContainsKey("final-resolution"));
        if (!chooseEnding) Assert.True(restored.CanAccessQuest("final-resolution"));
    }

    [Fact]
    public void RequiredMainEncountersCannotSkipTheNameGardenOrLiaraMeeting()
    {
        var (definition, _) = LoadUndead();
        var campaign = definition.CreateGameState();
        Assert.True(campaign.TryRestoreChoices([
            new SavedQuestChoice("arrival", "begin"),
            new SavedQuestChoice("root-vault", "seal-path")
        ]));
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["roots-at-gate", "overgrown-lane"], false)));
        Assert.False(campaign.CanAccessEncounter("crypt-breach"));

        Assert.True(campaign.TryRestoreChoices([
            new SavedQuestChoice("arrival", "begin"),
            new SavedQuestChoice("name-garden", "share-copy"),
            new SavedQuestChoice("root-vault", "seal-path")
        ]));
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls"], false)));
        Assert.False(campaign.CanAccessEncounter("bell-tower-watch"));
    }

    [Fact]
    public void RestoredRunUsesItsSavedEdricEndingForTheFinalDialogue()
    {
        var (definition, units) = LoadUndead();
        var savedCampaign = definition.CreateGameState("raise-watch");
        var save = savedCampaign.CreateSave(definition.Id, definition.Map.Id, definition.Map.StartPosition!.Value);
        var screen = new Game.MonoGame.Screens.ExplorationScreen(
            ScreenTestResources.CreateCanvas(),
            ScreenTestResources.CreateAssets(), definition, units, restoreSave: save,
            inheritedEdricEnding: "stand-with-living");
        var campaign = (Game.Core.Campaigns.Campaign)typeof(Game.MonoGame.Screens.ExplorationScreen)
            .GetField("_campaign", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(screen)!;
        var finalDialogue = campaign.Quests.Single(quest => quest.Id == "final-resolution").Dialogue!;

        Assert.Equal("raise-watch", campaign.InheritedEdricEnding);
        Assert.Contains("вынести книгу", finalDialogue.Lines[8].Text);
        Assert.Contains("Моего слова", finalDialogue.Lines[9].Text);
    }

    [Theory]
    [InlineData("raise-watch", "вынести книгу", "Моего слова")]
    [InlineData("stand-with-living", "вывел часть людей", "не отдам долине")]
    public void FinalDialogueKeepsEachEdricEndingCoherent(string ending, string edricLine, string morwenLine)
    {
        var (definition, _) = LoadUndead();
        var campaign = definition.CreateGameState(ending);
        var dialogue = campaign.Quests.Single(quest => quest.Id == "final-resolution").Dialogue!;

        Assert.Contains(edricLine, dialogue.Lines[8].Text);
        Assert.Contains(morwenLine, dialogue.Lines[9].Text);
    }

    [Fact]
    public void NecropolisRoutesRespectTerrainAndReachEveryLandmark()
    {
        var (definition, _) = LoadUndead();
        var nav = definition.Map.Navigation!;
        var surface = new AdventureSurface(nav);
        var finder = new AdventurePathfinder(surface);
        Assert.Equal(24, nav.Points.Count);
        Assert.Equal(3344f, nav.Width * 2);
        Assert.Equal(1882f, nav.Height * 2);
        foreach (var (id, point) in nav.Points)
            Assert.True(finder.FindPath(nav.Start, point).IsReachable, id);
        foreach (var point in new MapPosition[] { new(1520,710), new(834,390), new(439,672),
                     new(194,300), new(850,727), new(830,700), new(1030,170), new(215,395), new(1258,265) })
            Assert.False(surface.IsWalkable(point), point.ToString());
        foreach (var crop in new MapPosition[] { new(645,660), new(754,690), new(984,688),
                     new(1080,728), new(815,793), new(950,803) })
            Assert.True(finder.FindPath(nav.Start, crop).IsReachable, crop.ToString());
    }

    [Fact]
    public void ChoirAppearsWithItsFirstReplyAtTheBell()
    {
        var (definition, _) = LoadUndead();
        var dialogue = definition.CreateGameState().Quests.Single(q => q.Id == "last-refrain").Dialogue!;
        var choir = dialogue.Participants.Single(p => p.Id == "choir");
        Assert.Equal("vn.actor.choir", choir.ActorSpriteKey);
        Assert.Equal("vn.avatar.choir", choir.AvatarKey);
        Assert.Equal(6, choir.VisibleFromLine);
        Assert.Equal(choir.VisibleFromLine, dialogue.Lines.TakeWhile(l => l.SpeakerId != choir.Id).Count());
    }

    [Fact]
    public void OptionalChoicesOpenTheirMappedShortcuts()
    {
        var (definition, _) = LoadUndead();
        var navigation = Assert.IsType<AdventureNavigation>(definition.Map.Navigation);

        var ferryman = definition.CreateGameState();
        var ferryBefore = PathLength(navigation, ferryman, "ferryman", "roots-at-gate");
        Assert.True(ferryman.ApplyChoice("arrival", "begin").Success);
        Assert.True(ferryman.TryRestoreProgress(new CampaignProgressSnapshot(["roots-at-gate"], false)));
        Assert.True(ferryman.ApplyChoice("ferryman", "release-ferryman").Success);
        var ferryAfter = PathLength(navigation, ferryman, "ferryman", "roots-at-gate");
        Assert.True(ferryAfter < ferryBefore);

        var gardener = definition.CreateGameState();
        var gardenBefore = PathLength(navigation, gardener, "seed-cart", "undead-burial-yard-t2");
        Assert.True(gardener.ApplyChoice("arrival", "begin").Success);
        Assert.True(gardener.TryRestoreProgress(new CampaignProgressSnapshot(
            ["roots-at-gate", "overgrown-lane", "crypt-breach"], false)));
        Assert.True(gardener.ApplyChoice("seed-cart", "let-seeds-pass").Success);
        var gardenAfter = PathLength(navigation, gardener, "seed-cart", "undead-burial-yard-t2");
        Assert.True(gardenAfter < gardenBefore);
    }

    private static float PathLength(AdventureNavigation navigation,
        Game.Core.Campaigns.Campaign campaign, string from, string to)
    {
        var path = new AdventurePathfinder(new AdventureSurface(navigation, campaign.IsUnlocked))
            .FindPath(navigation.Points[from], navigation.Points[to]);
        Assert.True(path.IsReachable);
        return path.Length;
    }

    private static (CampaignDefinition Definition, UnitCatalog Units) LoadUndead()
    {
        var content = Path.Combine(AppContext.BaseDirectory, "content");
        var catalogResult = UnitCatalog.Load(Path.Combine(content, "units", "units.json"));
        Assert.True(catalogResult.Success, string.Join(Environment.NewLine, catalogResult.Errors));
        var units = Assert.IsType<UnitCatalog>(catalogResult.Catalog);
        var loaded = new CampaignLoader(units).Load(Path.Combine(content, "campaigns", "undead-01.json"));
        Assert.True(loaded.Success, string.Join(Environment.NewLine, loaded.Errors));
        return (loaded.Definition!, units);
    }

    private static Game.Core.Campaigns.Campaign CreateFinalCampaign(CampaignDefinition definition,
        bool chooseEnding)
    {
        var campaign = definition.CreateGameState("raise-watch");
        var choices = new List<SavedQuestChoice>
        {
            new("arrival", "begin"),
            new("name-garden", "share-copy"),
            new("root-vault", "seal-path"),
            new("fugitives", "demand-guard"),
            new("last-refrain", "lay-to-rest")
        };
        if (chooseEnding) choices.Add(new SavedQuestChoice("final-resolution", "deal"));
        Assert.True(campaign.TryRestoreChoices(choices));
        Assert.True(campaign.TryRestoreProgress(new CampaignProgressSnapshot([
            "roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls",
            "bell-tower-watch", "west-wall", "last-grove"
        ], false)));
        return campaign;
    }
}
