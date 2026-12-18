using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Core.Campaigns;

namespace Game.Core.Content;

/// <summary>Loads one campaign definition and validates its links to map and unit content.</summary>
public sealed class CampaignLoader(UnitCatalog units, MapLoader? mapLoader = null)
{
    private const int MaxChoiceDescriptionCharacters = 608;
    private const int MaxDialogueParticipants = 9;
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
        var recruitmentSites = new List<CampaignRecruitmentSite>();
        var siteIds = new HashSet<string>(StringComparer.Ordinal);
        var sitePointIds = new HashSet<string>(StringComparer.Ordinal);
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
        if (recruitment.Count == 0 && recruitmentSites.Count == 0)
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

        var quests = new List<CampaignQuest>();
        var questIds = new HashSet<string>(StringComparer.Ordinal);
        var pointIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var quest in document.Quests ?? [])
        {
            if (quest is null || string.IsNullOrWhiteSpace(quest.Id) || string.IsNullOrWhiteSpace(quest.Title) ||
                string.IsNullOrWhiteSpace(quest.PointOfInterestId) || quest.Choices is null || quest.Choices.Count == 0)
            {
                errors.Add(new ContentError(path, "Each quest must define id, title, pointOfInterestId, and at least one choice."));
                continue;
            }
            if (!questIds.Add(quest.Id))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate quest id '{quest.Id}'."));
                continue;
            }
            if (!pointIds.Add(quest.PointOfInterestId))
            {
                errors.Add(new ContentError(path, $"Campaign contains duplicate quest point '{quest.PointOfInterestId}'."));
                continue;
            }
            if (map is not null && !map.PointsOfInterest.Any(point => point.Id == quest.PointOfInterestId &&
                    point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(new ContentError(path, $"Quest '{quest.Id}' references missing quest point '{quest.PointOfInterestId}' on map '{map.Id}'."));
                continue;
            }

            var choices = new List<QuestChoice>();
            var choiceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in quest.Choices)
            {
                if (choice is null || string.IsNullOrWhiteSpace(choice.Id) || string.IsNullOrWhiteSpace(choice.Description))
                {
                    errors.Add(new ContentError(path, $"Quest '{quest.Id}' has a choice without id or description."));
                    continue;
                }
                if (choice.Description.Length > MaxChoiceDescriptionCharacters)
                {
                    errors.Add(new ContentError(path,
                        $"Quest '{quest.Id}' choice description exceeds the {MaxChoiceDescriptionCharacters}-character display limit."));
                    continue;
                }
                if (CampaignTextLayout.Wrap(choice.Description, CampaignTextLayout.ChoiceColumns).Count >
                    CampaignTextLayout.ChoiceMaxLines)
                {
                    errors.Add(new ContentError(path,
                        $"Quest '{quest.Id}' choice description exceeds the {CampaignTextLayout.ChoiceMaxLines}-line display limit."));
                    continue;
                }
                if (!choiceIds.Add(choice.Id))
                {
                    errors.Add(new ContentError(path, $"Quest '{quest.Id}' contains duplicate choice id '{choice.Id}'."));
                    continue;
                }
                var initialChoiceErrorCount = errors.Count;
                var replacementArmy = new List<EncounterTroop>();
                var replacementIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var troop in choice.ReplacementArmy ?? [])
                {
                    if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy entries require unitId and positive count."));
                        continue;
                    }
                    if (!replacementIds.Add(troop.UnitId))
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy contains duplicate unit '{troop.UnitId}'."));
                        continue;
                    }
                    var unit = units.Get(troop.UnitId);
                    if (unit is null || unit.FactionId != choice.FactionId)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacement unit '{troop.UnitId}' must belong to faction '{choice.FactionId}'."));
                        continue;
                    }
                    if ((long)troop.Count.Value * unit.HitPoints > int.MaxValue)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacement stack '{troop.UnitId}' exceeds the battle hit-point limit."));
                        continue;
                    }
                    replacementArmy.Add(new EncounterTroop(unit.Id, troop.Count.Value));
                }
                var grantedArmy = new List<EncounterTroop>();
                var grantIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var troop in choice.GrantedArmy ?? [])
                {
                    if (troop is null || string.IsNullOrWhiteSpace(troop.UnitId) || troop.Count is null or <= 0)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' grantedArmy entries require unitId and positive count."));
                        continue;
                    }
                    if (!grantIds.Add(troop.UnitId))
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' grantedArmy contains duplicate unit '{troop.UnitId}'."));
                        continue;
                    }
                    var unit = units.Get(troop.UnitId);
                    if (unit is null || unit.FactionId != document.PlayerFactionId)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' granted unit '{troop.UnitId}' must belong to the player faction."));
                        continue;
                    }
                    if ((long)troop.Count.Value * unit.HitPoints > int.MaxValue)
                    {
                        errors.Add(new ContentError(path, $"Choice '{choice.Id}' granted stack '{troop.UnitId}' exceeds the battle hit-point limit."));
                        continue;
                    }
                    grantedArmy.Add(new EncounterTroop(unit.Id, troop.Count.Value));
                }
                if (replacementArmy.Count > 5)
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy must contain at most five stacks."));
                if (grantedArmy.Count > 5)
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' grantedArmy must contain at most five stacks."));
                if (choice.FactionId is not null && !units.Factions.Contains(choice.FactionId, StringComparer.Ordinal))
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' references unknown faction '{choice.FactionId}'."));
                if (!string.IsNullOrWhiteSpace(choice.FactionId) && replacementArmy.Count == 0)
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' faction change requires a non-empty replacementArmy."));
                if (string.IsNullOrWhiteSpace(choice.FactionId) && replacementArmy.Count > 0)
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' replacementArmy requires factionId."));
                if (grantedArmy.Count > 0 && replacementArmy.Count > 0)
                    errors.Add(new ContentError(path, $"Choice '{choice.Id}' cannot replace and grant troops in the same choice."));
                if (errors.Count == initialChoiceErrorCount)
                    choices.Add(new QuestChoice(choice.Id, choice.Description, choice.GoldChange,
                        choice.ReputationChange, choice.FactionId, replacementArmy, grantedArmy));
            }
            var dialogue = LoadQuestDialogue(quest.Dialogue, quest.Id, path, errors);
            if (choices.Count > 0) quests.Add(new CampaignQuest(quest.PointOfInterestId,
                new Quest(quest.Id, quest.Title, choices, quest.PointOfInterestId, quest.Narrative,
                    quest.IsOptional, dialogue)));
        }
        if (document.Quests is null || document.Quests.Count == 0)
            errors.Add(new ContentError(path, "Campaign must define at least one quest."));
        if (quests.Sum(entry => entry.Quest.Choices.Count(choice => choice.FactionId is not null)) > 1)
            errors.Add(new ContentError(path, "A campaign may define only one faction-changing choice."));
        if (map is not null)
        {
            foreach (var point in map.PointsOfInterest.Where(point => point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase)))
                if (!pointIds.Contains(point.Id)) errors.Add(new ContentError(path, $"Map quest point '{point.Id}' has no matching campaign quest."));
        }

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
            Require(encounter.Id, "encounters.id", path, errors);
            Require(encounter.PointOfInterestId, "encounters.pointOfInterestId", path, errors);
            Require(encounter.Name, "encounters.name", path, errors);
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
            var enemyArmy = new List<EncounterTroop>();
            if (encounter.EnemyArmy is null || encounter.EnemyArmy.Count == 0)
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' must define a nonempty enemyArmy."));
            else if (encounter.EnemyArmy.Count > 5)
                errors.Add(new ContentError(path, $"Encounter '{encounter.Id}' enemyArmy must contain at most five stacks."));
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
                var expectedFaction = encounterFactionId;
                if (unit.FactionId != expectedFaction)
                    errors.Add(new ContentError(path, $"Encounter unit '{troop.UnitId}' does not belong to enemy faction '{expectedFaction}'."));
                if ((long)unit.HitPoints * troop.Count.Value > int.MaxValue)
                    errors.Add(new ContentError(path, $"Encounter unit '{troop.UnitId}' total hit points exceed the integer limit."));
                enemyArmy.Add(new EncounterTroop(unit.Id, troop.Count.Value));
            }
            var safetyArmy = new List<EncounterTroop>();
            var safetyIds = new HashSet<string>(StringComparer.Ordinal);
            var safetyFactionId = ResolveSafetyFactionId(document, encounter);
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
            if (errors.Count == initialErrorCount)
                encounters.Add(new CampaignEncounter(encounter.Id!, encounter.PointOfInterestId!, encounter.Name!,
                    encounter.Seed!.Value, enemyArmy, encounter.GoldReward!.Value, encounter.ExperienceReward!.Value,
                    encounter.EnemyFactionId, encounter.BattlefieldId, safetyArmy, encounter.GoldFromEnemyLosses));
        }

        var progression = BuildProgression(document.Progression, encounters, recruitmentSites, quests, path, errors);
        if (map?.Navigation is { } navigation)
            foreach (var gate in navigation.Gates.Where(gate => !IsDefinedUnlock(progression, gate.UnlockId)))
                errors.Add(new ContentError(path, $"Map navigation gate references unknown unlock '{gate.UnlockId}'."));
        if (map is not null)
            foreach (var tile in map.Tiles.Where(tile => tile.RequiredUnlock is not null &&
                         !IsDefinedUnlock(progression, tile.RequiredUnlock)))
                errors.Add(new ContentError(path, $"Map tile references unknown unlock '{tile.RequiredUnlock}'."));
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

        if (errors.Count > 0 || map is null || document.Hero is null)
            return new CampaignLoadResult(false, null, errors.AsReadOnly());

        return new CampaignLoadResult(true, new CampaignDefinition(document.Id!, document.Name!, document.Description!,
            document.PlayerFactionId!, document.EnemyFactionId!, mapPath, map, document.Hero.Id!, document.Hero.Name!,
            document.Hero.StartingGold!.Value, recruitment, recruitmentSites, quests, encounters,
            startingArmy, progression, document.ContentVersion), Array.Empty<ContentError>());
    }

    private static CampaignProgressionRules BuildProgression(ProgressionDocument? definition,
        IReadOnlyCollection<CampaignEncounter> encounters, IReadOnlyCollection<CampaignRecruitmentSite> sites,
        IReadOnlyCollection<CampaignQuest> quests, string path, ICollection<ContentError> errors)
    {
        if (definition is null) return new CampaignProgressionRules();
        var encounterIds = encounters.Select(encounter => encounter.Id).ToHashSet(StringComparer.Ordinal);
        var questIds = quests.Select(entry => entry.Quest.Id).ToHashSet(StringComparer.Ordinal);
        var siteIds = sites.Select(site => site.Id).ToHashSet(StringComparer.Ordinal);
        var unlockIds = new HashSet<string>(StringComparer.Ordinal);
        if (definition.UnlockEncounterIds is not null)
            unlockIds.UnionWith(definition.UnlockEncounterIds.Keys);
        if (definition.UnlockEncounterOptions is not null)
            unlockIds.UnionWith(definition.UnlockEncounterOptions.Keys);
        if (definition.ChoiceUnlocks is not null)
            unlockIds.UnionWith(definition.ChoiceUnlocks.Keys);
        var encounterRequirements = BuildRequirements(definition.Encounters, encounterIds, encounterIds, questIds, unlockIds,
            "encounter", path, errors);
        var recruitmentRequirements = BuildRequirements(definition.RecruitmentSites, siteIds, encounterIds, questIds, unlockIds,
            "recruitment site", path, errors);
        var questRequirements = BuildRequirements(definition.Quests, questIds, encounterIds, questIds, unlockIds,
            "quest", path, errors);
        var unlockRevocationRequirements = BuildRequirements(definition.UnlockRevocations, unlockIds,
            encounterIds, questIds, unlockIds, "unlock revocation", path, errors, allowRequiredUnlocks: false);
        foreach (var (id, requirement) in unlockRevocationRequirements.ToArray())
            if (requirement.RequiredEncounterIds.Count != 0 || requirement.QuestId is null || requirement.ChoiceId is null)
            {
                errors.Add(new ContentError(path, $"Unlock revocation '{id}' must require a specific quest choice only."));
                unlockRevocationRequirements.Remove(id);
            }
        var choiceUnlockIds = (definition.ChoiceUnlocks ?? new Dictionary<string, AccessRequirementDocument?>())
            .Keys.ToHashSet(StringComparer.Ordinal);
        var choiceUnlockRequirements = BuildRequirements(definition.ChoiceUnlocks, choiceUnlockIds,
            encounterIds, questIds, unlockIds, "choice unlock", path, errors, allowRequiredUnlocks: false);
        var unlocks = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, encounterId) in definition.UnlockEncounterIds ?? new Dictionary<string, string?>())
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(encounterId) || !encounterIds.Contains(encounterId))
                errors.Add(new ContentError(path, $"Unlock '{id}' references an unknown encounter."));
            else unlocks.Add(id, encounterId);
        }
        var alternatives = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (id, options) in definition.UnlockEncounterOptions ?? new Dictionary<string, List<string>?>())
        {
            if (string.IsNullOrWhiteSpace(id) || options is null || options.Count == 0 || options.Any(option => !encounterIds.Contains(option)))
            {
                errors.Add(new ContentError(path, $"Unlock '{id}' must reference one or more known encounters."));
                continue;
            }
            alternatives.Add(id, options);
        }
        var reputation = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (encounterId, amount) in definition.ReputationRewards ?? new Dictionary<string, int>())
        {
            if (!encounterIds.Contains(encounterId)) errors.Add(new ContentError(path, $"Reputation reward references unknown encounter '{encounterId}'."));
            else reputation.Add(encounterId, amount);
        }
        if (definition.VictoryEncounterId is not null && !encounterIds.Contains(definition.VictoryEncounterId))
            errors.Add(new ContentError(path, $"Victory encounter '{definition.VictoryEncounterId}' is unknown."));
        if (!string.IsNullOrWhiteSpace(definition.VictoryQuestId) && !questIds.Contains(definition.VictoryQuestId))
            errors.Add(new ContentError(path, $"Victory quest '{definition.VictoryQuestId}' is unknown."));
        var victoryIds = definition.VictoryEncounterIds ?? [];
        if (victoryIds.Distinct(StringComparer.Ordinal).Count() != victoryIds.Count)
            errors.Add(new ContentError(path, "Victory encounter ids must be unique."));
        foreach (var victoryId in victoryIds)
            if (string.IsNullOrWhiteSpace(victoryId) || !encounterIds.Contains(victoryId))
                errors.Add(new ContentError(path, $"Victory encounter '{victoryId}' is unknown."));
        var validVictoryIds = victoryIds.Where(id => !string.IsNullOrWhiteSpace(id) && encounterIds.Contains(id))
            .Distinct(StringComparer.Ordinal).ToArray();
        var validVictoryEncounterId = !string.IsNullOrWhiteSpace(definition.VictoryEncounterId) &&
            encounterIds.Contains(definition.VictoryEncounterId) ? definition.VictoryEncounterId : null;

        var allRequirements = encounterRequirements.Values.Concat(recruitmentRequirements.Values)
            .Concat(questRequirements.Values).Concat(choiceUnlockRequirements.Values)
            .Concat(unlockRevocationRequirements.Values);
        foreach (var requirement in allRequirements.Where(requirement => requirement.ChoiceId is not null))
            if (requirement.QuestId is null || !quests.Any(entry => entry.Quest.Id == requirement.QuestId &&
                    entry.Quest.GetChoice(requirement.ChoiceId!) is not null))
                errors.Add(new ContentError(path, $"Progression references unknown choice '{requirement.QuestId}/{requirement.ChoiceId}'."));
        foreach (var (id, requirement) in choiceUnlockRequirements)
            if (requirement.QuestId is null || requirement.ChoiceId is null)
                errors.Add(new ContentError(path, $"Choice unlock '{id}' must require a quest and choice id."));
        return new CampaignProgressionRules(encounterRequirements, recruitmentRequirements, unlocks, reputation,
            validVictoryEncounterId, definition.DefeatOnArmyWipe, alternatives,
            questRequirements, choiceUnlockRequirements, validVictoryIds, unlockRevocationRequirements,
            definition.VictoryQuestId);
    }

    private static bool IsDefinedUnlock(CampaignProgressionRules progression, string unlockId) =>
        progression.UnlockEncounterIds.ContainsKey(unlockId) ||
        progression.UnlockEncounterOptions.ContainsKey(unlockId) ||
        progression.ChoiceUnlockRequirements.ContainsKey(unlockId);

    private static string? ResolveSafetyFactionId(CampaignDocument campaign, EncounterDocument encounter)
    {
        var encounterRequirement = campaign.Progression?.Encounters?.GetValueOrDefault(encounter.Id ?? string.Empty);
        var requiredFaction = FindChoiceFaction(campaign.Quests, encounterRequirement?.QuestId,
            encounterRequirement?.ChoiceId);
        if (requiredFaction is not null) return requiredFaction;

        var questRequirement = encounterRequirement?.QuestId is { } questId
            ? campaign.Progression?.Quests?.GetValueOrDefault(questId)
            : null;
        requiredFaction = FindChoiceFaction(campaign.Quests, questRequirement?.QuestId, questRequirement?.ChoiceId);
        return requiredFaction ?? campaign.PlayerFactionId;
    }

    private static string? FindChoiceFaction(IReadOnlyList<QuestDocument?>? quests, string? questId,
        string? choiceId)
    {
        if (string.IsNullOrWhiteSpace(questId) || string.IsNullOrWhiteSpace(choiceId)) return null;
        var quest = quests?.FirstOrDefault(candidate => candidate?.Id == questId);
        return quest?.Choices?.FirstOrDefault(choice => choice?.Id == choiceId)?.FactionId;
    }

    private static Dictionary<string, CampaignAccessRequirement> BuildRequirements(
        Dictionary<string, AccessRequirementDocument?>? source, HashSet<string> validActionIds,
        HashSet<string> validEncounterIds, HashSet<string> validQuestIds, HashSet<string> validUnlockIds,
        string actionName, string path, ICollection<ContentError> errors, bool allowRequiredUnlocks = true)
    {
        var result = new Dictionary<string, CampaignAccessRequirement>(StringComparer.Ordinal);
        foreach (var (id, requirement) in source ?? new Dictionary<string, AccessRequirementDocument?>())
        {
            if (string.IsNullOrWhiteSpace(id) || !validActionIds.Contains(id) || requirement is null)
            {
                errors.Add(new ContentError(path, $"Progression references an unknown {actionName} '{id}'."));
                continue;
            }
            var required = requirement.RequiredEncounterIds ?? [];
            var requiredUnlocks = requirement.RequiredUnlockIds ?? [];
            if (!allowRequiredUnlocks && requiredUnlocks.Count > 0 ||
                required.Any(id => string.IsNullOrWhiteSpace(id) || !validEncounterIds.Contains(id)) ||
                requiredUnlocks.Any(id => string.IsNullOrWhiteSpace(id) || !validUnlockIds.Contains(id)) ||
                requirement.QuestId is not null && !validQuestIds.Contains(requirement.QuestId) ||
                requirement.ChoiceId is not null && string.IsNullOrWhiteSpace(requirement.QuestId))
            {
                errors.Add(new ContentError(path, !allowRequiredUnlocks && requiredUnlocks.Count > 0
                    ? $"{actionName} '{id}' cannot depend on another unlock."
                    : $"Progression requirement for '{id}' is invalid."));
                continue;
            }
            result.Add(id, new CampaignAccessRequirement(required, requirement.QuestId, requirement.ChoiceId,
                requiredUnlocks));
        }
        return result;
    }

    private static QuestDialogue? LoadQuestDialogue(DialogueDocument? document, string questId,
        string path, ICollection<ContentError> errors)
    {
        if (document is null) return null;
        var initialErrorCount = errors.Count;
        if (string.IsNullOrWhiteSpace(document.BackgroundKey))
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue requires backgroundKey."));

        var participants = new List<DialogueParticipant>();
        var participantIds = new HashSet<string>(StringComparer.Ordinal);
        var participantArrivalLines = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var participant in document.Participants ?? [])
        {
            if (participant is null || string.IsNullOrWhiteSpace(participant.Id) ||
                string.IsNullOrWhiteSpace(participant.Name) || string.IsNullOrWhiteSpace(participant.PortraitKey) ||
                participant.VisibleFromLine < 0 || participant.VisibleFromLine >= (document.Lines?.Count ?? 0))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue participants require id, name, portraitKey, and a visibleFromLine within the dialogue."));
                continue;
            }
            var participantId = participant.Id.Trim();
            if (!participantIds.Add(participantId))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue contains duplicate participant id '{participantId}'."));
                continue;
            }
            participantArrivalLines.Add(participantId, participant.VisibleFromLine);
            participants.Add(new DialogueParticipant(participantId, participant.Name,
                participant.PortraitKey, participant.VisibleFromLine, participant.ActorSpriteKey ?? string.Empty,
                participant.AvatarKey ?? string.Empty));
        }
        if ((document.Participants?.Count ?? 0) > MaxDialogueParticipants)
            errors.Add(new ContentError(path,
                $"Quest '{questId}' dialogue supports at most {MaxDialogueParticipants} participants."));
        if (participants.Count == 0)
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue must define at least one participant."));
        var stageSpriteCount = participants.Count(participant => !string.IsNullOrWhiteSpace(participant.ActorSpriteKey));
        if (stageSpriteCount > 0 && stageSpriteCount != participants.Count)
            errors.Add(new ContentError(path,
                $"Quest '{questId}' dialogue must define actorSpriteKey for every participant or omit it for all."));
        // The choir shares the rear of Morwen's stage slot.
        var hasChoir = participants.Any(p => p.Id == "choir" && p.ActorSpriteKey == "vn.actor.choir")
            && participants.Any(p => p.Id == "morwen");
        if (stageSpriteCount > 0 && participants.Count > (hasChoir ? 4 : 3))
            errors.Add(new ContentError(path,
                $"Quest '{questId}' visual-novel actor sprites support at most 3 participants."));

        var lines = new List<DialogueLine>();
        var lineIndex = 0;
        foreach (var line in document.Lines ?? [])
        {
            if (line is null || string.IsNullOrWhiteSpace(line.SpeakerId) || string.IsNullOrWhiteSpace(line.Text))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue lines require speakerId and text."));
                lineIndex++;
                continue;
            }
            var speakerId = line.SpeakerId.Trim();
            if (!participantIds.Contains(speakerId))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue line references unknown speaker '{line.SpeakerId}'."));
                lineIndex++;
                continue;
            }
            if (participantArrivalLines[speakerId] > lineIndex)
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue speaker '{line.SpeakerId}' appears after their first line."));
                lineIndex++;
                continue;
            }
            lines.Add(new DialogueLine(speakerId, line.Text));
            lineIndex++;
        }
        if (lines.Count == 0)
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue must define at least one line."));

        if (errors.Count != initialErrorCount || string.IsNullOrWhiteSpace(document.BackgroundKey) ||
            participants.Count == 0 || lines.Count == 0)
            return null;
        return new QuestDialogue(document.BackgroundKey, participants, lines,
            document.StageBackgroundKey ?? string.Empty);
    }

    private static void Require(string? value, string field, string path, ICollection<ContentError> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add(new ContentError(path, $"Required field '{field}' is missing or empty."));
    }

    private static CampaignLoadResult Failed(string path, string message, long? line = null, long? column = null) =>
        new(false, null, new[] { new ContentError(path, message, line, column) });

    private sealed class CampaignDocument
    {
        public string? Id { get; init; }
        public int ContentVersion { get; init; }
        public string? Name { get; init; }
        public string? Description { get; init; }
        public string? PlayerFactionId { get; init; }
        public string? EnemyFactionId { get; init; }
        public string? MapFile { get; init; }
        public HeroDocument? Hero { get; init; }
        public List<RecruitmentDocument?>? Recruitment { get; init; }
        public List<RecruitmentSiteDocument?>? RecruitmentSites { get; init; }
        public List<QuestDocument?>? Quests { get; init; }
        public List<EncounterDocument?>? Encounters { get; init; }
        public List<EncounterTroopDocument?>? StartingArmy { get; init; }
        public ProgressionDocument? Progression { get; init; }
    }
    private sealed class HeroDocument { public string? Id { get; init; } public string? Name { get; init; } public int? StartingGold { get; init; } }
    private sealed class EncounterDocument
    {
        public string? Id { get; init; }
        public string? PointOfInterestId { get; init; }
        public string? Name { get; init; }
        public int? Seed { get; init; }
        public List<EncounterTroopDocument?>? EnemyArmy { get; init; }
        public int? GoldReward { get; init; }
        public int? ExperienceReward { get; init; }
        public bool GoldFromEnemyLosses { get; init; }
        public string? EnemyFactionId { get; init; }
        public string? BattlefieldId { get; init; }
        public List<EncounterTroopDocument?>? SafetyArmy { get; init; }
    }
    private sealed class EncounterTroopDocument { public string? UnitId { get; init; } public int? Count { get; init; } }
    private sealed class RecruitmentDocument
    {
        public string? UnitId { get; init; }
        public int? StartingStock { get; init; }
        public int? UnitCost { get; init; }
    }
    private sealed class RecruitmentSiteDocument
    {
        public string? Id { get; init; }
        public string? PointOfInterestId { get; init; }
        public string? FactionId { get; init; }
        public bool AllowForeignUnits { get; init; }
        public int IntroducedInContentVersion { get; init; }
        public List<RecruitmentDocument?>? Offers { get; init; }
    }
    private sealed class QuestDocument
    {
        public string? Id { get; init; }
        public string? Title { get; init; }
        public string? PointOfInterestId { get; init; }
        public string? Narrative { get; init; }
        public bool IsOptional { get; init; }
        public DialogueDocument? Dialogue { get; init; }
        public List<ChoiceDocument?>? Choices { get; init; }
    }
    private sealed class DialogueDocument
    {
        public string? BackgroundKey { get; init; }
        public string? StageBackgroundKey { get; init; }
        public List<DialogueParticipantDocument?>? Participants { get; init; }
        public List<DialogueLineDocument?>? Lines { get; init; }
    }
    private sealed class DialogueParticipantDocument
    {
        public string? Id { get; init; }
        public string? Name { get; init; }
        public string? PortraitKey { get; init; }
        public string? ActorSpriteKey { get; init; }
        public string? AvatarKey { get; init; }
        public int VisibleFromLine { get; init; }
    }
    private sealed class DialogueLineDocument
    {
        public string? SpeakerId { get; init; }
        public string? Text { get; init; }
    }
    private sealed class ChoiceDocument
    {
        public string? Id { get; init; }
        public string? Description { get; init; }
        public int GoldChange { get; init; }
        public int ReputationChange { get; init; }
        public string? FactionId { get; init; }
        public List<EncounterTroopDocument?>? ReplacementArmy { get; init; }
        public List<EncounterTroopDocument?>? GrantedArmy { get; init; }
    }
    private sealed class ProgressionDocument
    {
        public Dictionary<string, AccessRequirementDocument?>? Encounters { get; init; }
        public Dictionary<string, AccessRequirementDocument?>? RecruitmentSites { get; init; }
        public Dictionary<string, AccessRequirementDocument?>? Quests { get; init; }
        public Dictionary<string, AccessRequirementDocument?>? ChoiceUnlocks { get; init; }
        public Dictionary<string, AccessRequirementDocument?>? UnlockRevocations { get; init; }
        public Dictionary<string, string?>? UnlockEncounterIds { get; init; }
        public Dictionary<string, List<string>?>? UnlockEncounterOptions { get; init; }
        public Dictionary<string, int>? ReputationRewards { get; init; }
        public string? VictoryEncounterId { get; init; }
        public string? VictoryQuestId { get; init; }
        public List<string>? VictoryEncounterIds { get; init; }
        public bool DefeatOnArmyWipe { get; init; }
    }
    private sealed class AccessRequirementDocument
    {
        public List<string>? RequiredEncounterIds { get; init; }
        public List<string>? RequiredUnlockIds { get; init; }
        public string? QuestId { get; init; }
        public string? ChoiceId { get; init; }
    }
}
