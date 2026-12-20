using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Core.Campaigns;

namespace Game.Core.Content;

/// <summary>Loads one campaign definition and validates its links to map and unit content.</summary>
public sealed class CampaignLoader(UnitCatalog units, MapLoader? mapLoader = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly MapLoader _mapLoader = mapLoader ?? new MapLoader();

    public CampaignLoadResult Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return Failed(path ?? string.Empty, "A campaign file path is required.");

        string json;
        try { json = File.ReadAllText(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        { return Failed(path, $"Could not read campaign file: {exception.Message}"); }

        CampaignDocument? document;
        try { document = JsonSerializer.Deserialize<CampaignDocument>(json, JsonOptions); }
        catch (JsonException exception)
        { return Failed(path, $"Invalid JSON: {exception.Message}", exception.LineNumber + 1, exception.BytePositionInLine + 1); }
        if (document is null) return Failed(path, "Campaign JSON must contain an object.");

        var errors = new List<ContentError>();
        if (document.ContentVersion < 0)
            errors.Add(new ContentError(path, "Campaign contentVersion must be zero or a positive integer."));
        Require(document.Id, "id", path, errors);
        Require(document.Name, "name", path, errors);
        Require(document.Description, "description", path, errors);
        Require(document.PlayerFactionId, "playerFactionId", path, errors);
        Require(document.EnemyFactionId, "enemyFactionId", path, errors);
        Require(document.MapFile, "mapFile", path, errors);
        if (document.PlayerFactionId is not null && !units.Factions.Contains(document.PlayerFactionId, StringComparer.Ordinal))
            errors.Add(new ContentError(path, $"Unknown player faction '{document.PlayerFactionId}'."));
        if (document.EnemyFactionId is not null && !units.Factions.Contains(document.EnemyFactionId, StringComparer.Ordinal))
            errors.Add(new ContentError(path, $"Unknown enemy faction '{document.EnemyFactionId}'."));
        if (document.PlayerFactionId is not null && document.PlayerFactionId == document.EnemyFactionId)
            errors.Add(new ContentError(path, "Player and enemy factions must be different."));

        if (document.Hero is null)
        {
            errors.Add(new ContentError(path, "Required field 'hero' is missing."));
        }
        else
        {
            Require(document.Hero.Id, "hero.id", path, errors);
            Require(document.Hero.Name, "hero.name", path, errors);
            if (document.Hero.StartingGold is null or < 0)
                errors.Add(new ContentError(path, "'hero.startingGold' must be zero or a positive integer."));
        }

        var mapPath = string.Empty;
        Game.Core.World.WorldMap? map = null;
        if (!string.IsNullOrWhiteSpace(document.MapFile))
        {
            try
            {
                var campaignDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                var mapDirectory = Path.GetFullPath(Path.Combine(campaignDirectory, "..", "maps"));
                mapPath = Path.GetFullPath(document.MapFile, campaignDirectory);
                var relativeMapPath = Path.GetRelativePath(mapDirectory, mapPath);
                if (relativeMapPath == ".." || relativeMapPath.StartsWith(".." + Path.DirectorySeparatorChar,
                        StringComparison.Ordinal) || Path.IsPathRooted(relativeMapPath))
                {
                    errors.Add(new ContentError(path, "The 'mapFile' must resolve inside the sibling map directory."));
                    mapPath = string.Empty;
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            { errors.Add(new ContentError(path, $"Invalid mapFile path: {exception.Message}")); }
            if (mapPath.Length > 0)
            {
                var mapResult = _mapLoader.Load(mapPath);
                errors.AddRange(mapResult.Errors);
                map = mapResult.Map;
            }
        }

        var hiring = new CampaignRecruitmentLoader(units, path, errors);
        var recruitment = hiring.LoadOffers(document);
        var recruitmentSites = hiring.LoadSites(document, map, recruitment.Count > 0, out var sitePointIds);
        var quests = new CampaignQuestLoader(units, path, errors).Load(document, map);
        var encounters = new CampaignEncounterLoader(units, path, errors).Load(document, map, sitePointIds);

        var progression = CampaignProgressionBuilder.Build(document.Progression, encounters, recruitmentSites, quests, path, errors);
        if (map?.Navigation is { } navigation)
            foreach (var gate in navigation.Gates.Where(gate => !CampaignProgressionBuilder.IsDefinedUnlock(progression, gate.UnlockId)))
                errors.Add(new ContentError(path, $"Map navigation gate references unknown unlock '{gate.UnlockId}'."));
        if (map is not null)
            foreach (var tile in map.Tiles.Where(tile => tile.RequiredUnlock is not null &&
                         !CampaignProgressionBuilder.IsDefinedUnlock(progression, tile.RequiredUnlock)))
                errors.Add(new ContentError(path, $"Map tile references unknown unlock '{tile.RequiredUnlock}'."));
        var startingArmy = LoadStartingArmy(document, path, errors);
        if (errors.Count > 0 || map is null || document.Hero is null)
            return new CampaignLoadResult(false, null, errors.AsReadOnly());

        return new CampaignLoadResult(true, new CampaignDefinition(document.Id!, document.Name!, document.Description!,
            document.PlayerFactionId!, document.EnemyFactionId!, mapPath, map, document.Hero.Id!, document.Hero.Name!,
            document.Hero.StartingGold!.Value, recruitment, recruitmentSites, quests, encounters,
            startingArmy, progression, document.ContentVersion), Array.Empty<ContentError>());
    }

    private List<EncounterTroop> LoadStartingArmy(CampaignDocument document, string path, List<ContentError> errors)
    {
        var startingArmy = new List<EncounterTroop>();
        foreach (var troop in document.StartingArmy ?? [])
        {
            if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
            {
                errors.Add(new ContentError(path, "Each startingArmy entry must define unitId and positive count."));
                continue;
            }
            var unit = units.Get(troop.UnitId);
            if (unit is null || unit.FactionId != document.PlayerFactionId)
            {
                errors.Add(new ContentError(path, $"Starting army references missing or non-player unit '{troop.UnitId}'."));
                continue;
            }
            if (startingArmy.Any(entry => entry.UnitTypeId == troop.UnitId))
                errors.Add(new ContentError(path, $"Starting army contains duplicate unit '{troop.UnitId}'."));
            else startingArmy.Add(new EncounterTroop(troop.UnitId, troop.Count.Value));
        }
        if (startingArmy.Count > 5)
            errors.Add(new ContentError(path, "Starting army must contain at most five stacks."));
        return startingArmy;
    }

    internal static void Require(string? value, string field, string path, ICollection<ContentError> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add(new ContentError(path, $"Required field '{field}' is missing or empty."));
    }

    private static CampaignLoadResult Failed(string path, string message, long? line = null, long? column = null) =>
        new(false, null, new[] { new ContentError(path, message, line, column) });
}
