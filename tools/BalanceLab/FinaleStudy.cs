using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Content;
using Game.Core.Persistence;

internal static class FinaleStudy
{
    public static void Run(string root, UnitCatalog units)
    {
        var definition = new CampaignLoader(units).Load(Path.Combine(root, "content/campaigns/undead-01.json")).Definition!;
        var grove = definition.Map.PointsOfInterest.Single(p => p.Id == "last-grove");
        var crossing = definition.Map.PointsOfInterest.Single(p => p.Id == "final-resolution");
        string[] ids = ["undead.utburd", "undead.silat", "undead.vetala", "undead.nachzehrer", "undead.asura-preta"];
        var prices = ids.Select(id => units.Get(id)!.RecruitmentCost).ToArray();
        SavedQuestChoice[] choices = [new("arrival", "begin"), new("name-garden", "share-copy"),
            new("root-vault", "divert-roots"), new("fugitives", "demand-guard"), new("last-refrain", "lay-to-rest")];
        var template = definition.CreateGameState().CreateSave("undead-01", definition.Map.Id, grove.Coordinate) with
        {
            CompletedEncounterIds = ["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs",
                "flowering-walls", "bell-tower-watch", "west-wall"],
            CompletedBattleCount = 7, SelectedChoices = choices,
            CompletedQuestIds = choices.Select(c => c.QuestId).ToArray(), Formation = null
        };
        Console.WriteLine("budget,army,afterGrove,afterCrossing");
        foreach (var budget in new[] { 900, 1200, 1500, 1800, 2100 })
        for (int seed = 0; seed < 24; seed++)
        {
            var random = new Random(seed);
            int[] counts = [1,1,1,1,1];
            int rest = budget - prices.Sum();
            while (rest >= prices.Min())
            {
                var picks = Enumerable.Range(0, 5).Where(i => prices[i] <= rest).ToArray();
                var i = picks[random.Next(picks.Length)];
                counts[i]++;
                rest -= prices[i];
            }
            var game = definition.CreateGameState();
            var save = template with { Army = ids.Select((id,i) => new SavedTroopStack(id, counts[i])).ToArray() };
            if (!game.TryRestoreSave(save, "undead-01", "undead", definition.Map, units, out var error))
                throw new Exception(error);
            int Fight(Game.Core.World.WorldPointOfInterest point)
            {
                var session = game.TryStartEncounter(point, point.Coordinate, units).Session!;
                var ai = new BattleAi();
                var battle = session.Battle;
                for (int i = 0; i < 3000 && !battle.IsFinished; i++)
                {
                    if (battle.ActiveUnit is null) { battle.StartRound(); continue; }
                    if (battle.ActiveUnit.Side == BattleSide.Player && !session.MorwenAbilityUsed)
                    {
                        var best = session.GetMorwenRaiseOptions().MaxBy(o => units.Get(o.UnitTypeId)!.RecruitmentCost * o.Count);
                        if (best != null && (battle.Round >= 3 || best.Count * units.Get(best.UnitTypeId)!.RecruitmentCost >= 80))
                            session.TryUseMorwenAbility(best.UnitTypeId, best.BattleUnitId);
                    }
                    ai.Step(battle);
                }
                if (!battle.IsFinished) throw new Exception("Unresolved battle");
                game.ResolveEncounter(session);
                return battle.Winner == BattleSide.Player
                    ? game.Hero.Army.Stacks.Sum(t => t.Count * units.Get(t.UnitTypeId)!.RecruitmentCost) : 0;
            }
            var first = Fight(grove);
            int second = 0;
            if (first > 0)
            {
                if (!game.ApplyChoice("final-resolution", "execute").Success) throw new Exception("Execution unavailable");
                second = Fight(crossing);
            }
            Console.WriteLine($"{budget},{string.Join("-", counts)},{first},{second}");
        }
    }
}
