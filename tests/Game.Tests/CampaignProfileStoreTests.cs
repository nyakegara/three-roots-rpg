using Game.MonoGame;
using Xunit;

namespace Game.Tests;

public sealed class CampaignProfileStoreTests
{
    [Fact]
    public void FreshMenuRejectsLockedHotkeysAndClicks()
    {
        var launches = new List<string>();
        var menu = new Game.MonoGame.Screens.CampaignSelectScreen(null!, null!,
            new(true, false, null, null, [], []), null, null, launches.Add, () => { }, () => { }, () => true);
        menu.Update(default, new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.D2), 0);
        menu.Update(default, new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.Enter), 0);
        menu.Update(new Microsoft.Xna.Framework.Input.MouseState(1000, 300, 0,
            Microsoft.Xna.Framework.Input.ButtonState.Pressed, default, default, default, default), default, 0);
        menu.Update(default, new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.NumPad3), 0);
        Assert.Empty(launches);
        menu.Update(default, new Microsoft.Xna.Framework.Input.KeyboardState(Microsoft.Xna.Framework.Input.Keys.Enter), 0);
        Assert.Equal("flora-01", Assert.Single(launches));
    }

    [Fact]
    public void ChapterAccessSurvivesReplaysAndProfileReloads()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "profile.json");
        var store = new CampaignProfileStore(path);
        try
        {
            Assert.Equal(1, store.Load().OpenChapter);
            Assert.True(store.RecordFloraVictory(out _));
            Assert.Equal(2, new CampaignProfileStore(path).Load().OpenChapter);
            Assert.True(store.RecordHumanEnding("stand-with-living", out _));
            Assert.True(store.RecordFloraVictory(out _));
            Assert.Equal(3, new CampaignProfileStore(path).Load().OpenChapter);
        }
        finally
        {
            if (File.Exists(path)) Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void MorwenUnlockRequiresAndRecordsACompletedEdricEnding()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "profile.json");
            var store = new CampaignProfileStore(path);
            Assert.False(store.Load().MorwenUnlocked);

            Assert.True(store.RecordHumanEnding("raise-watch", out var error), error);

            var loaded = store.Load();
            Assert.True(loaded.Success, loaded.Message);
            Assert.True(loaded.MorwenUnlocked);
            Assert.Equal("raise-watch", loaded.HumanEndingId);
            Assert.True(store.RecordHumanEnding("raise-watch", out _));
            Assert.Empty(Directory.GetFiles(directory, "*.backup-*.json"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ProfileKeepsBothEdricEndingsAndUnlocksTheAchievement()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new CampaignProfileStore(Path.Combine(directory, "profile.json"));
            Assert.True(store.RecordHumanEnding("raise-watch", out var error), error);
            Assert.True(store.RecordHumanEnding("stand-with-living", out error), error);

            var loaded = store.Load();
            Assert.True(loaded.Success, loaded.Message);
            Assert.Equal("stand-with-living", loaded.HumanEndingId);
            Assert.Equal(new[] { "raise-watch", "stand-with-living" }, loaded.HumanEndingIds);
            Assert.Contains("both-edric-pasts", loaded.AchievementIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReplayingAnEarlierEndingUpdatesTheCurrentPrehistoryWithoutLosingEitherEnding()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new CampaignProfileStore(Path.Combine(directory, "profile.json"));
            Assert.True(store.RecordHumanEnding("raise-watch", out var error), error);
            Assert.True(store.RecordHumanEnding("stand-with-living", out error), error);
            Assert.True(store.RecordHumanEnding("raise-watch", out error), error);

            var loaded = store.Load();
            Assert.True(loaded.Success, loaded.Message);
            Assert.Equal("raise-watch", loaded.HumanEndingId);
            Assert.Equal(new[] { "raise-watch", "stand-with-living" }, loaded.HumanEndingIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MorwenAchievementsArePersistentAndIdempotent()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new CampaignProfileStore(Path.Combine(directory, "profile.json"));
            Assert.True(store.RecordAchievements(["morwen-execute", "not-a-real-achievement"], out var error), error);
            Assert.True(store.RecordAchievements(["morwen-execute"], out error), error);

            Assert.Equal(new[] { "morwen-execute" }, store.Load().AchievementIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CorruptProfileIsPreservedAndDoesNotUnlockMorwen()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "profile.json");
            File.WriteAllText(path, "not-json");
            var store = new CampaignProfileStore(path);

            Assert.False(store.Load().MorwenUnlocked);
            Assert.False(store.RecordHumanEnding("stand-with-living", out _));
            Assert.Equal("not-json", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
