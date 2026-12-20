using Game.Core.Economy;
using Game.Core.Persistence;

namespace Game.Core.Campaigns;

/// <summary>Проверяет запасы до изменения кампании и переносит старые предложения найма.</summary>
internal sealed class RecruitmentStockMigration(IReadOnlyDictionary<string, RecruitmentSite> sites, int contentVersion)
{
    public bool TryPrepare(CampaignSave save, string campaignId,
        out IReadOnlyList<SavedRecruitmentStock> stocks, out HashSet<string> preservedTimers, out string error)
    {
        preservedTimers = [];
        SavedRecruitmentStock? relocatedKnightStock = null;
        SavedRecruitmentStock? relocatedVetalaStock = null;
        stocks = [];
        error = string.Empty;
        if (save.RecruitmentStocks.Any(stock => stock is null || string.IsNullOrWhiteSpace(stock.SiteId) ||
                string.IsNullOrWhiteSpace(stock.UnitId)))
            return Fail(out error, "Saved recruitment stock contains invalid keys.");
        if (!ValidRestockTimers(save.RecruitmentStocks) ||
            save.CompletedBattleCount is { } battleCount && battleCount < save.CompletedEncounterIds.Count)
            return Fail(out error, "Saved battle clock or restock timers are invalid.");
        IReadOnlyList<SavedRecruitmentStock> recruitmentStocks = save.RecruitmentStocks;


        // Human content v2 moves the existing knight offer from the citadel to the
        // post-crossing Order site. Its stock and restock clock belong to that same
        // offer; preserving both avoids replenishing a depleted legacy shop for free.
        if (campaignId == "human-01" && contentVersion >= 2 && save.CampaignContentVersion < 2 &&
            sites.ContainsKey("human-order-recruitment"))
        {
            var oldKnightStocks = recruitmentStocks.Where(stock => stock.SiteId == "citadel-recruitment" &&
                stock.UnitId == "human.banner-knight").ToArray();
            if (oldKnightStocks.Length != 1 || oldKnightStocks[0].RemainingStock is < 0 or > 3)
                return Fail(out error, "Legacy knight recruitment stock is missing or invalid.");
            relocatedKnightStock = oldKnightStocks[0] with { SiteId = "human-order-recruitment" };
            recruitmentStocks = recruitmentStocks.Where(stock => stock.SiteId != "citadel-recruitment" ||
                stock.UnitId != "human.banner-knight").ToArray();
        }
        // Pre-v4 saves kept Vetala in two T1 graveyards. Move both into the shared
        // T2 site. Merge the remaining legacy stock without granting more than one
        // current offer could hold, and keep the longer existing restock delay.
        if (campaignId == "human-01" && contentVersion >= 4 && save.CampaignContentVersion < 4 &&
            sites.ContainsKey("undead-nachzehrer-recruitment"))
        {
            var oldVetalaStocks = recruitmentStocks.Where(stock =>
                stock.UnitId == "undead.vetala" && stock.SiteId is "west-bank-recruitment" or "dam-recruitment")
                .ToArray();
            if (oldVetalaStocks.Length != 2 ||
                !oldVetalaStocks.Select(stock => stock.SiteId).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(["west-bank-recruitment", "dam-recruitment"]) ||
                oldVetalaStocks.Any(stock => stock.RemainingStock is < 0 or > 3))
                return Fail(out error, "Legacy Vetala recruitment stock is missing or invalid.");
            relocatedVetalaStock = new SavedRecruitmentStock("undead-nachzehrer-recruitment", "undead.vetala",
                Math.Min(3, oldVetalaStocks.Sum(stock => stock.RemainingStock)),
                oldVetalaStocks.Max(stock => stock.BattlesUntilRestock));
            recruitmentStocks = recruitmentStocks.Where(stock => stock.UnitId != "undead.vetala" ||
                stock.SiteId is not ("west-bank-recruitment" or "dam-recruitment")).ToArray();
        }
        if (campaignId == "human-01" && contentVersion >= 5 && save.CampaignContentVersion is >= 2 and < 5)
        {
            const string yard = "undead-nachzehrer-recruitment";
            if (save.CampaignContentVersion == 4)
            {
                var old = recruitmentStocks.Where(stock => stock.SiteId == "undead-vetala-recruitment").ToArray();
                if (old.Length != 1 || old[0].UnitId != "undead.vetala")
                    return Fail(out error, "Missing or invalid Vetala yard.");
                relocatedVetalaStock = old[0] with { SiteId = yard };
                recruitmentStocks = recruitmentStocks.Except(old).ToArray();
            }
            if (relocatedVetalaStock is not null)
            {
                // Both offers now share one clock. Never replenish either early.
                var delay = Math.Max(relocatedVetalaStock.BattlesUntilRestock, recruitmentStocks
                    .Where(stock => stock.SiteId == yard).Select(stock => stock.BattlesUntilRestock).DefaultIfEmpty().Max());
                relocatedVetalaStock = relocatedVetalaStock with { BattlesUntilRestock = delay };
                recruitmentStocks = recruitmentStocks.Append(relocatedVetalaStock)
                    .Select(stock => stock.SiteId == yard ? stock with { BattlesUntilRestock = delay } : stock).ToArray();
            }
        }
        const string invalidStock = "Saved recruitment stock is incomplete or outside its valid range.";
        var unmatched = new Dictionary<(string Site, string Unit), SavedRecruitmentStock>();
        foreach (var stock in recruitmentStocks)
            if (!unmatched.TryAdd((stock.SiteId, stock.UnitId), stock))
                return Fail(out error, invalidStock);

        var stocksForRestore = new List<SavedRecruitmentStock>();
        foreach (var site in sites.Values)
        {
            var isNewSite = save.CampaignContentVersion < site.IntroducedInContentVersion;
            var moved = relocatedKnightStock?.SiteId == site.Id ? relocatedKnightStock :
                relocatedVetalaStock?.SiteId == site.Id ? relocatedVetalaStock : null;
            foreach (var offer in site.Offers)
            {
                if (isNewSite)
                {
                    // Новый двор наследует таймер переведённого отряда для всех своих предложений.
                    var initial = moved is not null && moved.UnitId == offer.UnitTypeId
                        ? moved
                        : new SavedRecruitmentStock(site.Id, offer.UnitTypeId, offer.StartingStock,
                            moved?.BattlesUntilRestock ?? 0);
                    stocksForRestore.Add(initial);
                    continue;
                }

                if (!unmatched.Remove((site.Id, offer.UnitTypeId), out var saved) ||
                    saved.RemainingStock < 0 || saved.RemainingStock > offer.StartingStock)
                    return Fail(out error, invalidStock);
                stocksForRestore.Add(saved);
            }
        }
        // Остаться могли только неизвестные предложения или запасы ещё не существовавших дворов.
        if (unmatched.Count != 0 || !ValidRestockTimers(stocksForRestore))
            return Fail(out error, invalidStock);
        stocks = stocksForRestore;
        if (relocatedKnightStock is { BattlesUntilRestock: > 0 }) preservedTimers.Add(relocatedKnightStock.SiteId);
        if (relocatedVetalaStock is { BattlesUntilRestock: > 0 }) preservedTimers.Add(relocatedVetalaStock.SiteId);
        return true;
    }

    public void RestoreLegacyTimers(CampaignSave save, IReadOnlySet<string> preservedTimers)
    {
        if (save.CompletedBattleCount is not null) return;
        foreach (var site in sites.Values)
        {
            if (preservedTimers.Contains(site.Id)) continue;
            if (site.Offers.Any(offer => offer.RemainingStock < offer.StartingStock))
                site.RecordPurchase();
        }
    }

    internal static bool ValidRestockTimers(IReadOnlyList<SavedRecruitmentStock> stocks) =>
        stocks.All(stock => stock.BattlesUntilRestock is >= 0 and <= 3) &&
        stocks.GroupBy(stock => stock.SiteId).All(group =>
            group.Select(stock => stock.BattlesUntilRestock).Distinct().Count() == 1);

    private static bool Fail(out string error, string message)
    {
        error = message;
        return false;
    }
}
