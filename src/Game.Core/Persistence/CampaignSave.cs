using Game.Core.Geometry;

namespace Game.Core.Persistence;

/// <summary>Serializable campaign progress. Content assets are referenced by stable ids.</summary>
public sealed record CampaignSave(
    string CampaignId,
    string HeroId,
    string HeroName,
    string MapId,
    HexCoord HeroPosition,
    int Gold,
    int Reputation,
    int Experience,
    int Level,
    int SkillPoints,
    IReadOnlyList<SavedTroopStack> Army,
    IReadOnlyList<string> CompletedQuestIds,
    IReadOnlyList<SavedQuestChoice> SelectedChoices,
    IReadOnlyList<string> SkillIds,
    IReadOnlyList<string> ArtifactIds)
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public int CampaignContentVersion { get; init; }
    /// <summary>
    /// Progression rules used when this save was created. Unlike content version,
    /// this stays old after migration so stronger campaign gates can grandfather
    /// legitimately completed legacy routes without changing their history.
    /// </summary>
    public int? ProgressionContentVersion { get; init; }
    public IReadOnlyList<SavedRecruitmentStock> RecruitmentStocks { get; init; } = [];
    public IReadOnlyList<string> CompletedEncounterIds { get; init; } = [];
    public bool EdricStandPending { get; init; }
    public bool IsDefeated { get; init; }
    public string? InheritedEdricEnding { get; init; }
    public FerryTrip? Ferry { get; init; }
    public IReadOnlyList<string> VisitedRecruitmentSites { get; init; } = [];
    public IReadOnlyList<SavedTroopStack?>? Formation { get; init; }
    public bool CryptMemoryRead { get; init; }
    public bool UsedEmergencySupply { get; init; }
    public int? CompletedBattleCount { get; init; }
    public string RunId { get; init; } = string.Empty;
    public Game.Core.Navigation.MapPosition? AdventurePosition { get; init; }
}

public sealed record FerryTrip(string UnitId, int Count, int DepartedAfter, bool Collected = false);

public sealed record SavedTroopStack(string UnitId, int Count);

public sealed record SavedQuestChoice(string QuestId, string ChoiceId);

public sealed record SavedRecruitmentStock(string SiteId, string UnitId, int RemainingStock, int BattlesUntilRestock = 0);
