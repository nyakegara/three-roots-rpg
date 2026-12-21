using Game.Core.Characters;

namespace Game.Core.Campaigns;

/// <summary>Five deployment positions. Army owns troop totals, this class only redistributes them.</summary>
public sealed class BattleFormation
{
    private readonly EncounterTroop?[] _positions = new EncounterTroop?[Army.MaximumStacks];
    public IReadOnlyList<EncounterTroop?> Positions { get; }
    public IReadOnlyList<EncounterTroop> Slots => _positions.OfType<EncounterTroop>().ToArray();
    public bool IsManual { get; private set; }
    public bool Full => !_positions.Contains(null);

    public BattleFormation(IEnumerable<EncounterTroop> army)
    {
        Positions = Array.AsReadOnly(_positions);
        int i = 0;
        foreach (var stack in army) _positions[i++] = stack;
    }

    public bool Transfer(int from, int to, int? quantity = null)
    {
        if ((uint)from >= _positions.Length || (uint)to >= _positions.Length ||
            from == to || _positions[from] is not { } source) return false;
        var target = _positions[to];
        if (target is not null && source.UnitTypeId != target.UnitTypeId)
        {
            if (quantity.HasValue) return false;
            IsManual = true;
            (_positions[from], _positions[to]) = (target, source);
            return true;
        }

        int amount = quantity ?? source.Count;
        if (amount <= 0 || amount > source.Count || (target?.Count ?? 0) > int.MaxValue - amount)
            return false;
        IsManual = true;
        _positions[to] = new(source.UnitTypeId, (target?.Count ?? 0) + amount);
        _positions[from] = amount == source.Count ? null : new(source.UnitTypeId, source.Count - amount);
        return true;
    }

    public bool Split(int index, int count) =>
        (uint)index < _positions.Length && _positions[index] is { } source && count < source.Count &&
        Transfer(index, Array.IndexOf(_positions, null), count);

    public bool Merge(int index) =>
        (uint)index < _positions.Length && _positions[index] is { } source &&
        Transfer(index, Array.FindIndex(_positions, slot => !ReferenceEquals(slot, source) &&
            slot?.UnitTypeId == source.UnitTypeId));

    public IReadOnlyList<EncounterTroop> PreviewWith(IReadOnlyList<EncounterTroop> additions)
    {
        if (additions.Count == 0) return Slots;
        var copy = new BattleFormation([]);
        Array.Copy(_positions, copy._positions, _positions.Length);
        foreach (var troop in additions) copy.Add(troop.UnitTypeId, troop.Count);
        return copy.Slots;
    }

    internal void Add(string id, int count)
    {
        int i = Array.FindIndex(_positions, x => x?.UnitTypeId == id);
        if (i < 0) i = Array.IndexOf(_positions, null);
        _positions[i] = new(id, checked((_positions[i]?.Count ?? 0) + count));
    }

    internal void Remove(string id, int count)
    {
        for (int i = _positions.Length - 1; i >= 0 && count > 0; i--)
        {
            if (_positions[i] is not { } slot || slot.UnitTypeId != id) continue;
            int removed = Math.Min(slot.Count, count);
            _positions[i] = removed == slot.Count ? null : new(id, slot.Count - removed);
            count -= removed;
        }
    }

    internal bool Restore(IReadOnlyList<EncounterTroop?> positions, IReadOnlyList<TroopStack> totals)
    {
        if (positions.Count != Army.MaximumStacks ||
            positions.OfType<EncounterTroop>().Any(slot => !totals.Any(t => t.UnitTypeId == slot.UnitTypeId)) ||
            totals.Any(t => positions.Where(slot => slot?.UnitTypeId == t.UnitTypeId)
                .Sum(slot => (long)slot!.Count) != t.Count)) return false;
        IsManual = true;
        for (int i = 0; i < _positions.Length; i++) _positions[i] = positions[i];
        return true;
    }
}
