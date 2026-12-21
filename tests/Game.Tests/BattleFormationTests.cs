using Game.Core.Campaigns;
using Xunit;

namespace Game.Tests;

public class BattleFormationTests
{
    [Fact]
    public void EqualHalvesMergeAndOriginalArmyStaysIntact()
    {
        EncounterTroop[] army = [new("a", 6), new("b", 1)];
        var formation = new BattleFormation(army);
        Assert.True(formation.Split(0, 3));
        Assert.Equal(3, formation.Slots[2].Count);
        Assert.False(formation.Merge(1));
        Assert.True(formation.Merge(2));
        Assert.Equal(army, formation.Slots);
        Assert.Equal(6, army[0].Count);
    }

    [Fact]
    public void SplitCannotEmptyAStackOrExceedFiveSlots()
    {
        var formation = new BattleFormation([new("a", 8)]);
        Assert.False(formation.Split(0, 8));
        Assert.False(formation.Split(0, 0));
        for (int i = 0; i < 4; i++) Assert.True(formation.Split(0, 1));
        Assert.False(formation.Split(0, 1));
        Assert.Equal(8, formation.Slots.Sum(s => s.Count));
    }
}
