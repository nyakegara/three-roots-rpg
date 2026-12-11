using Game.Core.Combat;
using Game.Core.Geometry;
using Xunit;

namespace Game.Tests.Combat;

public sealed class AttackDamagePreviewTests
{
    [Theory]
    [InlineData(UnitAbility.None, false, UnitAbility.None, 15)]
    [InlineData(UnitAbility.Hunter, false, UnitAbility.None, 15)]
    [InlineData(UnitAbility.Hunter, true, UnitAbility.None, 22)]
    [InlineData(UnitAbility.Hunter, false, UnitAbility.RadiantModes, 15)]
    public void PredictedDamage_EqualsActualHealthLostBySurvivingTarget(UnitAbility ability,
        bool rangedTarget, UnitAbility targetAbility, long expected)
    {
        var attacker = new BattleUnit("attacker", BattleSide.Player, new HexCoord(0, 0),
            3, 10, 5, 1, 2, 1, false, ability: ability);
        var target = new BattleUnit("target", BattleSide.Enemy, new HexCoord(1, 0),
            1, 100, 1, 2, 2, 7, rangedTarget, ability: targetAbility);
        var battle = new Battle(new BattleMap(Enumerable.Range(0, 4)
                .Select(q => new BattleTile(new HexCoord(q, 0)))), [attacker, target]);
        battle.StartRound();
        battle.EndActivation();

        var predicted = BattleRules.GetAttackDamage(attacker, target);
        var before = target.RemainingHitPoints;
        Assert.True(battle.Attack(attacker.Id, target.Id));

        Assert.Equal(expected, predicted);
        Assert.True(target.IsAlive);
        Assert.Equal(predicted, before - target.RemainingHitPoints);
    }

    [Fact]
    public void HunterRecognizesAnInquisitorAsRangedAtDistance()
    {
        var attacker = new BattleUnit("attacker", BattleSide.Player, new HexCoord(0, 0),
            3, 10, 5, 3, 2, 4, true, ability: UnitAbility.Hunter);
        var target = new BattleUnit("target", BattleSide.Enemy, new HexCoord(3, 0),
            1, 100, 1, 1, 2, 1, false, ability: UnitAbility.RadiantModes);
        var battle = new Battle(new BattleMap(Enumerable.Range(0, 4)
            .Select(q => new BattleTile(new HexCoord(q, 0)))), [attacker, target]);
        battle.StartRound();

        Assert.Equal(22, BattleRules.GetAttackDamage(attacker, target));
        Assert.True(battle.Attack(attacker.Id, target.Id));
    }

    [Fact]
    public void HunterBonus_PreservesCheckedOverflowForPreviewAndAttack()
    {
        var attacker = new BattleUnit("attacker", BattleSide.Player, new HexCoord(0, 0),
            int.MaxValue, 1, int.MaxValue, 2, 2, 1, false, ability: UnitAbility.Hunter);
        var target = new BattleUnit("target", BattleSide.Enemy, new HexCoord(1, 0),
            1, 100, 1, 1, 2, 7, true);
        var battle = CreateBattle(attacker, target);
        battle.StartRound();

        Assert.Throws<OverflowException>(() => BattleRules.GetAttackDamage(attacker, target));
        Assert.Throws<OverflowException>(() => battle.Attack(attacker.Id, target.Id));
        Assert.Equal(100, target.RemainingHitPoints);
        Assert.False(battle.HasAttacked(attacker.Id));
    }

    private static Battle CreateBattle(BattleUnit attacker, BattleUnit target) =>
        new(new BattleMap([new BattleTile(attacker.Position), new BattleTile(target.Position)]),
            [attacker, target], new Random(1));
}
