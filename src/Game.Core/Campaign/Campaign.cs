using System.Collections.ObjectModel;
using Game.Core.Characters;
using Game.Core.Geometry;
using Game.Core.Economy;
using Game.Core.Persistence;
using Game.Core.World;
using Game.Core.Content;
using Game.Core.Combat;
using Game.Core.Combat.Generation;
using Game.Core.Navigation;

namespace Game.Core.Campaigns;

/// <summary>Tracks completed quests and applies their selected rewards to the campaign hero.</summary>
public sealed class Campaign
{
    private readonly Dictionary<string, Quest> _quests;
    private readonly HashSet<string> _completedQuestIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _selectedChoiceIds = new(StringComparer.Ordinal);
    private readonly ReadOnlyCollection<Quest> _questView;
    private readonly Dictionary<string, RecruitmentSite> _recruitmentSites;
    private readonly ReadOnlyCollection<RecruitmentSite> _recruitmentSiteView;
    private readonly ReadOnlyCollection<CampaignEncounter> _encounters;
    private readonly HashSet<string> _completedEncounterIds = new(StringComparer.Ordinal);
    private readonly CampaignProgressionRules _progression;
    private readonly string? _startingFactionId;
    private readonly bool _hasNonEmptyStartingArmy;
    private readonly WorldMap? _worldMap;
    private readonly int _contentVersion;
    private int _progressionContentVersion;
    private CampaignBattle? _activeEncounter;

    public int CompletedBattleCount { get; private set; }
    public bool UsedEmergencySupply { get; private set; }
    public bool IsNight => CompletedBattleCount / 2 % 2 == 1;

    public Hero Hero { get; }
    public string? InheritedEdricEnding { get; private set; }
    public bool CanAccessQuest(string questId) => !IsDefeated && !IsVictory &&
        !string.IsNullOrWhiteSpace(questId) && _quests.ContainsKey(questId) &&
        (!IsFinalePending || questId == _progression.VictoryQuestId) &&
        Meets(_progression.QuestRequirements.GetValueOrDefault(questId));
    public IReadOnlyList<Quest> Quests => _questView;
    public IReadOnlySet<string> CompletedQuestIds => _completedQuestIds.ToHashSet(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, string> SelectedChoiceIds =>
        new Dictionary<string, string>(_selectedChoiceIds, StringComparer.Ordinal);
    public IReadOnlyList<RecruitmentSite> RecruitmentSites => _recruitmentSiteView;
    public IReadOnlyList<CampaignEncounter> Encounters => _encounters;
    public IReadOnlySet<string> CompletedEncounterIds => _completedEncounterIds.ToHashSet(StringComparer.Ordinal);
    public bool IsVictory => _completedEncounterIds.Any(_progression.VictoryEncounterIds.Contains) &&
        (_progression.VictoryQuestId is null || _completedQuestIds.Contains(_progression.VictoryQuestId));
    public bool IsFinalePending => _progression.VictoryQuestId is not null &&
        _completedEncounterIds.Any(_progression.VictoryEncounterIds.Contains) && !IsVictory;
    public bool IsDefeated { get; private set; }
    public bool IsUnlocked(string unlockId) => !string.IsNullOrWhiteSpace(unlockId) && !IsUnlockRevoked(unlockId) &&
        ((_progression.UnlockEncounterIds.TryGetValue(unlockId, out var encounterId) &&
          _completedEncounterIds.Contains(encounterId)) ||
         (_progression.UnlockEncounterOptions.TryGetValue(unlockId, out var encounterOptions) &&
          encounterOptions.Any(_completedEncounterIds.Contains)) ||
         (_progression.ChoiceUnlockRequirements.TryGetValue(unlockId, out var choiceUnlock) &&
          Meets(choiceUnlock)));
    private bool IsUnlockRevoked(string unlockId) =>
        _progression.UnlockRevocationRequirements.TryGetValue(unlockId, out var requirement) &&
        requirement.QuestId is not null && requirement.ChoiceId is not null &&
        _selectedChoiceIds.TryGetValue(requirement.QuestId, out var selected) && selected == requirement.ChoiceId;
    public bool CanAccessEncounter(string encounterId) => !IsDefeated && !IsVictory && !IsFinalePending &&
        !_completedEncounterIds.Contains(encounterId) &&
        _encounters.Any(encounter => encounter.Id == encounterId) &&
        Meets(_progression.EncounterRequirements.GetValueOrDefault(encounterId));
    public bool IsEncounterBlockedByChoice(string encounterId)
    {
        if (!_progression.EncounterRequirements.TryGetValue(encounterId, out var requirement) ||
            requirement.QuestId is null || requirement.ChoiceId is null ||
            !_selectedChoiceIds.TryGetValue(requirement.QuestId, out var selectedChoice))
            return false;
        return selectedChoice != requirement.ChoiceId;
    }
    public bool CanAccessRecruitmentSite(string siteId)
    {
        if (IsDefeated || IsVictory || IsFinalePending || !_recruitmentSites.TryGetValue(siteId, out var site) ||
            Hero.FactionId != _startingFactionId && site.AllowForeignUnits ||
            site.FactionId is not null && site.FactionId != Hero.FactionId && !site.AllowForeignUnits)
            return false;
        return Meets(_progression.RecruitmentRequirements.GetValueOrDefault(siteId));
    }

    public BattleMap CreateTravelMap(WorldMap map, HexCoord currentPosition)
    {
        ArgumentNullException.ThrowIfNull(map);
        var markedLocations = map.PointsOfInterest.Select(point => point.Coordinate).ToHashSet();
        var tiles = map.Tiles.Select(tile => new BattleTile(tile.Coordinate, tile.Height,
            tile.IsPassable &&
            (tile.IsRoad || markedLocations.Contains(tile.Coordinate) || tile.Coordinate == currentPosition) &&
            (tile.Coordinate == currentPosition || tile.RequiredUnlock is null || IsUnlocked(tile.RequiredUnlock))));
        return new BattleMap(tiles);
    }

    public WorldPointOfInterest? FindEncounterPointAt(WorldMap map, HexCoord coordinate)
    {
        ArgumentNullException.ThrowIfNull(map);
        var candidates = map.PointsOfInterest
            .Where(point => point.Coordinate == coordinate)
            .Select(point => (Point: point, Encounter: _encounters.FirstOrDefault(encounter =>
                encounter.PointOfInterestId == point.Id)))
            .Where(candidate => candidate.Encounter is not null)
            .ToArray();

        return candidates.FirstOrDefault(candidate => CanAccessEncounter(candidate.Encounter!.Id)).Point ??
               candidates.FirstOrDefault().Point;
    }

    public bool TryGetRecruitmentSiteAt(WorldPointOfInterest point, HexCoord heroPosition,
        out RecruitmentSite? site)
    {
        ArgumentNullException.ThrowIfNull(point);
        site = null;
        if (!point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase) ||
            point.Coordinate != heroPosition || string.IsNullOrWhiteSpace(point.RecruitmentSiteId))
            return false;

        site = CanAccessRecruitmentSite(point.RecruitmentSiteId)
            ? _recruitmentSites.GetValueOrDefault(point.RecruitmentSiteId) : null;
        return site is not null;
    }

