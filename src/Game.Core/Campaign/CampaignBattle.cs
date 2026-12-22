using Game.Core.Combat;
using Game.Core.Combat.Generation;
using Game.Core.Geometry;

namespace Game.Core.Campaigns;

/// <summary>A tactical battle owned by the campaign that started it.</summary>
public sealed class CampaignBattle
{
    private bool _morwenAbilityUsed;
    private IReadOnlyList<HexCoord> _lastLiaraMarkedCells = [];

    public CampaignEncounter Encounter { get; }
    public GeneratedBattlefield Field { get; }
    public Battle Battle { get; }
    public bool IsNight => Owner.IsNight;
    public string HeroId => Owner.Hero.Id;
    public string PlayerFactionId => Owner.Hero.FactionId ?? "flora";
    internal Campaign Owner { get; }
    internal IReadOnlyList<EncounterTroop> StartingArmy { get; }
    internal IReadOnlyDictionary<string, int> EnemyUnitCosts { get; }
    public bool HasMorwenAbility => Owner.Hero.Id == "morven" && Owner.Hero.FactionId == "undead";
    public bool MorwenAbilityUsed => _morwenAbilityUsed;
    public IReadOnlyList<HexCoord> LastLiaraMarkedCells => _lastLiaraMarkedCells;

    internal CampaignBattle(Campaign owner, CampaignEncounter encounter, GeneratedBattlefield field,
        Battle battle, IReadOnlyList<EncounterTroop> startingArmy,
        IReadOnlyDictionary<string, int>? enemyUnitCosts = null)
    {
        Owner = owner;
        Encounter = encounter;
        Field = field;
        Battle = battle;
        StartingArmy = startingArmy;
        EnemyUnitCosts = new Dictionary<string, int>(enemyUnitCosts ?? new Dictionary<string, int>(),
            StringComparer.Ordinal);
        if (Owner.Hero.Id == "morven" && encounter.Id is ("last-grove" or "edric-stand"))
            Battle.RoundStarted += OnRoundStarted;
    }

    public IReadOnlyList<MorwenRaiseOption> GetMorwenRaiseOptions()
    {
        if (!HasMorwenAbility || _morwenAbilityUsed || Battle.IsFinished ||
            Battle.ActiveUnit?.Side != BattleSide.Player) return [];
        var options = new List<MorwenRaiseOption>();
        foreach (var unit in Battle.Units)
        {
            if (unit.OriginalSide != BattleSide.Player || unit.Side != BattleSide.Player || !unit.IsAlive) continue;
            var lost = Math.Max(0, unit.OriginalCountAtBattleStart - unit.PermanentCount);
            var limit = unit.UnitTypeId switch
            {
                "undead.utburd" or "undead.silat" => 6,
                "undead.vetala" or "undead.nachzehrer" => 2,
                "undead.asura-preta" => 1,
                _ => 0
            };
            var count = Math.Min((lost + 1) / 2, limit);
            if (count > 0) options.Add(new MorwenRaiseOption(unit.UnitTypeId, unit.Id, count));
        }
        return Array.AsReadOnly(options.ToArray());
    }

    public CampaignAbilityResult TryUseMorwenAbility(string unitTypeId, string? battleUnitId = null)
    {
        if (!HasMorwenAbility) return new(false, "Морвен не может применить эту способность.");
        if (_morwenAbilityUsed) return new(false, "Морвен уже подняла павших в этом бою.");
        if (Battle.ActiveUnit?.Side != BattleSide.Player)
            return new(false, "Морвен может поднять павших только во время своего хода.");
        var option = GetMorwenRaiseOptions().FirstOrDefault(candidate => candidate.UnitTypeId == unitTypeId &&
            (battleUnitId is null || candidate.BattleUnitId == battleUnitId));
        if (option is null) return new(false, "В этом отряде нет павших, которых можно поднять.");
        if (!Battle.TryRestoreTemporaryTroops(option.BattleUnitId, option.Count))
            return new(false, "Не удалось вернуть бойцов в отряд.");
        _morwenAbilityUsed = true;
        return new(true, $"Морвен подняла {option.Count} бойц. {unitTypeId}.", option.Count);
    }

    private void OnRoundStarted(Battle battle)
    {
        if (Encounter.Id == "edric-stand")
        {
            if (battle.Round % 2 == 1)
            {
                var threat = battle.Units.Where(u => u.IsAlive && u.Side == BattleSide.Player &&
                        u.OriginalSide == BattleSide.Player)
                    .OrderByDescending(u => u.TotalDamage).ThenBy(u => u.Id, StringComparer.Ordinal).FirstOrDefault();
                if (threat != null) battle.MarkVolley(threat.Position);
            }
            return;
        }

        var troops = battle.Units.Where(u => u.IsAlive && u.Side == BattleSide.Player).ToArray();
        var target = troops.OrderByDescending(u => troops.Count(t => t.Position.DistanceTo(u.Position) <= 1))
            .ThenByDescending(u => u.Count).ThenBy(u => u.Id, StringComparer.Ordinal).FirstOrDefault();
        if (target is null) return;
        var cells = new[] { target.Position }.Concat(target.Position.GetNeighbors())
            .Where(c => battle.Map.GetTile(c) != null).ToArray();
        battle.MarkRoots(cells);
        _lastLiaraMarkedCells = Array.AsReadOnly(cells);
    }
}

public sealed record MorwenRaiseOption(string UnitTypeId, string BattleUnitId, int Count);

public sealed record CampaignAbilityResult(bool Success, string Message, int RaisedCount = 0);
