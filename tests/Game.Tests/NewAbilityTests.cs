using Game.Core.Combat;
using Game.Core.Geometry;
using Xunit;

namespace Game.Tests;

public sealed class NewAbilityTests
{
    private sealed class Roll(int value) : Random
    {
        public override int Next(int maxValue)
        {
            Assert.Equal(6, maxValue);
            return value;
        }
    }

    private static (Battle battle, BattleUnit actor, BattleUnit target) Setup(UnitAbility ability, int hp = 100, int roll = 0)
    {
        var map = new BattleMap(Enumerable.Range(0, 3).Select(i => new BattleTile(new HexCoord(i, 0))));
        var actor = new BattleUnit("a", BattleSide.Player, new(0,0), 3, 30, 6, 8, 3, 1, false, ability: ability);
        var target = new BattleUnit("b", BattleSide.Enemy, new(1,0), 1, hp, 2, 6, 3, 1, false);
        var other = new BattleUnit("c", BattleSide.Enemy, new(2,0), 1, 50, 2, 4, 3, 1, false);
        var battle = new Battle(map, [actor,target,other], new Roll(roll));
        battle.StartRound();
        return (battle,actor,target);
    }

    [Fact]
    public void BurnTicksThreeTimes()
    {
        var (battle, _, target) = Setup(UnitAbility.Burn);
        Assert.True(battle.Attack("a","b"));
        Assert.Equal(82, target.RemainingHitPoints);
        foreach (int hp in new[] { 80, 78, 76, 76 })
        {
            battle.EndActivation();
            Assert.Equal(hp, target.RemainingHitPoints);
            battle.EndActivation();
            battle.EndActivation();
            battle.StartRound();
        }
        Assert.Equal(0, target.BurnTurns);
    }

    [Fact]
    public void StunSkipsExactlyOneActivation()
    {
        for (int roll = 0; roll < 6; roll++)
        {
            var (battle, _, _) = Setup(UnitAbility.Stun, roll: roll);
            Assert.True(battle.Attack("a","b"));
            battle.EndActivation();
            Assert.Equal(roll == 0 ? "c" : "b", battle.ActiveUnit!.Id);
            while (battle.ActiveUnit != null) battle.EndActivation();
            battle.StartRound();
            battle.EndActivation();
            Assert.Equal("b", battle.ActiveUnit!.Id);
        }
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(100, 4)]
    public void DrainExcludesOverkill(int hp, int heal)
    {
        var (battle, actor, _) = Setup(UnitAbility.Vampirism, hp);
        actor.ApplyDamage(10);
        Assert.True(battle.Attack("a","b"));
        Assert.Equal(80 + heal, actor.RemainingHitPoints);
    }

    [Fact]
    public void KillBoostsOnlyNextMoveTurn()
    {
        var (battle, actor, _) = Setup(UnitAbility.Momentum, 5);
        Assert.True(battle.Attack("a","b"));
        Assert.Equal(3, actor.Movement);
        foreach (int movement in new[] { 6, 3 })
        {
            while (battle.ActiveUnit != null) battle.EndActivation();
            battle.StartRound();
            Assert.Equal(movement, actor.Movement);
        }
    }
}
