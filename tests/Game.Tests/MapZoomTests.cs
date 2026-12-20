using Game.MonoGame.Screens;
using Xunit;

namespace Game.Tests;

public sealed class MapZoomTests
{
    [Theory]
    [InlineData("flora-01", 90)]
    [InlineData("human-01", 80)]
    [InlineData("undead-01", 85)]
    public void StartsAtChapterScaleAndIgnoresModalScroll(string chapter, int initial)
    {
        var zoom = new MapZoom(chapter);
        Assert.False(zoom.Update(600, true));
        Assert.False(zoom.Update(960, false));
        Assert.False(zoom.Update(960, true));
        Assert.Equal(initial, zoom.Percent);
        Assert.False(zoom.Update(1020, true));
        Assert.True(zoom.Update(1080, true));
        Assert.Equal(initial + 5, zoom.Percent);
    }

    [Fact]
    public void StopsAtLimitsAndReversesWithoutExtraTicks()
    {
        var zoom = new MapZoom("human-01");
        zoom.Update(0, true);
        zoom.Update(-2400, true);
        Assert.Equal(65, zoom.Percent);
        zoom.Update(2400, true);
        Assert.Equal(130, zoom.Percent);
        zoom.Update(2280, true);
        Assert.Equal(125, zoom.Percent);
    }
}
