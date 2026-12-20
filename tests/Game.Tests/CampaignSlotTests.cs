using Game.MonoGame;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class CampaignSlotTests
{
    [Fact]
    public void ReplaysHaveIndependentFilesAndBackupsAreNotSlots()
    {
        var dir = Directory.CreateTempSubdirectory("three-roots-slots-");
        try
        {
            var primary = CampaignSavePaths.GetCampaignSavePath(dir.FullName, "flora-01");
            Assert.Equal(primary, CampaignSavePaths.ForNewRun(primary));
            File.WriteAllText(primary, "first");
            var second = CampaignSavePaths.ForNewRun(primary);
            File.WriteAllText(second, "second");
            File.WriteAllText(primary + ".invalid.json", "backup");
            File.WriteAllText(Path.Combine(dir.FullName, "human-01.json"), "other chapter");
            Assert.Equal(new[] { primary, second }, CampaignSavePaths.Existing(primary).ToArray());
            File.WriteAllText(primary, "resumed");
            Assert.Equal("second", File.ReadAllText(second));
        }
        finally { dir.Delete(true); }
    }

    private readonly List<string> _started = [];
    private readonly List<CampaignSlot> _loaded = [];
    private CampaignSelectScreen Menu() => new(null!, null!, new(true, false, null, null, [], []),
        Enumerable.Range(0, 6).Select(i => new CampaignSlot("flora-01", $"run-{i}", DateTime.UtcNow.AddDays(-i),
            1, i, 0, i == 0)).ToArray(), null, _started.Add, () => Assert.Fail(), () => { }, () => true)
        { ContinueRun = _loaded.Add };

    private static void Press(CampaignSelectScreen menu, params Keys[] keys)
    {
        foreach (var key in keys)
        {
            menu.Update(default, new KeyboardState(key), 0);
            menu.Update(default, default, 0);
        }
    }

    [Fact]
    public void ContinueOpensListAndThenResumesSuspendedGame()
    {
        var menu = Menu();
        Press(menu, Keys.Enter);
        Assert.Empty(_loaded);
        Press(menu, Keys.Enter);
        Assert.True(Assert.Single(_loaded).Suspended);
        Assert.Empty(_started);
    }

    [Fact]
    public void CanChooseOlderRunBeyondFirstPage()
    {
        var menu = Menu();
        Press(menu, Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);
        Assert.Equal("run-4", Assert.Single(_loaded).Path);
        Assert.Empty(_started);
    }

    [Fact]
    public void CampaignCardConfirmsFreshStartEvenWithPausedRun()
    {
        var menu = Menu();
        Press(menu, Keys.Down, Keys.Enter, Keys.Enter, Keys.Escape);
        Assert.Empty(_started);
        Press(menu, Keys.Enter, Keys.Up, Keys.Enter);
        Assert.Equal("flora-01", Assert.Single(_started));
        Assert.Empty(_loaded);
    }
}
