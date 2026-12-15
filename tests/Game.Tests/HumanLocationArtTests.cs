using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Game.Tests;

public sealed class HumanLocationArtTests
{
    [Theory]
    [InlineData("bell-house", "poi.human.bell-house")]
    [InlineData("old-customs", "poi.human.old-customs")]
    public void HumanStoryLocations_ResolveTheirOwnMapArt(string pointId, string expectedKey) =>
        Assert.Equal(expectedKey, HumanLocationArt.GetAssetKey(pointId));

    [Fact]
    public void UnknownStoryLocation_ReturnsNull() =>
        Assert.Null(HumanLocationArt.GetAssetKey("unmapped-point"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoryBuildingSprites_AcceptClicksAcrossTheirVisibleBounds(bool compact)
    {
        var ground = new Point(300, 240);
        var bounds = HumanLocationArt.Bounds(ground, compact);
        Assert.True(HumanLocationArt.HitTest(ground, compact, new(bounds.X + 2, bounds.Y + 2)));
        Assert.False(HumanLocationArt.HitTest(ground, compact, new(bounds.Right + 1, ground.Y + 1)));
    }
}
