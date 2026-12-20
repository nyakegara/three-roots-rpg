using Game.Core.Campaigns;
using Game.Core.World;

namespace Game.Core.Content;

internal sealed class CampaignRecruitmentLoader(UnitCatalog units, string path, List<ContentError> errors)
{
    public List<CampaignRecruitment> LoadOffers(CampaignDocument document)
    {
        var recruitment = new List<CampaignRecruitment>();
        var recruitedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var offer in document.Recruitment ?? [])
        {
            if (offer is null || string.IsNullOrWhiteSpace(offer.UnitId) || offer.StartingStock is null or <= 0)
            {
                errors.Add(new ContentError(path, "Each recruitment entry must define unitId and positive startingStock."));
                continue;
            }
            if (!recruitedIds.Add(offer.UnitId))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate recruitment unit '{offer.UnitId}'."));
                continue;
            }
            var definition = units.Get(offer.UnitId);
            if (definition is null)
            {
                errors.Add(new ContentError(path, $"Campaign references unknown unitId '{offer.UnitId}'."));
                continue;
            }
            if (document.PlayerFactionId is not null && definition.FactionId != document.PlayerFactionId)
            {
                errors.Add(new ContentError(path, $"Recruitable unit '{offer.UnitId}' does not belong to player faction '{document.PlayerFactionId}'."));
                continue;
            }
            recruitment.Add(new CampaignRecruitment(definition.Id, offer.StartingStock.Value, definition.RecruitmentCost));
        }
        return recruitment;
    }

    public List<CampaignRecruitmentSite> LoadSites(CampaignDocument document, WorldMap? map,
        bool hasOffers, out HashSet<string> sitePointIds)
    {
        var recruitmentSites = new List<CampaignRecruitmentSite>();
        var siteIds = new HashSet<string>(StringComparer.Ordinal);
        sitePointIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var site in document.RecruitmentSites ?? [])
        {
            if (site is null || string.IsNullOrWhiteSpace(site.Id) ||
                string.IsNullOrWhiteSpace(site.PointOfInterestId))
            {
                errors.Add(new ContentError(path, "Each recruitment site must define id and pointOfInterestId."));
                continue;
            }
            if (!siteIds.Add(site.Id))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate recruitment site id '{site.Id}'."));
                continue;
            }
            if (!sitePointIds.Add(site.PointOfInterestId))
                errors.Add(new ContentError(path, $"Recruitment point '{site.PointOfInterestId}' is linked by multiple sites."));
            if (site.IntroducedInContentVersion < 0 || site.IntroducedInContentVersion > document.ContentVersion)
            {
                errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' has an invalid introducedInContentVersion."));
                continue;
            }
            if (map is not null && !map.PointsOfInterest.Any(point => point.Id == site.PointOfInterestId &&
                    point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) &&
                    point.RecruitmentSiteId == site.Id))
                errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' references missing recruitment point '{site.PointOfInterestId}' linked to that site."));

            if (site.Offers is null || site.Offers.Count == 0)
            {
                errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' must have at least one offer."));
                continue;
            }
            var siteFactionId = site.FactionId ?? document.PlayerFactionId;
            if (string.IsNullOrWhiteSpace(siteFactionId))
            {
                errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' must define factionId or belong to a campaign with playerFactionId."));
                continue;
            }
            var offers = new List<CampaignRecruitmentOffer>();
            var offeredIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var offer in site.Offers)
            {
                if (offer is null || string.IsNullOrWhiteSpace(offer.UnitId) || offer.StartingStock is null or <= 0)
                {
                    errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' offer requires unitId and positive startingStock."));
                    continue;
                }
                if (!offeredIds.Add(offer.UnitId))
                {
                    errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' contains duplicate offer for '{offer.UnitId}'."));
                    continue;
                }
                var unit = units.Get(offer.UnitId);
                if (unit is null)
                {
                    errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' references unknown unitId '{offer.UnitId}'."));
                    continue;
                }
                if (unit.FactionId != siteFactionId &&
                    !site.AllowForeignUnits)
                {
                    var factionContext = site.FactionId is null ? "player" : "settlement";
                    errors.Add(new ContentError(path, $"Recruitment site '{site.Id}' offer '{offer.UnitId}' does not belong to {factionContext} faction '{siteFactionId}'."));
                    continue;
                }
                if (offer.UnitCost is <= 0)
                {
                    errors.Add(new ContentError(path,
                        $"Recruitment site '{site.Id}' offer '{offer.UnitId}' unitCost must be positive when provided."));
                    continue;
                }
                offers.Add(new CampaignRecruitmentOffer(unit.Id, offer.StartingStock.Value,
                    offer.UnitCost ?? unit.RecruitmentCost));
            }
            if (offers.Count > 0) recruitmentSites.Add(new CampaignRecruitmentSite(site.Id,
                site.PointOfInterestId, offers, siteFactionId, site.AllowForeignUnits,
                site.IntroducedInContentVersion));
        }
        if (!hasOffers && recruitmentSites.Count == 0)
            errors.Add(new ContentError(path, "Campaign must offer at least one recruitable unit."));
        if (map is not null)
        {
            foreach (var point in map.PointsOfInterest.Where(point => point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase)))
            {
                if (string.IsNullOrWhiteSpace(point.RecruitmentSiteId) ||
                    !recruitmentSites.Any(site => site.Id == point.RecruitmentSiteId && site.PointOfInterestId == point.Id))
                    errors.Add(new ContentError(path, $"Map has unlinked recruitment point '{point.Id}'."));
                if (map.GetTile(point.Coordinate)?.IsPassable != true)
                    errors.Add(new ContentError(path, $"Recruitment point '{point.Id}' must be on a passable tile."));
            }
        }
        return recruitmentSites;
    }
}
