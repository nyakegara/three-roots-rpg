using System.Text.Json;
using Game.Core.Combat;
using Game.Core.Combat.Generation;
using Game.Core.Content;
using Game.Core.Geometry;

var root = Path.GetFullPath(args.ElementAtOrDefault(0) ?? ".");
if (args.ElementAtOrDefault(1) == "swap")
{
    var swapOptions = args.Skip(3).ToArray();
    var guardCostArgument = swapOptions.FirstOrDefault(option => option.StartsWith("guard-cost="));
    var budgetArgument = swapOptions.FirstOrDefault(option => option.StartsWith("budget="));
    var guardCost = guardCostArgument is not null && int.TryParse(guardCostArgument[11..], out var requestedGuardCost) ? requestedGuardCost : 0;
    var stackBudget = budgetArgument is not null && int.TryParse(budgetArgument[7..], out var requestedBudget) ? requestedBudget : 90;
    SwapStudy.Run(root, int.TryParse(args.ElementAtOrDefault(2), out var swapSamples) ? swapSamples : 40, guardCost, stackBudget);
    return;
}

var samples = int.TryParse(args.ElementAtOrDefault(1), out var requested) ? requested : 50;
var terrain = args.ElementAtOrDefault(2) == "generated" ? "generated" : "flat";
var disableConvert = args.Contains("no-convert");
var disableHeal = args.Contains("no-heal");
var floraCostArg = args.FirstOrDefault(arg => arg.StartsWith("flora-cost=", StringComparison.Ordinal));
var floraCostMultiplier = floraCostArg is null
    ? 1.0
    : double.Parse(floraCostArg[11..], System.Globalization.CultureInfo.InvariantCulture);
var loaded = UnitCatalog.Load(Path.Combine(root, "content/units/units.json"));
if (!loaded.Success)
    throw new Exception(string.Join("; ", loaded.Errors.Select(error => error.Message)));
if (args.ElementAtOrDefault(1) == "finale")
{
    FinaleStudy.Run(root, loaded.Catalog!);
    return;
}
var units = loaded.Catalog!.Units;
int Price(UnitDefinition unit) => args.Contains("grove") ? unit.Id switch
{
    "flora.sprout" => 20,
    "flora.thorn-guard" => 18,
    _ => unit.RecruitmentCost
} : unit.RecruitmentCost;
if (args.ElementAtOrDefault(1) == "volley")
{
    foreach (var id in new[] { "human.banner-knight", "human.inquisitor" })
    {
        var target = Create((loaded.Catalog.Get(id)!, 3), BattleSide.Enemy, new(5, 0), "T");
        foreach (var type in new[] { "human.longbow", "human.militia" })
        {
            var attacker = Create((loaded.Catalog.Get(type)!, 20), BattleSide.Player,
                new(type == "human.longbow" ? 0 : 4, 0), "A");
            var damage = BattleRules.GetAttackDamage(attacker, target);
            Console.WriteLine($"{type} vs {id}: {damage} damage, {damage / target.HitPointsPerCreature} kills");
        }
    }
    return;
}
if (args.ElementAtOrDefault(1) == "audit")
{
    Console.WriteLine("budget,seed,left,right,winner");
    foreach (var budget in new[] { 180, 360 })
    for (int seed = 0; seed < 4; seed++)
    {
        var map = new BattlefieldGenerator().Generate(seed * 23 + budget).Map;
        foreach (var a in units)
        foreach (var b in units)
        {
            if (a.Id == b.Id) continue;
            var battle = new Battle(map, [
                Create((a, budget / Price(a)), BattleSide.Player, new(0, 3), "L"),
                Create((b, budget / Price(b)), BattleSide.Enemy, new(9, 3), "R")
            ], new Random(seed));
            BattleSimulation.Run(battle, 35, 3000);
            Console.WriteLine($"{budget},{seed},{a.Id},{b.Id},{battle.Winner}");
        }
    }
    return;
}

if (args.ElementAtOrDefault(1) == "tiers")
{
    Console.WriteLine("faction,budget,seed,guard,healer,wins,draws");
    foreach (var faction in new[] { "flora", "human", "undead" })
    foreach (var budget in new[] { 300, 600 })
    for (int seed = 0; seed < 24; seed++)
    {
        var basic = units.Where(u => u.FactionId == faction).Take(2).OrderBy(u => u.IsRanged).ToArray();
        var map = new BattlefieldGenerator().Generate(seed * 23 + budget).Map;
        var variants = faction == "flora" ? new[] { (15,12), (17,12), (18,12), (17,14), (18,15), (20,12), (20,18), (18,24), (18,20) }
            : new[] { (basic[0].RecruitmentCost, basic[1].RecruitmentCost) };
        foreach (var (guard, healer) in variants)
        {
            var mixed = CreateArmy(faction, budget, new Random(seed), guard, healer);
            int wins = 0, draws = 0;
            foreach (var side in new[] { BattleSide.Player, BattleSide.Enemy })
            {
                var opposite = side == BattleSide.Player ? BattleSide.Enemy : BattleSide.Player;
                HexCoord Pos(BattleSide team, int row) => new((team == BattleSide.Player ? 2 : 9) - row / 2, row);
                int ranged = budget / 2 / healer;
                var army = mixed.Select((t,i) => Create(t, opposite, Pos(opposite, i+1), $"M{i}")).ToList();
                army.Add(Create((basic[0], (budget - ranged * healer) / guard), side, Pos(side, 3), "A"));
                army.Add(Create((basic[1], ranged), side, Pos(side, 4), "B"));
                var battle = new Battle(map, army, new Random(seed));
                BattleSimulation.Run(battle, 35, 3000);
                if (battle.Winner == null) draws++;
                if (battle.Winner == side) wins++;
            }
            Console.WriteLine($"{faction},{budget},{seed},{guard},{healer},{wins},{draws}");
        }
    }
    return;
}

