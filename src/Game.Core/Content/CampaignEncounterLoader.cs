using Game.Core.Combat.Generation;
using Game.Core.Campaigns;
using Game.Core.World;

namespace Game.Core.Content;

internal sealed class CampaignEncounterLoader(UnitCatalog units, string path, List<ContentError> errors)
{
    public List<CampaignEncounter> Load(CampaignDocument document, WorldMap? map, HashSet<string> sitePointIds)
    {
        var encounters = new List<CampaignEncounter>();
        var encounterIds = new HashSet<string>(StringComparer.Ordinal);
        var encounterPointIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var encounter in document.Encounters ?? [])
        {
            var initialErrorCount = errors.Count;
            if (encounter is null)
            {
                errors.Add(new ContentError(path, "Each encounter must define id, pointOfInterestId, name, seed, enemyArmy, and rewards."));
                continue;
            }
            CampaignLoader.Require(encounter.Id, "encounters.id", path, errors);
            CampaignLoader.Require(encounter.PointOfInterestId, "encounters.pointOfInterestId", path, errors);
            CampaignLoader.Require(encounter.Name, "encounters.name", path, errors);
            if (BattlefieldTerrains.Parse(encounter.BattlefieldId) is null)
                errors.Add(new ContentError(path, $"Unknown battlefieldId {encounter.BattlefieldId}."));
            if (encounter.Seed is null)
                errors.Add(new ContentError(path, "Encounter requires an integer seed."));
            var encounterFactionId = encounter.EnemyFactionId ?? document.EnemyFactionId;
            if (!string.IsNullOrWhiteSpace(encounter.EnemyFactionId) &&
                !units.Factions.Contains(encounter.EnemyFactionId, StringComparer.Ordinal))
                errors.Add(new ContentError(path, $"Encounter references unknown enemyFactionId '{encounter.EnemyFactionId}'."));
            if (encounter.GoldReward is null or < 0)
                errors.Add(new ContentError(path, "Encounter goldReward must be zero or a positive integer."));
            if (encounter.ExperienceReward is null or < 0)
                errors.Add(new ContentError(path, "Encounter experienceReward must be zero or a positive integer."));
            if (!string.IsNullOrWhiteSpace(encounter.Id) && !encounterIds.Add(encounter.Id))
                errors.Add(new ContentError(path, $"Campaign contains duplicate encounter id '{encounter.Id}'."));
            if (!string.IsNullOrWhiteSpace(encounter.PointOfInterestId))
            {
                if (!encounterPointIds.Add(encounter.PointOfInterestId))
                    errors.Add(new ContentError(path, $"Point '{encounter.PointOfInterestId}' is linked by multiple encounters."));
                if (map is not null)
                {
                    var point = map.PointsOfInterest.FirstOrDefault(point => point.Id == encounter.PointOfInterestId);
                    if (point is null)
                        errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' references missing point '{encounter.PointOfInterestId}'."));
                    else if (point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) ||
                             sitePointIds.Contains(point.Id))
                        errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' conflicts with recruitment point '{point.Id}'."));
                }
            }
            foreach (var ally in encounter.AlliedFactionIds ?? [])
                if (!units.Factions.Contains(ally, StringComparer.Ordinal))
                    errors.Add(new ContentError(path, $"Unknown allied faction '{ally}'."));
            var enemyArmy = LoadEnemies(encounter, encounterFactionId);
            var safetyArmy = LoadSafetyArmy(document, encounter);
            if (errors.Count == initialErrorCount)
                encounters.Add(new CampaignEncounter(encounter.Id!, encounter.PointOfInterestId!, encounter.Name!,
                    encounter.Seed!.Value, enemyArmy, encounter.GoldReward!.Value, encounter.ExperienceReward!.Value,
                    encounter.EnemyFactionId, encounter.BattlefieldId, safetyArmy, encounter.GoldFromEnemyLosses));
        }
        return encounters;
    }

    private List<EncounterTroop> LoadEnemies(EncounterDocument encounter, string? encounterFactionId)
    {
        var enemyArmy = new List<EncounterTroop>();
        if (encounter.EnemyArmy is null || encounter.EnemyArmy.Count == 0)
            errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' must define a nonempty enemyArmy."));
        else if (encounter.EnemyArmy.Count > CampaignEncounter.EnemyLimit(encounter.Id))
            errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' enemyArmy must contain at most {(CampaignEncounter.EnemyLimit(encounter.Id) == 6 ? "six" : "five")} stacks."));
        foreach (var troop in encounter.EnemyArmy ?? [])
        {
            if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' enemyArmy requires unitId and positive count."));
                continue;
            }
            var unit = units.Get(troop.UnitId);
            if (unit is null)
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' references unknown unitId '{troop.UnitId}'."));
                continue;
            }
            if (unit.FactionId != encounterFactionId && encounter.AlliedFactionIds?.Contains(unit.FactionId) != true)
                errors.Add(new ContentError(path, $"Encounter unit '{troop.UnitId}' does not belong to enemy faction '{encounterFactionId}'."));
            if ((long)unit.HitPoints * troop.Count.Value > int.MaxValue)
                errors.Add(new ContentError(path, $"Encounter unit '{troop.UnitId}' total hit points exceed the integer limit."));
            enemyArmy.Add(new EncounterTroop(unit.Id, troop.Count.Value));
        }
        return enemyArmy;
    }

    private List<EncounterTroop> LoadSafetyArmy(CampaignDocument document, EncounterDocument encounter)
    {
        var safetyArmy = new List<EncounterTroop>();
        var safetyIds = new HashSet<string>(StringComparer.Ordinal);
        var safetyFactionId = CampaignProgressionBuilder.ResolveSafetyFactionId(document, encounter);
        if (encounter.SafetyArmy is { Count: > 5 })
            errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' safetyArmy must contain at most five stacks."));
        foreach (var troop in encounter.SafetyArmy ?? [])
        {
            if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' safetyArmy entries require unitId and positive count."));
                continue;
            }
            if (!safetyIds.Add(troop.UnitId))
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' safetyArmy contains duplicate unit '{troop.UnitId}'."));
                continue;
            }
            var unit = units.Get(troop.UnitId);
            if (unit is null || unit.FactionId != safetyFactionId)
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' safety unit '{troop.UnitId}' must belong to the player's faction for this route ('{safetyFactionId}')."));
                continue;
            }
            if ((long)troop.Count.Value * unit.HitPoints > int.MaxValue)
            {
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' safety stack '{troop.UnitId}' exceeds the battle hit-point limit."));
                continue;
            }
            safetyArmy.Add(new EncounterTroop(unit.Id, troop.Count.Value));
        }
        return safetyArmy;
    }
}
