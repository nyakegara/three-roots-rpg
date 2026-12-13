using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Combat.Pathfinding;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.Geometry;
using Game.Core.World;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignRouteSimulationTests
{
    [Theory]
    [InlineData("stand-with-living")]
    [InlineData("raise-watch")]
    public void TacticalPlayerWinsMandatoryBattlesWithRecruitmentAndCarriedArmy(string routeChoice)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var economy = new EconomyRules();
        var battleHistory = new List<string>();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);

        Win("silent-ford");
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.CanAccessRecruitmentSite("human-order-recruitment"));
        if (routeChoice == "stand-with-living")
        {
            Recruit("citadel-recruitment", "human.longbow", 6);
            Recruit("human-order-recruitment", "human.banner-knight", 1);
            Recruit("citadel-recruitment", "human.militia", 3);
            Win("flooded-road");
            Recruit("citadel-recruitment", "human.militia", 2);
            Win("evacuation-road");
            Assert.DoesNotContain("supply-cache", campaign.CompletedEncounterIds);
            Assert.DoesNotContain("empty-hamlet", campaign.CompletedEncounterIds);
            Assert.DoesNotContain(campaign.CompletedQuestIds, id => id is "refugee-roll" or "boat-manifest" or "sluice-register");
            Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);

            Recruit("human-order-recruitment", "human.order-hunter", 1);
            Recruit("citadel-recruitment", "human.militia", 5);
            Recruit("citadel-recruitment", "human.longbow", 1);
            Win("western-raiders");
            Recruit("human-order-recruitment", "human.banner-knight", 1);
            Assert.False(campaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
            Win("necropolis-approach");
            Assert.True(campaign.CanAccessEncounter("western-necropolis"));
            Assert.True(campaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
            Recruit("western-inquisitor-recruitment", "human.inquisitor", 1);
            Win("western-necropolis");
        }
        else
        {
            Recruit("human-order-recruitment", "human.order-hunter", 3);
            Recruit("citadel-recruitment", "human.longbow", 3);
            Win("flooded-road");
            Recruit("citadel-recruitment", "human.longbow", 1);
            Recruit("citadel-recruitment", "human.militia", 1);
            Win("evacuation-road");
            Assert.DoesNotContain("supply-cache", campaign.CompletedEncounterIds);
            Assert.DoesNotContain("empty-hamlet", campaign.CompletedEncounterIds);
            Assert.DoesNotContain(campaign.CompletedQuestIds, id => id is "refugee-roll" or "boat-manifest" or "sluice-register");
            Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);

            Assert.False(campaign.CanAccessEncounter("citadel-archive"));
            Assert.True(campaign.ApplyChoice("dam-approach", "mark-crossing").Success);
            var nachzehrerSite = campaign.RecruitmentSites.Single(site => site.Id == "undead-nachzehrer-recruitment");
            Assert.True(campaign.CanAccessRecruitmentSite(nachzehrerSite.Id));
            Recruit("undead-nachzehrer-recruitment", "undead.nachzehrer", 1);
            Recruit("dam-recruitment", "undead.utburd", 1);
            Win("dam-guard");
            Assert.False(campaign.CanAccessEncounter("citadel-archive"),
                "Crossing the dam opens the path but the archive remains gated by the eastern watch.");
            Recruit("dam-recruitment", "undead.utburd", 1);
            Assert.False(campaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
            Win("eastern-watch");
            Assert.True(campaign.CanAccessEncounter("citadel-archive"));
            Assert.True(campaign.CanAccessRecruitmentSite("dam-asura-recruitment"));
            Recruit("dam-asura-recruitment", "undead.asura-preta", 1);
            Win("citadel-archive");
        }

        Assert.True(campaign.IsVictory);
        Assert.False(campaign.IsDefeated);
        Assert.Equal(routeChoice == "stand-with-living" ? "human" : "undead", campaign.Hero.FactionId);
        Assert.DoesNotContain(campaign.CompletedQuestIds, id => id is "refugee-roll" or "boat-manifest" or "sluice-register");

        void Recruit(string siteId, string unitId, int count)
        {
            Assert.True(campaign.CanAccessRecruitmentSite(siteId), $"{siteId} should be open at this stage.");
            var site = campaign.RecruitmentSites.Single(candidate => candidate.Id == siteId);
            var purchase = economy.TryRecruit(campaign.Hero, site, unitId, count);
            Assert.True(purchase.Success,
                $"Could not recruit {count} {unitId} at {siteId}: {purchase.Message} (gold={campaign.Hero.Gold}).");
        }

        void Win(string encounterId)
        {
            Assert.True(campaign.CanAccessEncounter(encounterId), $"{encounterId} should be open at this stage.");
            var point = definition.Map.PointsOfInterest.Single(candidate => candidate.Id == encounterId);
            var startingArmy = campaign.Hero.Army.Stacks.Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count))
                .ToArray();
            var start = campaign.TryStartEncounter(point, point.Coordinate, units);
            Assert.True(start.Success, start.Message);
            var session = Assert.IsType<CampaignBattle>(start.Session);
            var actualStartingArmy = session.Battle.Units.Where(unit => unit.Side == BattleSide.Player)
                .GroupBy(unit => unit.UnitTypeId, StringComparer.Ordinal)
                .Select(group => (UnitId: group.Key, Count: group.Sum(unit => unit.Count)))
                .OrderBy(stack => stack.UnitId, StringComparer.Ordinal).ToArray();
            var currentArmy = campaign.Hero.Army.Stacks.Select(stack => (UnitId: stack.UnitTypeId, stack.Count))
                .OrderBy(stack => stack.UnitId, StringComparer.Ordinal).ToArray();
            Assert.Equal(actualStartingArmy, currentArmy);
            if (start.Message.Contains("Emergency supplies", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var oldStack in startingArmy)
                    Assert.Contains(actualStartingArmy, stack => stack.UnitId == oldStack.UnitTypeId &&
                        stack.Count >= oldStack.Count);
            }
            else Assert.Equal(startingArmy.OrderBy(stack => stack.UnitTypeId, StringComparer.Ordinal)
                .Select(stack => (UnitId: stack.UnitTypeId, stack.Count)), actualStartingArmy);
            SimulateBattle(session.Battle, BattleSide.Player);
            var survivingPlayers = session.Battle.GetOutcome().SurvivingPlayerStacks;
            var survivingEnemies = session.Battle.Units
                .Where(unit => unit.IsAlive && unit.OriginalSide == BattleSide.Enemy)
                .GroupBy(unit => unit.UnitTypeId, StringComparer.Ordinal)
                .Select(group => $"{group.Key}:{group.Sum(unit => unit.Count)}");
            battleHistory.Add($"{encounterId}: survivors=" + string.Join(", ", survivingPlayers.Select(stack =>
                $"{stack.UnitTypeId}:{stack.Count}")));
            Assert.True(session.Battle.Winner == BattleSide.Player,
                $"{encounterId} defeated the carried party. Gold={campaign.Hero.Gold}; " +
                $"player={string.Join(", ", actualStartingArmy.Select(stack => $"{stack.UnitId}:{stack.Count}"))}; " +
                $"survivors={string.Join(", ", survivingPlayers.Select(stack => $"{stack.UnitTypeId}:{stack.Count}"))}; " +
                $"route={string.Join(" | ", battleHistory)}; " +
                $"enemy survivors={string.Join(", ", survivingEnemies)}.");
            var resolved = campaign.ResolveEncounter(session);
            Assert.True(resolved.Success, resolved.Message);
            Assert.True(resolved.Victory);
            Assert.Contains(encounterId, campaign.CompletedEncounterIds);
        }
    }

    private static (CampaignDefinition Definition, UnitCatalog Units) LoadHumanCampaign()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "content");
        var units = UnitCatalog.Load(Path.Combine(root, "units", "units.json"));
        Assert.True(units.Success, string.Join("; ", units.Errors));
        var campaign = new CampaignLoader(units.Catalog!).Load(Path.Combine(root, "campaigns", "human-01.json"));
        Assert.True(campaign.Success, string.Join("; ", campaign.Errors));
        return (campaign.Definition!, units.Catalog!);
    }

    private static void SimulateBattle(Battle battle, BattleSide controlledSide)
    {
        var ai = new BattleAi();
        battle.StartRound();
        for (var step = 0; step < 10000 && !battle.IsFinished; step++)
        {
            if (battle.ActiveUnit is not { } active)
            {
                battle.StartRound();
                continue;
            }
            var action = active.Side == controlledSide
                ? ChooseTacticalAction(battle, active, ai)
                : ai.ChooseAction(battle, active.Id);
            var applied = action.Type switch
            {
                BattleActionType.Move => battle.Move(active.Id, action.Destination!.Value),
                BattleActionType.Attack => battle.Attack(active.Id, action.TargetId!),
                BattleActionType.Heal => battle.TryHeal(active.Id, action.TargetId!),
                _ => EndActivation()
            };
            Assert.True(applied, $"AI action {action.Type} was rejected for {active.Id}.");

            bool EndActivation()
            {
                battle.EndActivation();
                return true;
            }
        }
        Assert.True(battle.IsFinished, "The battle did not finish within 10,000 AI actions.");
    }

    private static BattleAction ChooseTacticalAction(Battle battle, BattleUnit active, BattleAi movementAi)
    {
        // Model a capable player with focused attacks and firing-lane repositioning;
        // the opposing faction keeps the production BattleAi for a conservative baseline.
        if (active.Ability == UnitAbility.HealAlly)
        {
            var heal = movementAi.ChooseAction(battle, active.Id);
            if (heal.Type == BattleActionType.Heal) return heal;
        }

        if (active.IsRanged && !battle.HasMoved(active.Id) &&
            TryImproveRangedPosition(battle, active) is { } rangedMove)
            return rangedMove;

        if (!battle.HasAttacked(active.Id))
        {
            var target = battle.GetEnemies(active.Side)
                .Where(enemy => BattleRules.CanAttack(active, enemy, battle.Map))
                .Select(enemy =>
                {
                    var damage = BattleRules.GetAttackDamage(active, enemy);
                    var appliedDamage = Math.Min(damage, enemy.RemainingHitPoints);
                    var priority = ThreatPriority(enemy.UnitTypeId);
                    var progress = (double)appliedDamage / enemy.RemainingHitPoints;
                    return (Enemy: enemy, Score: priority * progress + (damage >= enemy.RemainingHitPoints
                        ? priority * 1.5 : 0));
                })
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.Enemy.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (target.Enemy is not null) return BattleAction.Attack(target.Enemy.Id);
        }

        return movementAi.ChooseAction(battle, active.Id);
    }

    private static BattleAction? TryImproveRangedPosition(Battle battle, BattleUnit active)
    {
        var enemies = battle.GetEnemies(active.Side);
        if (enemies.Count == 0) return null;

        var occupied = battle.Units.Where(unit => unit.IsAlive && unit.Id != active.Id)
            .Select(unit => unit.Position).ToHashSet();
        var pathfinder = new AStarPathfinder();
        var positions = battle.Map.Tiles
            .Where(tile => tile.IsPassable && !occupied.Contains(tile.Coordinate))
            .Select(tile => (Tile: tile, Path: pathfinder.FindPath(battle.Map, active.Position, tile.Coordinate, occupied)))
            .Where(candidate => candidate.Path.IsReachable && candidate.Path.Cost <= active.Movement)
            .Select(candidate => (candidate.Tile, candidate.Path,
                Score: RangedPositionScore(active, candidate.Tile.Coordinate, candidate.Tile.Height, enemies, battle.Map)))
            .Where(candidate => candidate.Score > 0)
            .OrderByDescending(candidate => candidate.Score - candidate.Path.Cost * 0.25)
            .ThenBy(candidate => candidate.Path.Cost)
            .ThenByDescending(candidate => candidate.Tile.Height)
            .ThenBy(candidate => candidate.Tile.Coordinate.Q)
            .ThenBy(candidate => candidate.Tile.Coordinate.R)
            .FirstOrDefault();

        if (positions.Tile is null || positions.Tile.Coordinate == active.Position) return null;
        var currentTile = battle.Map.GetTile(active.Position)!;
        var currentScore = RangedPositionScore(active, active.Position, currentTile.Height, enemies, battle.Map);
        if (positions.Score - positions.Path.Cost * 0.25 <= currentScore + 0.5) return null;
        return BattleAction.MoveTo(positions.Path.Coordinates[^1]);
    }

    private static double RangedPositionScore(BattleUnit shooter, HexCoord position, int height,
        IReadOnlyList<BattleUnit> enemies, BattleMap map)
    {
        var visibleTargets = enemies
            .Where(enemy =>
            {
                var distance = position.DistanceTo(enemy.Position);
                return distance > 0 && distance <= shooter.Range + (height > enemy.Height ? 2 : 0) &&
                       BattleRules.HasLineOfSight(position, height, enemy.Position, enemy.Height, map);
            })
            .Select(enemy => ThreatPriority(enemy.UnitTypeId) + (height > enemy.Height ? 1 : 0))
            .ToArray();
        if (visibleTargets.Length == 0) return 0;

        var nearestEnemy = enemies.Min(enemy => position.DistanceTo(enemy.Position));
        return visibleTargets.Max() + Math.Min(nearestEnemy, 5) * 0.15;
    }

    private static int ThreatPriority(string unitTypeId) => unitTypeId switch
    {
        "undead.asura-preta" or "human.inquisitor" or "undead.nachzehrer" => 30,
        "undead.silat" or "human.longbow" or "human.order-hunter" => 22,
        "undead.vetala" or "human.banner-knight" => 15,
        "undead.utburd" => 12,
        _ => 10
    };
}
