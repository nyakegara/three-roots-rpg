using Game.Core.Content;
using Game.Core.Persistence;
using Game.MonoGame;
using Xunit;

namespace Game.Tests.Persistence;

public sealed class CampaignSaveIsolationTests
{
    [Fact]
    public void StartingSavingLoadingAndRestartingHumanCampaignKeepsFloraSaveUntouched()
    {
        var directory = Path.Combine(Path.GetTempPath(), "three-roots-save-isolation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var content = Path.Combine(AppContext.BaseDirectory, "content");
            var catalog = UnitCatalog.Load(Path.Combine(content, "units", "units.json")).Catalog!;
            var human = new CampaignLoader(catalog).Load(Path.Combine(content, "campaigns", "human-01.json")).Definition!;
            var flora = new CampaignLoader(catalog).Load(Path.Combine(content, "campaigns", "flora-01.json")).Definition!;
            var humanPath = CampaignSavePaths.GetCampaignSavePath(directory, human.Id);
            var floraPath = CampaignSavePaths.GetCampaignSavePath(directory, flora.Id);
            var leaderboardPath = Path.Combine(directory, "leaderboard.json");

            var floraCampaign = flora.CreateGameState();
            Assert.True(new CampaignProgressWriter(floraPath, leaderboardPath, flora.Id, flora.Map.Id, "flora-sentinel")
                .Save(floraCampaign, flora.Map.StartPosition!.Value).SaveSucceeded);
            var sentinel = File.ReadAllBytes(floraPath);

            var firstHumanRun = human.CreateGameState();
            Assert.True(new CampaignProgressWriter(humanPath, leaderboardPath, human.Id, human.Map.Id, "human-first")
                .Save(firstHumanRun, human.Map.StartPosition!.Value).SaveSucceeded);
            Assert.Equal(sentinel, File.ReadAllBytes(floraPath));

            var loaded = CampaignSerializer.Load(humanPath);
            Assert.True(loaded.Success, loaded.Message);
            var restored = human.CreateGameState();
            Assert.True(restored.TryRestoreSave(loaded.Save!, human.Id, human.PlayerFactionId,
                human.Map, catalog, out var error), error);

            var newHumanRun = human.CreateGameState();
            Assert.True(new CampaignProgressWriter(humanPath, leaderboardPath, human.Id, human.Map.Id, "human-restart")
                .Save(newHumanRun, human.Map.StartPosition.Value).SaveSucceeded);
            Assert.Equal(sentinel, File.ReadAllBytes(floraPath));
            Assert.Equal(Path.Combine(directory, "human-01.json"), humanPath);
            Assert.Equal(Path.Combine(directory, "flora-01.json"), floraPath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("..")]
    [InlineData("flora-01\\..\\saves")]
    [InlineData("/root/save")]
    public void CampaignSavePathRejectsIdsThatCouldEscapeTheSaveDirectory(string campaignId) =>
        Assert.Throws<ArgumentException>(() => CampaignSavePaths.GetCampaignSavePath(Path.GetTempPath(), campaignId));
}
