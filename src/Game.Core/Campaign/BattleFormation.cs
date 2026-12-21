using Game.Core.Characters;

namespace Game.Core.Campaigns;

/// <summary>Temporary deployment. Permanent survivors regroup by type in Battle.GetOutcome.</summary>
public sealed class BattleFormation
{
    private readonly List<EncounterTroop> _slots;
    public IReadOnlyList<EncounterTroop> Slots { get; }

    public BattleFormation(IEnumerable<EncounterTroop> army)
    {
        _slots = army.ToList();
        Slots = _slots.AsReadOnly();
    }

    public bool Split(int index, int count)
    {
        if (index < 0 || index >= _slots.Count || _slots.Count >= Army.MaximumStacks) return false;
        var source = _slots[index];
        if (count < 1 || count >= source.Count) return false;
        _slots[index] = new(source.UnitTypeId, source.Count - count);
        _slots.Add(new(source.UnitTypeId, count));
        return true;
    }

    public bool Merge(int index)
    {
        if (index < 0 || index >= _slots.Count) return false;
        var source = _slots[index];
        var other = _slots.FindIndex(slot => !ReferenceEquals(slot, source) && slot.UnitTypeId == source.UnitTypeId);
        if (other < 0) return false;
        _slots[other] = new(source.UnitTypeId, checked(source.Count + _slots[other].Count));
        _slots.RemoveAt(index);
        return true;
    }

    internal bool Matches(IReadOnlyList<EncounterTroop> army) =>
        _slots.Count <= Army.MaximumStacks &&
        _slots.All(slot => army.Any(t => t.UnitTypeId == slot.UnitTypeId)) &&
        army.All(t => _slots.Where(slot => slot.UnitTypeId == t.UnitTypeId)
            .Sum(slot => (long)slot.Count) == t.Count);
}
