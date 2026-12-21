using System.Collections.ObjectModel;
using Game.Core.Campaigns;

namespace Game.Core.Characters;

/// <summary>Stacks stores totals by unit type. Formation tracks the five positions used on the battlefield.</summary>
public sealed class Army
{
    public const int MaximumStacks = 5;

    private readonly List<TroopStack> _stacks = [];
    private readonly ReadOnlyCollection<TroopStack> _stackView;

    public BattleFormation Formation { get; private set; } = new([]);
    public IReadOnlyList<TroopStack> Stacks => _stackView;

    public Army()
    {
        _stackView = _stacks.AsReadOnly();
    }

    internal bool CanAdd(string unitTypeId, int count)
    {
        if (count <= 0)
        {
            return false;
        }

        var existing = FindStack(unitTypeId);
        return existing is null ? !Formation.Full : (long)existing.Count + count <= int.MaxValue;
    }

    internal bool TryAdd(string unitTypeId, int count)
    {
        if (!CanAdd(unitTypeId, count))
        {
            return false;
        }

        Formation.Add(unitTypeId, count);
        var existing = FindStack(unitTypeId);
        if (existing is not null)
        {
            return existing.TryAdd(count);
        }

        _stacks.Add(new TroopStack(unitTypeId, count));
        return true;
    }

    internal bool TryReplace(IEnumerable<TroopStack> stacks)
    {
        var replacement = stacks.ToArray();
        if (replacement.Length > MaximumStacks || replacement.Any(stack => stack is null ||
            string.IsNullOrWhiteSpace(stack.UnitTypeId) || stack.Count <= 0) ||
            replacement.Select(stack => stack.UnitTypeId).Distinct(StringComparer.Ordinal).Count() != replacement.Length)
            return false;

        var copies = replacement.Select(stack => new TroopStack(stack.UnitTypeId, stack.Count)).ToArray();
        _stacks.Clear();
        _stacks.AddRange(copies);
        Formation = new(copies.Select(s => new EncounterTroop(s.UnitTypeId, s.Count)));
        return true;
    }

    internal bool CanAdd(IEnumerable<Game.Core.Campaigns.EncounterTroop> troops)
    {
        ArgumentNullException.ThrowIfNull(troops);
        var counts = _stacks.ToDictionary(stack => stack.UnitTypeId, stack => (long)stack.Count,
            StringComparer.Ordinal);
        foreach (var troop in troops)
        {
            if (troop is null || troop.Count <= 0) return false;
            var total = counts.GetValueOrDefault(troop.UnitTypeId) + troop.Count;
            if (total > int.MaxValue) return false;
            counts[troop.UnitTypeId] = total;
        }
        return counts.Count - _stacks.Count + Formation.Slots.Count <= MaximumStacks;
    }

    internal bool TryAdd(IEnumerable<Game.Core.Campaigns.EncounterTroop> troops)
    {
        var additions = troops?.ToArray() ?? throw new ArgumentNullException(nameof(troops));
        if (!CanAdd(additions)) return false;
        foreach (var troop in additions)
            if (!TryAdd(troop.UnitTypeId, troop.Count)) return false;
        return true;
    }

    private TroopStack? FindStack(string unitTypeId) =>
        _stacks.FirstOrDefault(stack => string.Equals(stack.UnitTypeId, unitTypeId, StringComparison.Ordinal));
}
