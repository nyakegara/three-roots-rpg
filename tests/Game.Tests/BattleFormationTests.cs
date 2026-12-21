using Game.Core.Campaigns;
using Xunit;

namespace Game.Tests;

public class BattleFormationTests
{
    [Fact]
    public void ReinforcementPreviewFillsAHoleWithoutChangingTheRealFormation()
    {
        var formation = new BattleFormation([new("a", 9)]);
        Assert.True(formation.Transfer(0, 4, 3));
        Assert.True(formation.Transfer(0, 2));
        var preview = formation.PreviewWith([new("a", 2), new("b", 1)]);
        Assert.Equal(new[] { new EncounterTroop("b", 1), new EncounterTroop("a", 8), new EncounterTroop("a", 3) }, preview);
        Assert.Null(formation.Positions[0]);
        Assert.Equal(6, formation.Positions[2]!.Count);
    }

    [Fact]
    public void InvalidTransfersLeaveSlotsUnchanged()
    {
        var formation = new BattleFormation([new("a",5),new("b",3)]);
        var original = formation.Positions.ToArray();
        Assert.False(formation.Transfer(0,1,2));
        Assert.False(formation.Transfer(0,4,6));
        Assert.False(formation.Transfer(0,4,0));
        Assert.False(formation.Transfer(0,0));
        Assert.False(formation.Transfer(-1,4));
        Assert.False(formation.Transfer(0,5));
        Assert.Equal(original,formation.Positions);
        Assert.False(formation.IsManual);
        Assert.True(formation.Transfer(0, 1));
        Assert.True(formation.IsManual);
    }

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