    public Campaign(Hero hero, IEnumerable<Quest> quests, IEnumerable<RecruitmentSite>? recruitmentSites = null,
        IEnumerable<CampaignEncounter>? encounters = null, CampaignProgressionRules? progression = null,
        WorldMap? worldMap = null, int contentVersion = 0, string? inheritedEdricEnding = null)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(quests);
        if (contentVersion < 0) throw new ArgumentOutOfRangeException(nameof(contentVersion));
        _contentVersion = contentVersion;
        _progressionContentVersion = contentVersion;
        Hero = hero;
        InheritedEdricEnding = inheritedEdricEnding;
        _quests = new Dictionary<string, Quest>(StringComparer.Ordinal);
        foreach (var quest in quests)
        {
            ArgumentNullException.ThrowIfNull(quest);
            if (!_quests.TryAdd(quest.Id, quest))
            {
                throw new ArgumentException($"Campaign contains duplicate quest id '{quest.Id}'.", nameof(quests));
            }
        }

        _questView = Array.AsReadOnly(_quests.Values.ToArray());
        _recruitmentSites = new Dictionary<string, RecruitmentSite>(StringComparer.Ordinal);
        foreach (var site in recruitmentSites ?? [])
        {
            ArgumentNullException.ThrowIfNull(site);
            if (!_recruitmentSites.TryAdd(site.Id, site))
                throw new ArgumentException($"Campaign contains duplicate recruitment site id '{site.Id}'.", nameof(recruitmentSites));
        }
        _recruitmentSiteView = Array.AsReadOnly(_recruitmentSites.Values.ToArray());
        var encounterArray = (encounters ?? []).ToArray();
        if (encounterArray.Any(encounter => encounter is null) ||
            encounterArray.Select(encounter => encounter.Id).Distinct(StringComparer.Ordinal).Count() != encounterArray.Length ||
            encounterArray.Select(encounter => encounter.PointOfInterestId).Distinct(StringComparer.Ordinal).Count() != encounterArray.Length)
            throw new ArgumentException("Campaign encounters require unique ids and world points.", nameof(encounters));
        _encounters = Array.AsReadOnly(encounterArray);
        _progression = progression ?? new CampaignProgressionRules();
        _startingFactionId = hero.FactionId;
        _hasNonEmptyStartingArmy = hero.Army.Stacks.Count > 0;
        _worldMap = worldMap;
    }

    public EncounterSupplyResult EnsureEncounterSafetySupply(string encounterId, UnitCatalog catalog,
        HexCoord? heroPosition = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var preview = PreviewEncounterSafetySupply(encounterId, catalog, heroPosition);
        if (!preview.Success) return new(false, false, preview.Message);
        if (!preview.WillSupply) return new(true, false, preview.Message);
        if (!Hero.Army.TryReplace(preview.Army.Select(troop => new TroopStack(troop.UnitTypeId, troop.Count))))
            return new(false, false, "The encounter safety army could not be applied.");
        UsedEmergencySupply = true;
        return new(true, true, "Emergency supplies were added to the army.");
    }

    public EncounterSafetyPreview PreviewEncounterSafetySupply(string encounterId, UnitCatalog catalog,
        HexCoord? heroPosition = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var currentArmy = Hero.Army.Stacks.Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count)).ToArray();
        if (_activeEncounter is not null)
            return new(false, false, "Emergency supplies cannot be issued during an encounter.", currentArmy);
        var encounter = _encounters.FirstOrDefault(candidate => candidate.Id == encounterId);
        if (encounter is null || !CanAccessEncounter(encounterId))
            return new(false, false, "The encounter is not available for emergency supplies.", currentArmy);
        if (encounter.SafetyArmy.Count == 0)
            return new(true, false, "This encounter does not require emergency supplies.", currentArmy);
        if (Hero.Army.Stacks.Count == 0)
            return new(false, false, "Emergency supplies cannot restore an empty army.", currentArmy);
        if (HasAccessibleAffordableRecruitment(catalog, heroPosition))
            return new(true, false, "Affordable recruitment is available.", currentArmy);

        var stacks = currentArmy.Select(stack => (stack.UnitTypeId, stack.Count)).ToList();
        foreach (var target in encounter.SafetyArmy)
        {
            var unit = catalog.Get(target.UnitTypeId);
            if (unit is null || unit.FactionId != Hero.FactionId ||
                (long)target.Count * unit.HitPoints > int.MaxValue)
                return new(false, false, $"Safety stack '{target.UnitTypeId}' is invalid for this army.", currentArmy);

            var index = stacks.FindIndex(stack => stack.UnitTypeId == target.UnitTypeId);
            if (index >= 0)
            {
                if (stacks[index].Count < target.Count)
                    stacks[index] = (target.UnitTypeId, target.Count);
            }
            else
            {
                stacks.Add((target.UnitTypeId, target.Count));
            }
        }

        if (stacks.Count > Army.MaximumStacks)
            return new(false, false, "The army cannot accept the configured safety stacks.", currentArmy);
        var resultArmy = Array.AsReadOnly(stacks.Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count)).ToArray());
        var willSupply = !stacks.SequenceEqual(currentArmy.Select(stack => (stack.UnitTypeId, stack.Count)));
        var currentCounts = currentArmy.ToDictionary(stack => stack.UnitTypeId, stack => stack.Count,
            StringComparer.Ordinal);
        var addedTroops = resultArmy.Select(stack => (stack.UnitTypeId,
                Count: Math.Max(0, stack.Count - currentCounts.GetValueOrDefault(stack.UnitTypeId))))
            .Where(stack => stack.Count > 0)
            .Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count)).ToArray();
        return new(true, willSupply,
            willSupply ? "Emergency supplies will be added before this battle." : "The army meets this encounter's safety minimum.",
            resultArmy, Array.AsReadOnly(addedTroops));
    }

    public EncounterStartResult TryStartEncounter(WorldPointOfInterest point, HexCoord heroPosition, UnitCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(point);
        ArgumentNullException.ThrowIfNull(catalog);
        if (_activeEncounter is not null)
            return new(false, "Another encounter is already active.");
        var encounter = _encounters.FirstOrDefault(candidate => candidate.PointOfInterestId == point.Id);
        if (point.Coordinate != heroPosition || encounter is null)
            return new(false, "The hero must reach the encounter's world point.");
        if (_completedEncounterIds.Contains(encounter.Id))
            return new(false, "This encounter is already completed.");
        if (!CanAccessEncounter(encounter.Id))
            return new(false, "This encounter is locked by campaign progress.");
        var supply = EnsureEncounterSafetySupply(encounter.Id, catalog, heroPosition);
        if (!supply.Success)
            return new(false, supply.Message);
        if (Hero.Army.Stacks.Count == 0)
            return new(false, "Recruit an army before starting this encounter.");

        var startingArmy = Array.AsReadOnly(Hero.Army.Stacks.Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count)).ToArray());
        var allTroops = startingArmy.Concat(encounter.EnemyArmy);
        foreach (var troop in allTroops)
        {
            var definition = catalog.Get(troop.UnitTypeId);
            if (definition is null || definition.HitPoints <= 0 || definition.Damage <= 0 || definition.Speed <= 0 ||
                definition.Movement < 0 || definition.Range <= 0 || !Enum.IsDefined(definition.Ability) ||
                (long)troop.Count * definition.HitPoints > int.MaxValue)
                return new(false, $"Unit type '{troop.UnitTypeId}' has missing or invalid battle values.");
        }

        var field = encounter.BattlefieldId switch
        {
            null or "generated" => new BattlefieldGenerator().Generate(encounter.Seed),
            "mountain-outpost" => MountainOutpostBattlefield.Create(encounter.Seed),
            _ => null
        };
        if (field is null)
            return new(false, $"Unknown battlefield '{encounter.BattlefieldId}'.");
        var units = Deploy(startingArmy, BattleSide.Player).Concat(Deploy(encounter.EnemyArmy, BattleSide.Enemy));
        var battle = new Battle(field.Map, units, new Random(encounter.Seed));
        var enemyCosts = encounter.EnemyArmy.Select(stack => stack.UnitTypeId).Distinct(StringComparer.Ordinal)
            .ToDictionary(unitId => unitId, unitId => catalog.Get(unitId)!.RecruitmentCost, StringComparer.Ordinal);
        _activeEncounter = new CampaignBattle(this, encounter, field, battle, startingArmy, enemyCosts);
        return new(true, supply.Supplied ? "Encounter started. Emergency supplies were added." : "Encounter started.", _activeEncounter);

        IEnumerable<BattleUnit> Deploy(IReadOnlyList<EncounterTroop> troops, BattleSide side)
        {
            (int Column, int Row)[] positions = side == BattleSide.Player
                ? [(1, 1), (2, 2), (1, 3), (2, 5), (1, 6)]
                : [(10, 1), (9, 2), (10, 3), (9, 5), (10, 6)];
            if (field.IsMountainOutpost)
                positions = side == BattleSide.Player
                    ? [(3, 2), (3, 3), (3, 4), (2, 5), (2, 6)]
                    : [(5, 5), (7, 6), (9, 1), (10, 3), (10, 6)];
            for (var i = 0; i < troops.Count; i++)
            {
                var troop = troops[i];
                var definition = catalog.Get(troop.UnitTypeId)!;
                var (deploymentColumn, row) = positions[i];
                yield return new BattleUnit($"{side}:{i}", side, new HexCoord(deploymentColumn - row / 2, row), troop.Count,
                    definition.HitPoints, definition.Damage, definition.Speed, definition.Movement, definition.Range,
                    definition.IsRanged, ability: definition.Ability, unitTypeId: definition.Id);
            }
        }
    }

    private bool HasAccessibleAffordableRecruitment(UnitCatalog catalog, HexCoord? heroPosition)
    {
        var economy = new EconomyRules();
        AdventurePathfinder? pathfinder = null;
        MapPosition? from = null;
        if (_worldMap?.Navigation is { } navigation && heroPosition is { } position)
        {
            var currentPoint = _worldMap.PointsOfInterest.FirstOrDefault(point => point.Coordinate == position);
            if (currentPoint is not null && navigation.Points.TryGetValue(currentPoint.Id, out var current))
            {
                pathfinder = new AdventurePathfinder(new AdventureSurface(navigation, IsUnlocked));
                from = current;
            }
        }

        foreach (var site in _recruitmentSites.Values)
        {
            if (!CanAccessRecruitmentSite(site.Id)) continue;
            if (pathfinder is not null && from is { } start)
            {
                var point = _worldMap!.PointsOfInterest.FirstOrDefault(candidate =>
                    candidate.RecruitmentSiteId == site.Id);
                if (point is null || !_worldMap.Navigation!.Points.TryGetValue(point.Id, out var target) ||
                    !pathfinder.FindPath(start, target).IsReachable)
                    continue;
            }
            foreach (var offer in site.Offers)
            {
                var definition = catalog.Get(offer.UnitTypeId);
                var price = economy.GetAdjustedUnitCost(Hero, site, offer);
                if (offer.RemainingStock > 0 && price is { } unitCost && Hero.Gold >= unitCost &&
                    definition is not null && definition.FactionId == Hero.FactionId &&
                    Hero.Army.CanAdd(offer.UnitTypeId, 1))
                    return true;
            }
        }
        return false;
    }

    public EncounterResolution ResolveEncounter(CampaignBattle session)
    {
        if (session is null || !ReferenceEquals(session.Owner, this) || !ReferenceEquals(_activeEncounter, session))
            return new(false, "This encounter session is stale or belongs to another campaign.");
        if (!session.Battle.IsFinished)
            return new(false, "Finish the battle before resolving this encounter.");
        if (!session.StartingArmy.SequenceEqual(Hero.Army.Stacks.Select(stack => new EncounterTroop(stack.UnitTypeId, stack.Count))))
            return new(false, "The campaign army changed during this encounter.");

        if (CompletedBattleCount == int.MaxValue)
            return new(false, "The battle counter reached its limit.");
        var victory = session.Battle.Winner == BattleSide.Player;
        var gold = victory ? session.Encounter.GoldReward : 0;
        if (victory && session.Encounter.GoldFromEnemyLosses)
        {
            long enemyLossValue = 0;
            foreach (var loss in session.Battle.GetDefeatedOriginalStacks(BattleSide.Enemy))
                enemyLossValue += (long)loss.Count * session.EnemyUnitCosts.GetValueOrDefault(loss.UnitTypeId);
            var lossGold = enemyLossValue / 2;
            if (lossGold > int.MaxValue - gold)
                return new(false, "Encounter gold reward exceeds the campaign resource limit.");
            gold += (int)lossGold;
        }
        var experience = victory ? session.Encounter.ExperienceReward : 0;
        if ((long)Hero.Gold + gold > int.MaxValue || !Hero.CanGainExperience(experience))
            return new(false, "The encounter rewards exceed the hero's resource limits.");
        var survivors = session.Battle.GetOutcome().SurvivingPlayerStacks;
        if (!Hero.Army.TryReplace(survivors.Select(stack => new TroopStack(stack.UnitTypeId, stack.Count))))
            return new(false, "The battle survivors cannot form a valid campaign army.");
        Hero.TryChangeGold(gold);
        Hero.GainExperience(experience);
        if (victory)
        {
            _completedEncounterIds.Add(session.Encounter.Id);
            if (_progression.EncounterReputationRewards.TryGetValue(session.Encounter.Id, out var reputation))
                Hero.ChangeReputation(reputation);
            if (_progression.DefeatOnArmyWipe && Hero.Army.Stacks.Count == 0 &&
                !_progression.VictoryEncounterIds.Contains(session.Encounter.Id))
                IsDefeated = true;
        }
        else if (_progression.DefeatOnArmyWipe && Hero.Army.Stacks.Count == 0)
            IsDefeated = true;
        CompletedBattleCount++;
        foreach (var site in _recruitmentSites.Values) site.CompleteBattle();
        _activeEncounter = null;
        return new(true, victory ? "Encounter won." : "Encounter lost.", victory, gold, experience);
    }

    public IReadOnlyList<SavedRecruitmentStock> GetRecruitmentStockSnapshot() => Array.AsReadOnly(
        _recruitmentSites.Values.SelectMany(site => site.Offers.Select(offer =>
            new SavedRecruitmentStock(site.Id, offer.UnitTypeId, offer.RemainingStock, site.BattlesUntilRestock))).ToArray());

    public RecruitmentStockRestoreResult TryRestoreRecruitmentStock(IReadOnlyList<SavedRecruitmentStock> savedStocks)
    {
        if (savedStocks is null)
            return new RecruitmentStockRestoreResult(false, "Recruitment stock is required.");

        var expected = _recruitmentSites.Values.SelectMany(site => site.Offers.Select(offer =>
            (SiteId: site.Id, UnitId: offer.UnitTypeId, Offer: offer))).ToArray();
        if (savedStocks.Count != expected.Length)
            return new RecruitmentStockRestoreResult(false, "Saved recruitment stock is incomplete or contains unknown offers.");

        var values = new Dictionary<(string SiteId, string UnitId), int>();
        foreach (var saved in savedStocks)
        {
            if (saved is null || string.IsNullOrWhiteSpace(saved.SiteId) || string.IsNullOrWhiteSpace(saved.UnitId) ||
                !values.TryAdd((saved.SiteId, saved.UnitId), saved.RemainingStock))
                return new RecruitmentStockRestoreResult(false, "Saved recruitment stock contains duplicate or invalid keys.");
        }

        if (!ValidRestockTimers(savedStocks))
            return new(false, "Saved restock timers are invalid.");

        foreach (var (siteId, unitId, offer) in expected)
        {
            if (!values.TryGetValue((siteId, unitId), out var stock) || stock < 0 || stock > offer.StartingStock)
                return new RecruitmentStockRestoreResult(false, $"Saved stock for '{siteId}/{unitId}' is missing or outside its valid range.");
        }

        foreach (var (siteId, unitId, offer) in expected)
            offer.RestoreStock(values[(siteId, unitId)]);
        foreach (var group in savedStocks.GroupBy(stock => stock.SiteId))
            _recruitmentSites[group.Key].RestoreRestockTimer(group.First().BattlesUntilRestock);
        return new RecruitmentStockRestoreResult(true, "Recruitment stock restored.");
    }

    private static bool ValidRestockTimers(IReadOnlyList<SavedRecruitmentStock> stocks) =>
        stocks.All(stock => stock.BattlesUntilRestock is >= 0 and <= 3) &&
        stocks.GroupBy(stock => stock.SiteId).All(group =>
            group.Select(stock => stock.BattlesUntilRestock).Distinct().Count() == 1);

    public ChoiceResult ApplyChoice(string questId, string choiceId)
    {
        if (IsDefeated || IsVictory)
            return new ChoiceResult(false, "The campaign has ended.");
        if (_activeEncounter is not null)
            return new ChoiceResult(false, "A story choice cannot be made during an active encounter.");
        if (string.IsNullOrWhiteSpace(questId) || string.IsNullOrWhiteSpace(choiceId))
        {
            return new ChoiceResult(false, "A quest id and a choice id are required.");
        }

        if (!_quests.TryGetValue(questId, out var quest))
        {
            return new ChoiceResult(false, $"Quest '{questId}' was not found.");
        }

        if (!CanAccessQuest(questId))
            return new ChoiceResult(false, "This story choice is locked by campaign progress.");

        if (_completedQuestIds.Contains(questId))
        {
            return new ChoiceResult(false, $"Quest '{questId}' already has a selected choice.");
        }

        var choice = quest.GetChoice(choiceId);
        if (choice is null)
        {
            return new ChoiceResult(false, $"Choice '{choiceId}' was not found in quest '{questId}'.");
        }

        if (!Hero.CanChangeGold(choice.GoldChange))
        {
            return new ChoiceResult(false, "The hero does not have enough gold for this choice.");
        }

        if (choice.FactionId is not null && !Hero.CanChangeFactionAndArmy(choice.FactionId, choice.ReplacementArmy))
            return new ChoiceResult(false, "The campaign cannot apply this faction change safely.");
        if (choice.GrantedArmy.Count > 0 && !Hero.CanGrantArmy(choice.GrantedArmy))
            return new ChoiceResult(false, "The granted troops do not fit in the current army.");

        if (!Hero.TryChangeGold(choice.GoldChange))
            return new ChoiceResult(false, "The hero's resources changed before the choice could be applied.");
        if (choice.FactionId is not null && !Hero.TryChangeFactionAndArmy(choice.FactionId, choice.ReplacementArmy))
            return new ChoiceResult(false, "The campaign could not replace the army for this choice.");
        if (choice.GrantedArmy.Count > 0 && !Hero.TryGrantArmy(choice.GrantedArmy))
            return new ChoiceResult(false, "The campaign could not add the granted troops.");

        Hero.ChangeReputation(choice.ReputationChange);
        _completedQuestIds.Add(questId);
        _selectedChoiceIds.Add(questId, choiceId);
        return new ChoiceResult(true, "Choice applied.", choice);
    }

    public CampaignProgressSnapshot GetProgressSnapshot() => new(
        _completedEncounterIds.Order(StringComparer.Ordinal).ToArray(), IsDefeated);

    public CampaignSave CreateSave(string campaignId, string mapId, HexCoord heroPosition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        return new CampaignSave(campaignId, Hero.Id, Hero.Name, mapId, heroPosition, Hero.Gold,
            Hero.Reputation, Hero.Experience, Hero.Level, Hero.SkillPoints,
            Hero.Army.Stacks.Select(stack => new SavedTroopStack(stack.UnitTypeId, stack.Count)).ToArray(),
            _completedQuestIds.Order(StringComparer.Ordinal).ToArray(),
            _selectedChoiceIds.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new SavedQuestChoice(pair.Key, pair.Value)).ToArray(),
            Hero.Skills.Select(skill => skill.Id).ToArray(), Hero.Artifacts.Select(artifact => artifact.Id).ToArray())
        {
            CampaignContentVersion = _contentVersion,
            ProgressionContentVersion = _progressionContentVersion,
            RecruitmentStocks = GetRecruitmentStockSnapshot(),
            CompletedEncounterIds = _completedEncounterIds.Order(StringComparer.Ordinal).ToArray(),
            IsDefeated = IsDefeated,
            CompletedBattleCount = CompletedBattleCount,
            InheritedEdricEnding = InheritedEdricEnding,
            UsedEmergencySupply = UsedEmergencySupply
        };
    }

    public bool TryRestoreSave(CampaignSave save, string campaignId, string playerFactionId,
        WorldMap map, UnitCatalog units, out string error)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(units);
        error = "Campaign save restored.";
        if (save is null || save.CompletedEncounterIds is null || save.CompletedQuestIds is null ||
            save.SelectedChoices is null || save.RecruitmentStocks is null || save.Army is null ||
            save.SkillIds is null || save.ArtifactIds is null ||
            save.CampaignContentVersion < 0 || save.CampaignContentVersion > _contentVersion ||
            save.ProgressionContentVersion is < 0 ||
            save.ProgressionContentVersion is { } progressionVersion &&
                progressionVersion > save.CampaignContentVersion ||
            campaignId == "undead-01" && save.InheritedEdricEnding is not null &&
                save.InheritedEdricEnding is not ("raise-watch" or "stand-with-living") ||
            save.CampaignId != campaignId || save.HeroId != Hero.Id ||
            save.HeroName != Hero.Name || save.MapId != map.Id || save.SkillIds.Count != 0 || save.ArtifactIds.Count != 0)
            return Fail(out error, "Save belongs to another campaign or contains unsupported hero items.");

        var positionTile = map.GetTile(save.HeroPosition);
        if (positionTile is null || !positionTile.IsPassable)
            return Fail(out error, "Saved hero position is missing or impassable.");

        var completedEncounters = save.CompletedEncounterIds.ToHashSet(StringComparer.Ordinal);
        var savedProgressionVersion = save.ProgressionContentVersion ?? save.CampaignContentVersion;
        if (completedEncounters.Count != save.CompletedEncounterIds.Count ||
            completedEncounters.Any(id => !_encounters.Any(encounter => encounter.Id == id)))
            return Fail(out error, "Saved encounter progress contains unknown or duplicate ids.");
        if (save.SelectedChoices.Any(choice => choice is null || string.IsNullOrWhiteSpace(choice.QuestId) ||
                string.IsNullOrWhiteSpace(choice.ChoiceId)))
            return Fail(out error, "Saved quest choices contain empty ids.");
        var selectedChoices = save.SelectedChoices.GroupBy(choice => choice.QuestId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().ChoiceId, StringComparer.Ordinal);
        if (selectedChoices.Count != save.SelectedChoices.Count ||
            selectedChoices.Any(choice => !_quests.TryGetValue(choice.Key, out var quest) ||
                                          quest.GetChoice(choice.Value) is null) ||
            !save.CompletedQuestIds.Order(StringComparer.Ordinal)
                .SequenceEqual(selectedChoices.Keys.Order(StringComparer.Ordinal)))
            return Fail(out error, "Saved choices and completed quests do not match this campaign.");
        if (!HasReachableEncounterHistory(completedEncounters, selectedChoices,
                campaignId == "human-01" && savedProgressionVersion < 3))
            return Fail(out error, "Saved encounter progress violates campaign progression requirements.");
        if (save.IsDefeated && (!_progression.DefeatOnArmyWipe || save.Army.Count != 0))
            return Fail(out error, "Defeated save must belong to a campaign that ends on an army wipe and have no army.");
        if (save.CompletedEncounterIds.Count(id => _progression.VictoryEncounterIds.Contains(id)) > 1)
            return Fail(out error, "A campaign save cannot contain more than one completed victory encounter.");
        if (save.IsDefeated && _progression.VictoryEncounterIds.Any(completedEncounters.Contains))
            return Fail(out error, "A defeated save cannot also contain the campaign's victory encounter.");
        var factionChoices = selectedChoices.Select(pair => _quests[pair.Key].GetChoice(pair.Value)!)
            .Where(choice => choice.FactionId is not null).ToArray();
        if (factionChoices.Length > 1)
            return Fail(out error, "Saved choices contain more than one campaign faction transition.");
        if (_progression.DefeatOnArmyWipe && (_hasNonEmptyStartingArmy || factionChoices.Length > 0) &&
            !save.IsDefeated && save.Army.Count == 0)
            return Fail(out error, "A campaign save cannot have an empty army without a defeat state.");
        var resultingFactionId = factionChoices.SingleOrDefault()?.FactionId ?? _startingFactionId ?? playerFactionId;
        bool WasRecruitmentAvailable(RecruitmentSite site)
        {
            if (resultingFactionId != _startingFactionId && site.AllowForeignUnits)
                return false;
            if (site.FactionId is not null && site.FactionId != resultingFactionId && !site.AllowForeignUnits)
                return false;
            var requirement = _progression.RecruitmentRequirements.GetValueOrDefault(site.Id);
            return requirement is null || requirement.RequiredEncounterIds.All(completedEncounters.Contains) &&
                (requirement.RequiredUnlockIds?.All(IsUnlockedInSave) ?? true) &&
                (requirement.QuestId is null || selectedChoices.TryGetValue(requirement.QuestId, out var choice) &&
                    (requirement.ChoiceId is null || choice == requirement.ChoiceId));
        }
        if (save.Army.Any(stack => stack is null || units.Get(stack.UnitId) is not { } unit ||
                unit.FactionId != resultingFactionId && !_recruitmentSites.Values.Any(site =>
                    site.GetOffer(stack.UnitId) is not null && WasRecruitmentAvailable(site))))
            return Fail(out error, "Saved army contains unknown units or units from another faction.");
        if (save.SkillIds.Count != 0 || save.ArtifactIds.Count != 0)
            return Fail(out error, "This campaign build cannot restore skills or artifacts yet.");

        if (save.RecruitmentStocks.Any(stock => stock is null || string.IsNullOrWhiteSpace(stock.SiteId) ||
                string.IsNullOrWhiteSpace(stock.UnitId)))
            return Fail(out error, "Saved recruitment stock contains invalid keys.");
        if (!ValidRestockTimers(save.RecruitmentStocks) ||
            save.CompletedBattleCount is { } battleCount && battleCount < save.CompletedEncounterIds.Count)
            return Fail(out error, "Saved battle clock or restock timers are invalid.");
        IReadOnlyList<SavedRecruitmentStock> recruitmentStocks = save.RecruitmentStocks;
        SavedRecruitmentStock? relocatedKnightStock = null;
        SavedRecruitmentStock? relocatedVetalaStock = null;
        // Human content v2 moves the existing knight offer from the citadel to the
        // post-crossing Order site. Its stock and restock clock belong to that same
        // offer; preserving both avoids replenishing a depleted legacy shop for free.
        if (campaignId == "human-01" && _contentVersion >= 2 && save.CampaignContentVersion < 2 &&
            _recruitmentSites.ContainsKey("human-order-recruitment"))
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
        if (campaignId == "human-01" && _contentVersion >= 4 && save.CampaignContentVersion < 4 &&
            _recruitmentSites.ContainsKey("undead-nachzehrer-recruitment"))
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
        if (campaignId == "human-01" && _contentVersion >= 5 && save.CampaignContentVersion is >= 2 and < 5)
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
        var savedStocks = recruitmentStocks.GroupBy(stock => (stock.SiteId, stock.UnitId))
            .ToDictionary(group => group.Key, group => group.First().RemainingStock);
        var expectedStocks = _recruitmentSites.Values.SelectMany(site => site.Offers.Select(offer =>
            (Key: (site.Id, offer.UnitTypeId), Site: site, Offer: offer))).ToArray();
        var expectedStockKeys = expectedStocks.Select(stock => stock.Key).ToHashSet();
        if (savedStocks.Count != recruitmentStocks.Count ||
            savedStocks.Keys.Any(key => !expectedStockKeys.Contains(key)))
            return Fail(out error, "Saved recruitment stock is incomplete or outside its valid range.");
        foreach (var stock in expectedStocks)
            if (savedStocks.TryGetValue(stock.Key, out var remaining) &&
                (remaining < 0 || remaining > stock.Offer.StartingStock))
                return Fail(out error, "Saved recruitment stock is incomplete or outside its valid range.");

        var stocksForRestore = new List<SavedRecruitmentStock>(expectedStocks.Length);
        foreach (var site in _recruitmentSites.Values)
        {
            var siteOffers = site.Offers.Select(offer =>
                (Key: (site.Id, offer.UnitTypeId), Offer: offer)).ToArray();
            if (save.CampaignContentVersion < site.IntroducedInContentVersion)
            {
                if (recruitmentStocks.Any(stock => stock.SiteId == site.Id))
                    return Fail(out error, "Saved recruitment stock is incomplete or outside its valid range.");
                stocksForRestore.AddRange(siteOffers.Select(stock =>
                    relocatedVetalaStock is { } vetala && site.Id == vetala.SiteId &&
                        stock.Key.UnitTypeId == vetala.UnitId
                        ? vetala
                        : relocatedKnightStock is { } knight && site.Id == knight.SiteId
                        ? stock.Key.UnitTypeId == knight.UnitId
                            ? knight
                            : new SavedRecruitmentStock(stock.Key.Id, stock.Key.UnitTypeId,
                                stock.Offer.StartingStock, knight.BattlesUntilRestock)
                        : new SavedRecruitmentStock(stock.Key.Id, stock.Key.UnitTypeId, stock.Offer.StartingStock,
                            relocatedVetalaStock?.SiteId == site.Id ? relocatedVetalaStock.BattlesUntilRestock : 0)));
            }
            else
            {
                foreach (var stock in siteOffers)
                {
                    if (!recruitmentStocks.Any(saved => saved.SiteId == stock.Key.Id &&
                            saved.UnitId == stock.Key.UnitTypeId))
                        return Fail(out error, "Saved recruitment stock is incomplete or outside its valid range.");
                    stocksForRestore.Add(recruitmentStocks.Single(saved => saved.SiteId == stock.Key.Id &&
                        saved.UnitId == stock.Key.UnitTypeId));
                }
            }
        }
        if (!ValidRestockTimers(stocksForRestore))
            return Fail(out error, "Saved recruitment stock is incomplete or outside its valid range.");

        if (save.IsDefeated && save.Army.Count != 0)
            return Fail(out error, "Defeated save cannot contain a surviving army.");
        if (positionTile.RequiredUnlock is { } requiredUnlock && !IsUnlockedInSave(requiredUnlock))
            return Fail(out error, "Saved hero position is behind a locked route.");
        if (save.AdventurePosition is { } adventurePosition &&
            (map.Navigation is not { } navigation ||
             !new Game.Core.Navigation.AdventurePathfinder(new(navigation, IsUnlockedInSave))
                 .FindPath(navigation.Start, adventurePosition).IsReachable))
            return Fail(out error, "Saved adventure position is outside walkable areas or behind a locked route.");
        if (!Hero.TryRestoreCampaignState(save.Gold, save.Reputation, save.Experience, save.Level,
                save.SkillPoints, save.Army, resultingFactionId))
            return Fail(out error, "Saved hero resources or army are invalid.");
        if (!TryRestoreChoices(save.SelectedChoices) ||
            !TryRestoreProgress(new CampaignProgressSnapshot(save.CompletedEncounterIds, save.IsDefeated)) ||
            !TryRestoreRecruitmentStock(stocksForRestore).Success)
            return Fail(out error, "Campaign progress could not be restored.");

        InheritedEdricEnding = save.InheritedEdricEnding ?? InheritedEdricEnding;
        UsedEmergencySupply = save.UsedEmergencySupply;
        CompletedBattleCount = save.CompletedBattleCount ?? save.CompletedEncounterIds.Count;
        _progressionContentVersion = savedProgressionVersion;
        if (save.CompletedBattleCount is null)
            foreach (var site in _recruitmentSites.Values.Where(site =>
                         site.Offers.Any(offer => offer.RemainingStock < offer.StartingStock)))
                if ((relocatedKnightStock is not { BattlesUntilRestock: > 0 } movedKnight ||
                     site.Id != movedKnight.SiteId) &&
                    (relocatedVetalaStock is not { BattlesUntilRestock: > 0 } movedVetala ||
                     site.Id != movedVetala.SiteId))
                    site.RecordPurchase();
        return true;

        bool IsUnlockedInSave(string unlockId) => !IsRevokedInSave(unlockId) &&
            (_progression.UnlockEncounterIds.TryGetValue(unlockId, out var encounterId) && completedEncounters.Contains(encounterId) ||
            _progression.UnlockEncounterOptions.TryGetValue(unlockId, out var encounterOptions) &&
            encounterOptions.Any(completedEncounters.Contains) ||
            _progression.ChoiceUnlockRequirements.TryGetValue(unlockId, out var choiceUnlock) &&
            MeetsChoiceUnlockInSave(choiceUnlock));

        bool IsRevokedInSave(string unlockId) =>
            _progression.UnlockRevocationRequirements.TryGetValue(unlockId, out var requirement) &&
            requirement.QuestId is not null && requirement.ChoiceId is not null &&
            selectedChoices.TryGetValue(requirement.QuestId, out var selected) && selected == requirement.ChoiceId;

        bool MeetsChoiceUnlockInSave(CampaignAccessRequirement requirement) =>
            requirement.RequiredEncounterIds.All(completedEncounters.Contains) &&
            (requirement.RequiredUnlockIds?.All(IsUnlockedInSave) ?? true) &&
            requirement.QuestId is not null && selectedChoices.TryGetValue(requirement.QuestId, out var selected) &&
            requirement.ChoiceId is not null && selected == requirement.ChoiceId;
    }

    private bool HasReachableEncounterHistory(IReadOnlySet<string> completed,
        IReadOnlyDictionary<string, string> choices, bool legacyHumanProgression)
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var reachableChoices = new Dictionary<string, string>(StringComparer.Ordinal);
        var pendingEncounters = completed.ToHashSet(StringComparer.Ordinal);
        var pendingChoices = choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        while (pendingEncounters.Count > 0 || pendingChoices.Count > 0)
        {
            // Replay an encounter as soon as its current gates permit it. A later
            // quest choice may revoke that gate, even though the encounter was
            // legally won before the player made the choice.
            var availableEncounter = pendingEncounters.Order(StringComparer.Ordinal)
                .FirstOrDefault(encounterId => !RequiresVictoryPrerequisite(
                        EncounterRequirement(encounterId)) &&
                    MeetsInSave(EncounterRequirement(encounterId)));
            if (availableEncounter is not null)
            {
                reachable.Add(availableEncounter);
                pendingEncounters.Remove(availableEncounter);
                continue;
            }

            var availableChoices = pendingChoices.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Where(pair => (!RequiresVictoryPrerequisite(QuestRequirement(pair.Key)) ||
                                pair.Key == _progression.VictoryQuestId) &&
                    MeetsInSave(QuestRequirement(pair.Key), pair.Key == _progression.VictoryQuestId)).ToArray();
            var availableChoice = availableChoices.FirstOrDefault(pair =>
                !RevokesUnlockNeededByPendingAction(pair.Key, pair.Value));
            if (availableChoice.Key is null && availableChoices.Length > 0)
                availableChoice = availableChoices[0];
            if (availableChoice.Key is null)
            {
                break;
            }

            reachableChoices.Add(availableChoice.Key, availableChoice.Value);
            pendingChoices.Remove(availableChoice.Key);
        }

        return pendingEncounters.Count == 0 && pendingChoices.Count == 0;

        bool RequiresVictoryPrerequisite(CampaignAccessRequirement? requirement) => requirement is not null &&
            requirement.RequiredEncounterIds.Any(_progression.VictoryEncounterIds.Contains);

        bool MeetsInSave(CampaignAccessRequirement? requirement, bool allowVictoryPrerequisite = false) => requirement is null ||
            (allowVictoryPrerequisite || !RequiresVictoryPrerequisite(requirement)) &&
            (requirement.RequiredEncounterIds.All(reachable.Contains) &&
             (requirement.RequiredUnlockIds?.All(IsUnlockedInReachableSet) ?? true) &&
             (requirement.QuestId is null ||
              (reachableChoices.TryGetValue(requirement.QuestId, out var choiceId) &&
               (requirement.ChoiceId is null || requirement.ChoiceId == choiceId))));

        bool IsUnlockedInReachableSet(string unlockId) => !IsRevokedInReachableSet(unlockId) &&
            (_progression.UnlockEncounterIds.TryGetValue(unlockId, out var encounterId) &&
            !_progression.VictoryEncounterIds.Contains(encounterId) && reachable.Contains(encounterId) ||
            _progression.UnlockEncounterOptions.TryGetValue(unlockId, out var encounterOptions) &&
            encounterOptions.Any(encounter => !_progression.VictoryEncounterIds.Contains(encounter) && reachable.Contains(encounter)) ||
            _progression.ChoiceUnlockRequirements.TryGetValue(unlockId, out var choiceUnlock) &&
            MeetsInSave(choiceUnlock));

        bool IsRevokedInReachableSet(string unlockId) =>
            _progression.UnlockRevocationRequirements.TryGetValue(unlockId, out var requirement) &&
            requirement.QuestId is not null && requirement.ChoiceId is not null &&
            reachableChoices.TryGetValue(requirement.QuestId, out var selected) && selected == requirement.ChoiceId;

        bool RevokesUnlockNeededByPendingAction(string questId, string choiceId)
        {
            foreach (var (unlockId, revocation) in _progression.UnlockRevocationRequirements)
            {
                if (revocation.QuestId != questId || revocation.ChoiceId != choiceId) continue;
                if (pendingEncounters.Any(encounterId =>
                        EncounterRequirement(encounterId)?.RequiredUnlockIds?.Contains(unlockId) == true))
                    return true;
                if (pendingChoices.Keys.Any(pendingQuestId => pendingQuestId != questId &&
                        QuestRequirement(pendingQuestId)?
                            .RequiredUnlockIds?.Contains(unlockId) == true))
                    return true;
            }
            return false;
        }

        CampaignAccessRequirement? EncounterRequirement(string encounterId)
        {
            if (legacyHumanProgression)
            {
                if (encounterId == "western-necropolis")
                    return new CampaignAccessRequirement([], "old-customs", "stand-with-living");
                if (encounterId == "citadel-archive")
                    return new CampaignAccessRequirement(["dam-guard"], "old-customs", "raise-watch",
                        ["southern-dam"]);
            }
            return _progression.EncounterRequirements.GetValueOrDefault(encounterId);
        }

        CampaignAccessRequirement? QuestRequirement(string questId)
        {
            if (legacyHumanProgression && questId == "old-customs")
                return new CampaignAccessRequirement([], "bell-house", "take-testimony");
            return _progression.QuestRequirements.GetValueOrDefault(questId);
        }
    }

    private static bool Fail(out string error, string message)
    {
        error = message;
        return false;
    }

    public bool TryRestoreChoices(IReadOnlyList<SavedQuestChoice> choices)
    {
        if (choices is null || choices.Any(choice => choice is null ||
            !_quests.TryGetValue(choice.QuestId, out var quest) || quest.GetChoice(choice.ChoiceId) is null) ||
            choices.Select(choice => choice.QuestId).Distinct(StringComparer.Ordinal).Count() != choices.Count)
            return false;
        _selectedChoiceIds.Clear();
        _completedQuestIds.Clear();
        foreach (var choice in choices)
        {
            _selectedChoiceIds.Add(choice.QuestId, choice.ChoiceId);
            _completedQuestIds.Add(choice.QuestId);
        }
        return true;
    }

    public bool TryRestoreProgress(CampaignProgressSnapshot snapshot)
    {
        if (snapshot is null || snapshot.CompletedEncounterIds is null ||
            snapshot.CompletedEncounterIds.Any(string.IsNullOrWhiteSpace) ||
            snapshot.CompletedEncounterIds.Distinct(StringComparer.Ordinal).Count() != snapshot.CompletedEncounterIds.Count ||
            snapshot.CompletedEncounterIds.Any(id => !_encounters.Any(encounter => encounter.Id == id)) ||
            snapshot.CompletedEncounterIds.Count(id => _progression.VictoryEncounterIds.Contains(id)) > 1 ||
            (snapshot.IsDefeated && snapshot.CompletedEncounterIds.Any(_progression.VictoryEncounterIds.Contains)) ||
            (snapshot.IsDefeated && (!_progression.DefeatOnArmyWipe || Hero.Army.Stacks.Count != 0)))
            return false;
        _completedEncounterIds.Clear();
        foreach (var id in snapshot.CompletedEncounterIds)
            _completedEncounterIds.Add(id);
        IsDefeated = snapshot.IsDefeated;
        CompletedBattleCount = Math.Max(CompletedBattleCount, snapshot.CompletedEncounterIds.Count);
        return true;
    }

    private bool Meets(CampaignAccessRequirement? requirement) => requirement is null ||
        (requirement.RequiredEncounterIds.All(_completedEncounterIds.Contains) &&
         (requirement.RequiredUnlockIds?.All(IsUnlocked) ?? true) &&
         (requirement.QuestId is null ||
          (_selectedChoiceIds.TryGetValue(requirement.QuestId, out var choiceId) &&
           (requirement.ChoiceId is null || choiceId == requirement.ChoiceId))));
}

public sealed record RecruitmentStockRestoreResult(bool Success, string Message);
public sealed record CampaignProgressSnapshot(IReadOnlyList<string> CompletedEncounterIds, bool IsDefeated);
