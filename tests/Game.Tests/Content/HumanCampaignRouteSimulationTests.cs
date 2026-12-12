using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Content;
using Game.Core.Economy;
using Game.Core.World;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignRouteSimulationTests
{
    [Theory]
    [InlineData("stand-with-living")]
    [InlineData("raise-watch")]
    public void FullRouteWinsMandatoryBattlesWithRecruitmentAndCarriedArmy(string routeChoice)
    {
        var (definition, units) = LoadHumanCampaign();
        var campaign = definition.CreateGameState();
        var economy = new EconomyRules();
        Assert.True(campaign.ApplyChoice("citadel-briefing", "begin").Success);

        Win("silent-ford");
        Assert.True(campaign.ApplyChoice("bell-house", "take-testimony").Success);
        Assert.True(campaign.CanAccessRecruitmentSite("human-order-recruitment"));
        if (routeChoice == "stand-with-living")
        {
            Recruit("citadel-recruitment", "human.longbow", 7);
            Recruit("human-order-recruitment", "human.banner-knight", 1);
            Recruit("citadel-recruitment", "human.militia", 3);
            Win("flooded-road");
            Recruit("citadel-recruitment", "human.militia", 2);
            Win("evacuation-road");
            Assert.DoesNotContain("supply-cache", campaign.CompletedEncounterIds);
            Assert.DoesNotContain("empty-hamlet", campaign.CompletedEncounterIds);
            Assert.DoesNotContain(campaign.CompletedQuestIds, id => id is "refugee-roll" or "boat-manifest" or "sluice-register");
            Assert.True(campaign.ApplyChoice("old-customs", routeChoice).Success);

            Recruit("human-order-recruitment", "human.banner-knight", 1);
            Win("western-raiders");
            Recruit("citadel-recruitment", "human.militia", 2);
            Assert.False(campaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
            Win("necropolis-approach");
            Assert.True(campaign.CanAccessEncounter("western-necropolis"));
            Assert.True(campaign.CanAccessRecruitmentSite("western-inquisitor-recruitment"));
            Recruit("western-inquisitor-recruitment", "human.inquisitor", 1);
            Recruit("citadel-recruitment", "human.militia", 1);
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
            SimulateBattle(session.Battle);
            var survivingPlayers = session.Battle.GetOutcome().SurvivingPlayerStacks;
            var survivingEnemies = session.Battle.Units
                .Where(unit => unit.IsAlive && unit.OriginalSide == BattleSide.Enemy)
                .GroupBy(unit => unit.UnitTypeId, StringComparer.Ordinal)
                .Select(group => $"{group.Key}:{group.Sum(unit => unit.Count)}");
            Assert.True(session.Battle.Winner == BattleSide.Player,
                $"{encounterId} defeated the carried party. Gold={campaign.Hero.Gold}; " +
                $"player={string.Join(", ", actualStartingArmy.Select(stack => $"{stack.UnitId}:{stack.Count}"))}; " +
                $"survivors={string.Join(", ", survivingPlayers.Select(stack => $"{stack.UnitTypeId}:{stack.Count}"))}; " +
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

    private static void SimulateBattle(Battle battle)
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
            var action = ai.ChooseAction(battle, active.Id);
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
}
