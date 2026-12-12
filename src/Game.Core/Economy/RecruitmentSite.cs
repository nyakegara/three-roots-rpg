using System.Collections.ObjectModel;

namespace Game.Core.Economy;

/// <summary>A recruitment location with finite supplies of its listed unit types.</summary>
public sealed class RecruitmentSite
{
    private readonly Dictionary<string, RecruitmentOffer> _offers;
    private readonly ReadOnlyCollection<RecruitmentOffer> _offerView;

    public int BattlesUntilRestock { get; private set; }

    internal void RecordPurchase() => BattlesUntilRestock = 3;

    internal void CompleteBattle()
    {
        if (BattlesUntilRestock == 0 || --BattlesUntilRestock != 0) return;
        foreach (var offer in _offers.Values) offer.RestoreStock(offer.StartingStock);
    }

    internal void RestoreRestockTimer(int remaining) => BattlesUntilRestock = remaining;

    public string Id { get; }
    public string? FactionId { get; }
    public bool AllowForeignUnits { get; }
    public int IntroducedInContentVersion { get; }
    public IReadOnlyList<RecruitmentOffer> Offers => _offerView;

    public RecruitmentSite(string id, IEnumerable<RecruitmentOffer> offers, string? factionId = null,
        bool allowForeignUnits = false, int introducedInContentVersion = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(offers);
        if (introducedInContentVersion < 0)
            throw new ArgumentOutOfRangeException(nameof(introducedInContentVersion));
        Id = id;
        FactionId = string.IsNullOrWhiteSpace(factionId) ? null : factionId;
        AllowForeignUnits = allowForeignUnits;
        IntroducedInContentVersion = introducedInContentVersion;
        _offers = new Dictionary<string, RecruitmentOffer>(StringComparer.Ordinal);
        foreach (var offer in offers)
        {
            ArgumentNullException.ThrowIfNull(offer);
            if (!_offers.TryAdd(offer.UnitTypeId, offer))
            {
                throw new ArgumentException($"Recruitment site contains duplicate unit type '{offer.UnitTypeId}'.", nameof(offers));
            }
        }

        _offerView = Array.AsReadOnly(_offers.Values.ToArray());
    }

    public RecruitmentOffer? GetOffer(string unitTypeId) =>
        string.IsNullOrWhiteSpace(unitTypeId) ? null : _offers.GetValueOrDefault(unitTypeId);
}
