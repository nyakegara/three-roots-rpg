using Game.Core.Combat;
using Game.Core.Geometry;
using Xunit;

namespace Game.Tests.Combat;

public sealed class ShrubTests
{
    [Theory]
    [InlineData(UnitAbility.None)]
    [InlineData(UnitAbility.RadiantModes)]
    public void CoveredTargetRequiresAdjacentAttack(UnitAbility ability)
    {
        var attacker = new BattleUnit("actor", BattleSide.Player, new HexCoord(0, 0),
            1, 10, 5, 1, 2, 7, ability == UnitAbility.None, ability: ability);
        var map = new BattleMap(Enumerable.Range(0, 4)
            .Select(q => new BattleTile(new HexCoord(q, 0), hasCover: q < 3)));
        Assert.True(BattleRules.CanAttackTile(attacker, map.GetTile(new(1, 0))!, map));
        Assert.False(BattleRules.CanAttackTile(attacker, map.GetTile(new(2, 0))!, map));
        Assert.True(BattleRules.CanAttackTile(attacker, map.GetTile(new(3, 0))!, map));
    }
}
