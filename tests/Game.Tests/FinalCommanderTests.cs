using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Geometry;
using Game.MonoGame;
using Xunit;

namespace Game.Tests;

public class FinalCommanderTests
{
    [Fact]
    public void RootsStopMovementForOneRoundButNotAttacks()
    {
        var a = new BattleUnit("a", BattleSide.Player, new(0,0), 1, 20, 2, 8, 3, 1, false);
        var b = new BattleUnit("b", BattleSide.Enemy, new(1,0), 1, 20, 2, 5, 3, 1, false);
        var battle = new Battle(new BattleMap([new BattleTile(a.Position), new BattleTile(b.Position),
            new BattleTile(new HexCoord(0,1))]), [a,b]);
        battle.StartRound();
        battle.MarkRoots([a.Position, b.Position]);
        Assert.False(battle.HasMoved("a"));
        battle.EndActivation();
        battle.EndActivation();
        battle.StartRound();
        Assert.False(battle.Move("a", new(0,1)));
        Assert.True(battle.Attack("a","b"));
        Assert.Equal(18,b.RemainingHitPoints);
        battle.EndActivation();
        Assert.False(battle.HasMoved("b"));
        battle.EndActivation();
        battle.StartRound();
        Assert.True(battle.Move("a", new(0,1)));
    }

    [Fact]
    public void CrossingMarksStrongestStackThenStrikesEveryOtherRound()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json")).Catalog!;
        var def = new CampaignLoader(units).Load(Path.Combine(root, "campaigns", "undead-01.json")).Definition!;
        var game = def.CreateGameState();
        CampaignCaptureSetup.PrepareMorwenEpilogue(game, execute: true, beforeEdric: true);
        var point = def.Map.PointsOfInterest.Single(p => p.Id == "final-resolution");
        var session = game.TryStartEncounter(point,point.Coordinate,units).Session!;
        Assert.Equal(68L, session.Encounter.GoldForLosses(183));
        var battle = session.Battle;
        battle.StartRound();
        foreach (var round in new[] { 1, 3 })
        {
            Assert.Equal(round, battle.Round);
            var victim = battle.Units.Where(u => u.IsAlive && u.Side == BattleSide.Player)
                .OrderByDescending(u => u.TotalDamage).ThenBy(u => u.Id, StringComparer.Ordinal).First();
            Assert.Equal(victim.Position, battle.VolleyTarget);
            Assert.Null(battle.VolleyImpact);
            var hp = victim.RemainingHitPoints;
            while (battle.ActiveUnit != null) battle.EndActivation();
            battle.StartRound();
            Assert.Null(battle.VolleyTarget);
            Assert.Equal(victim.Position, battle.VolleyImpact);
            Assert.Equal(victim.Id, battle.VolleyVictimId);
            Assert.Equal(Math.Max(0, hp - 50), victim.RemainingHitPoints);
            if (round == 3) break;
            while (battle.ActiveUnit != null) battle.EndActivation();
            battle.StartRound();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VolleyStaysOnTileWhenTargetMoves(bool replace)
    {
        var a = new BattleUnit("a", BattleSide.Player, new(0,0), 1, 70, 2, 8, 3, 1, false);
        var b = new BattleUnit("b", BattleSide.Player, new(1,1), 1, 70, 2, 6, 3, 1, false);
        var c = new BattleUnit("c", BattleSide.Enemy, new(2,0), 1, 70, 2, 5, 3, 1, false);
        var battle = new Battle(new BattleMap([new BattleTile(a.Position), new BattleTile(b.Position),
            new BattleTile(c.Position), new BattleTile(new HexCoord(0,2)), new BattleTile(new HexCoord(0,1))]), [a,b,c]);
        battle.StartRound();
        var tile = a.Position;
        battle.MarkVolley(tile);
        Assert.Equal(2, battle.VolleyArea(tile).Count());
        Assert.True(battle.Move("a", new(0,2)));
        battle.EndActivation();
        if (replace) Assert.True(battle.Move("b", tile));
        while (battle.ActiveUnit != null) battle.EndActivation();
        battle.StartRound();
        Assert.Equal(tile, battle.VolleyImpact);
        Assert.Equal(70, a.RemainingHitPoints);
        Assert.Equal(replace ? 20 : 70, b.RemainingHitPoints);
        Assert.Equal(replace ? "b" : null, battle.VolleyVictimId);
    }

    [Fact]
    public void VolleyHitsCenterAndAllSixNeighborsButSparesEdric()
    {
        var center = new HexCoord(0, 0);
        var cells = center.GetNeighbors().Prepend(center).ToArray();
        var troops = cells.Select((p,i) => new BattleUnit($"u{i}", BattleSide.Player, p, 1, 70, 2, 8, 3, 1, false)).ToArray();
        var enemy = new BattleUnit("e", BattleSide.Enemy, new(2,0), 1, 70, 2, 5, 3, 1, false);
        var map = new BattleMap(cells.Append(enemy.Position).Select(p => new BattleTile(p)));
        var battle = new Battle(map, [..troops, enemy]);
        battle.StartRound();
        battle.MarkVolley(center);
        Assert.Equal(7, battle.VolleyArea(center).Count());
        while (battle.ActiveUnit != null) battle.EndActivation();
        battle.StartRound();
        Assert.All(troops, u => Assert.Equal(20, u.RemainingHitPoints));
        Assert.Equal(70, enemy.RemainingHitPoints);
    }
}
