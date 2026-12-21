using Game.MonoGame.Screens;
using Xunit;

namespace Game.Tests;

public sealed class RecruitmentLayoutTests
{
    [Theory]
    [InlineData(920, 5, 1)]
    [InlineData(957, 5, 1)]
    [InlineData(1023, 5, 3)]
    [InlineData(1088, 5, 5)]
    [InlineData(1200, 5, 5)]
    [InlineData(1200, 0, 0)]
    [InlineData(957, 1, 1)]
    public void SliderClampsToAvailableStock(int x, int limit, int quantity) =>
        Assert.Equal(quantity, RecruitmentLayout.QuantityAt(x, limit));

    [Theory]
    [InlineData(810, 580, -1)]
    [InlineData(934, 580, 1)]
    public void QuantityDeltaAt_UsesVisibleQuantityButtonCoordinates(int x, int y, int expectedDelta)
    {
        Assert.Equal(expectedDelta, RecruitmentLayout.QuantityDeltaAt(x, y));
    }
}
