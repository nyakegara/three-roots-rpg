using Game.Core.Campaigns;
using Game.Core.Content;
using Game.Core.Geometry;
using Game.Core.Navigation;
using Game.Core.World;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

/// <summary>Общие правила видимости и выбора объектов для карты и перемещения героя.</summary>
internal sealed class AdventureMapPoints(WorldMap map, Campaign? campaign, UnitCatalog? units,
    AdventureMapProjection projection)
{
    public float MapRatio { get; set; } = 1;

    public IReadOnlyDictionary<string, string> VisibleIdleActors()
    {
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (map.Id == "flora-01")
        {
            actors["guide-dialogue"] = "unit.flora.thorn-guard.idle";
            if (campaign is null) return actors;
            if (!campaign.CompletedQuestIds.Contains("pasture-choice"))
                actors["pasture-request"] = "unit.human.militia.idle";
            if (campaign.CanAccessRecruitmentSite("peasant-recruitment"))
                actors["peasant-recruitment"] = "unit.human.militia.idle";
        }
        if (campaign is null || units is null) return actors;

        foreach (var encounter in campaign.Encounters.Where(encounter => campaign.CanAccessEncounter(encounter.Id)))
        {
            var unit = encounter.EnemyArmy
                .Select(stack => units.Get(stack.UnitTypeId))
                .Where(candidate => candidate is not null)
                .OrderByDescending(candidate => candidate!.RecruitmentCost)
                .FirstOrDefault();
            if (unit is not null) actors[encounter.PointOfInterestId] = unit.ArtKey + ".idle";
        }
        return actors;
    }
    public WorldPointOfInterest? NearestVisiblePoint(AdventureTravel travel, MapPosition position, float radius, bool hitSprites = false)
    {
        var actors = VisibleIdleActors();
        var activeQuests = ActiveQuestPoints();
        var activeEncounters = ActiveEncounterPoints();
        var activeRecruitment = ActiveRecruitmentPoints();
        return map.PointsOfInterest.Where(point => AdventureMapRenderer.IsPointVisible(point,
                map.Id == "flora-01", actors, activeQuests, activeEncounters, activeRecruitment))
            .Select(point =>
            {
                var anchor = InteractionPosition(point);
                var artPosition = projection.FromArt(position);
                var artAnchor = projection.FromArt(anchor);
                var spritePointer = artAnchor + (artPosition - artAnchor) / MapRatio;
                var pointer = new Point((int)artPosition.X, (int)artPosition.Y);
                var ground = new Point((int)artAnchor.X, (int)artAnchor.Y);
                var actorHit = hitSprites && actors.ContainsKey(point.Id) && AdventureMapRenderer.IsIdleActorHit(
                    spritePointer, artAnchor, map.Id == "flora-01",
                    activeQuests?.Contains(point.Id) == true, actors[point.Id]);
                var buildingHit = hitSprites && point.Type == "recruitment" &&
                    RecruitmentPointArt.GetAssetKey(point.RecruitmentSiteId) is not null &&
                    RecruitmentPointArt.Bounds(ground, map.Id == "flora-01", point.RecruitmentSiteId)
                    .Contains(pointer);
                var locationHit = hitSprites && point.Type == "quest" &&
                    HumanLocationArt.GetAssetKey(point.Id) is not null &&
                    HumanLocationArt.HitTest(ground, map.Id == "flora-01", pointer);
                if (hitSprites) anchor = new(anchor.X, anchor.Y - 15);
                var distance = MapPosition.Distance(position, anchor);
                return (Point: point, Anchor: anchor, Distance: distance,
                    Hit: (hitSprites && activeQuests?.Contains(point.Id) == true &&
                        new Rectangle(ground.X - 15, ground.Y - 38, 30, 40).Contains((int)spritePointer.X, (int)spritePointer.Y)) || actorHit || buildingHit || locationHit || distance <= radius);
            })
            .Where(item => item.Hit && (hitSprites || travel.CanInteractWith(item.Anchor, radius)))
            .OrderBy(item => item.Distance)
            .ThenBy(item => item.Point.Type == "quest" ? 0 : 1)
            .Select(item => item.Point).FirstOrDefault();
    }

    public IReadOnlySet<string>? ActiveQuestPoints()
    {
        if (campaign is null) return null;
        var completed = campaign.CompletedQuestIds;
        return campaign.Quests.Where(quest => completed.Contains(quest.Id)
                ? quest.Id == "root-vault" || quest.Id == "ferryman" && campaign.CanVisitFerry : campaign.CanAccessQuest(quest.Id))
            .Select(quest => quest.PointOfInterestId).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    public IReadOnlySet<string>? ActiveEncounterPoints() => campaign?.Encounters
        .Where(encounter => campaign.CanAccessEncounter(encounter.Id))
        .Select(encounter => encounter.PointOfInterestId).ToHashSet(StringComparer.Ordinal);

    public IReadOnlySet<string>? ActiveRecruitmentPoints()
    {
        if (campaign is null) return null;
        var activeSiteIds = campaign.RecruitmentSites.Where(site => campaign.CanAccessRecruitmentSite(site.Id))
            .Select(site => site.Id).ToHashSet(StringComparer.Ordinal);
        return map.PointsOfInterest.Where(point => point.Type == "recruitment" &&
                point.RecruitmentSiteId is { } siteId && activeSiteIds.Contains(siteId))
            .Select(point => point.Id).ToHashSet(StringComparer.Ordinal);
    }

    public MapPosition InteractionPosition(WorldPointOfInterest point) => projection.ToArt(
        projection.ProjectPoint(point) + AdventureMapRenderer.IdleActorOffset(point.Id));
}
