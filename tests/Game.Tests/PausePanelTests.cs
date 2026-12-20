using Game.MonoGame;
using Game.MonoGame.Screens;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class PausePanelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_directory, "audio.json");

    [Fact]
    public void VolumeChangesAreIndependentAndPersistOnEscape()
    {
        var panel = new PausePanel(SettingsPath);
        panel.Open(true);
        Press(panel, Keys.Down);
        Press(panel, Keys.Left);
        Assert.Equal(34, panel.Settings.Music);
        Press(panel, Keys.Down);
        Press(panel, Keys.Right);
        Assert.True(panel.PreviewEffect);
        Press(panel, Keys.Down);
        Press(panel, Keys.Enter);
        Assert.Equal(0f, panel.Settings.Gain);
        Assert.Equal(PanelAction.Resume, Press(panel, Keys.Escape));
        Assert.False(panel.Visible);
        Assert.Equal(new AudioSettings(100, 34, 63, true), new PausePanel(SettingsPath).Settings);
    }

    [Fact]
    public void DragClampsToEndsAndResetRestoresDefaults()
    {
        var panel = new PausePanel(SettingsPath);
        panel.Open(false);
        MouseState Drag(int x) => new(x, 215, 0, ButtonState.Pressed, default, default, default, default);
        panel.Update(Drag(726), true, default, default);
        Assert.Equal(50, panel.Settings.Master);
        panel.Update(Drag(999), false, default, default);
        Assert.Equal(100, panel.Settings.Master);
        panel.Update(Drag(250), false, default, default);
        Assert.Equal(0, panel.Settings.Master);
        panel.Update(new MouseState(730, 405, 0, ButtonState.Pressed, default, default, default, default),
            true, default, default);
        Assert.Equal(new AudioSettings(), panel.Settings);
    }

    [Fact]
    public void MainMenuRequiresExplicitSelectionAndCorruptSettingsAreBackedUp()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, "broken");
        var panel = new PausePanel(SettingsPath);
        panel.Open(true);
        Assert.Equal(new AudioSettings(), panel.Settings);
        Press(panel, Keys.Left);
        for (var i = 0; i < 6; i++) Press(panel, Keys.Down);
        Assert.Equal(PanelAction.MainMenu, Press(panel, Keys.Enter));
        Assert.Equal("broken", File.ReadAllText(SettingsPath + ".bak"));
        Assert.Equal(95, AudioSettings.Load(SettingsPath).Master);
    }

    [Fact]
    public void EscapeAtHomeNeverExitsAndSettingsOpenSound()
    {
        bool opened = false;
        var menu = new CampaignSelectScreen(null!, null!, new(true, false, null, null, [], []),
            null, null, _ => Assert.Fail(), () => Assert.Fail(), () => Assert.Fail(), () => true)
            { OpenSound = () => opened = true };
        menu.Update(default, new KeyboardState(Keys.Escape), 0);
        menu.Update(new MouseState(640, 495, 0, ButtonState.Pressed, default, default, default, default), default, 0);
        menu.Update(default, new KeyboardState(Keys.Enter), 0);
        Assert.True(opened);
    }

    private static PanelAction Press(PausePanel panel, Keys key) =>
        panel.Update(default, false, new KeyboardState(key), default);

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