var pairings = new[]
{
    ("flora", "human"),
    ("flora", "undead"),
    ("human", "undead")
};
var budgets = new[]
{
    300,
    600,
    900
};
var results = new List<object>();
foreach (var (first, second) in pairings)
    foreach (var budget in budgets)
    {
        int firstWins = 0, secondWins = 0, draws = 0;
        long firstSurvivors = 0, secondSurvivors = 0;
        for (int seed = 0; seed < samples; seed++)
            for (int swap = 0; swap < 2; swap++)
            {
                // Stable across processes; String.GetHashCode is deliberately randomized by .NET.
                var rng = new Random(seed * 104729 + budget * 31 + first[0] * 7 + second[0]);
                var firstArmy = CreateArmy(first, budget, rng);
                var secondArmy = CreateArmy(second, budget, rng);
                var left = swap == 0 ? firstArmy : secondArmy;
                var right = swap == 0 ? secondArmy : firstArmy;
                var firstSide = swap == 0 ? BattleSide.Player : BattleSide.Enemy;
                var map = terrain == "generated"
                    ? new BattlefieldGenerator().Generate(seed * 23 + budget).Map
                    : new BattleMap(from q in Enumerable.Range(0, 9)
                                    from r in Enumerable.Range(0, 7)
                                    select new BattleTile(new HexCoord(q, r)));
                var troops = new List<BattleUnit>();
                for (int i = 0; i < 5; i++)
                {
                    var row = i + 1;
                    troops.Add(Create(left[i], BattleSide.Player, terrain == "generated" ? new(2 - row / 2, row) : new(1, row), $"L{i}"));
                    troops.Add(Create(right[i], BattleSide.Enemy, terrain == "generated" ? new(9 - row / 2, row) : new(7, row), $"R{i}"));
                }

                var battle = new Battle(map, troops, new Random(seed));
                BattleSimulation.Run(battle, 35, 3000);
                if (battle.Winner is null)
                    draws++;
                else if (battle.Winner == firstSide)
                    firstWins++;
                else
                    secondWins++;

                foreach (var troop in battle.Units.Where(t => t.IsAlive))
                {
                    if (troop.OriginalSide == firstSide)
                        firstSurvivors += troop.RemainingHitPoints;
                    else
                        secondSurvivors += troop.RemainingHitPoints;
                }
            }

        var total = 2 * samples;
        var entry = new
        {
            first,
            second,
            budget,
            samples = total,
            firstWins,
            secondWins,
            draws,
            firstWinRate = (double)firstWins / total,
            secondWinRate = (double)secondWins / total,
            averageRemainingHpFirst = (double)firstSurvivors / total,
            averageRemainingHpSecond = (double)secondSurvivors / total
        };
        results.Add(entry);
        Console.WriteLine(JsonSerializer.Serialize(entry));
    }

var suffix = (disableConvert ? "-no-convert" : "") + (disableHeal ? "-no-heal" : "");
if (floraCostMultiplier != 1)
    suffix += "-flora-cost-" + floraCostMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
var report = new
{
    generatedAt = DateTimeOffset.UtcNow,
    terrain, disableConvert, disableHeal, floraCostMultiplier,
    scenario = "5 stacks each, equal recruitment budget; reversed sides; AI vs AI; 35-round draw limit",
    samplesPerSide = samples,
    results
};
File.WriteAllText(Path.Combine(root, $"docs/balance-lab-{terrain}{suffix}.json"),
    JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

List<(UnitDefinition Type, int Count)> CreateArmy(string faction, int budget, Random rng, int melee = 0, int ranged = 0)
{
    var roster = units.Where(unit => unit.FactionId == faction).Take(5).ToArray();
    if (roster.Length != 5)
        throw new Exception($"Expected five {faction} troops");
    int Cost(int index) => melee > 0 && index < 2 ? (roster[index].IsRanged ? ranged : melee) :
        roster[index].FactionId == "flora" ? (int)Math.Ceiling(roster[index].RecruitmentCost * floraCostMultiplier) : roster[index].RecruitmentCost;
    var counts = Enumerable.Repeat(1, 5).ToArray();
    int spent = Enumerable.Range(0, 5).Sum(Cost);
    if (spent > budget)
        throw new Exception($"Budget {budget} cannot field all {faction} types");
    while (true)
    {
        var affordable = Enumerable.Range(0, 5).Where(i => spent + Cost(i) <= budget).ToArray();
        if (affordable.Length == 0)
            break;
        int pick = affordable[rng.Next(affordable.Length)];
        counts[pick]++;
        spent += Cost(pick);
    }

    return Enumerable.Range(0, 5).Select(i => (roster[i], counts[i])).ToList();
}

BattleUnit Create((UnitDefinition Type, int Count) stack, BattleSide side, HexCoord position, string id)
{
    var unit = stack.Type;
    var ability = disableConvert && unit.Ability == UnitAbility.ConvertOnHit || disableHeal && unit.Ability == UnitAbility.HealAlly ? UnitAbility.None : unit.Ability;
    return new BattleUnit(id, side, position, stack.Count, unit.HitPoints, unit.Damage, unit.Speed, unit.Movement, unit.Range, unit.IsRanged, ability: ability, unitTypeId: unit.Id);
}
