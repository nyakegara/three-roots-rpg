using System.Text.Json.Serialization;

namespace Game.Core.Content;

internal sealed class CampaignDocument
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
internal sealed class HeroDocument { public string? Id { get; init; } public string? Name { get; init; } public int? StartingGold { get; init; } }
internal sealed class EncounterDocument
{
    public List<string>? AlliedFactionIds { get; init; }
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
internal sealed class EncounterTroopDocument { public string? UnitId { get; init; } public int? Count { get; init; } }
internal sealed class RecruitmentDocument
{
    public string? UnitId { get; init; }
    public int? StartingStock { get; init; }
    public int? UnitCost { get; init; }
}
internal sealed class RecruitmentSiteDocument
{
    public string? Id { get; init; }
    public string? PointOfInterestId { get; init; }
    public string? FactionId { get; init; }
    public bool AllowForeignUnits { get; init; }
    public int IntroducedInContentVersion { get; init; }
    public List<RecruitmentDocument?>? Offers { get; init; }
}
internal sealed class QuestDocument
{
    public string? Id { get; init; }
    public string? Title { get; init; }
    public string? PointOfInterestId { get; init; }
    public string? Narrative { get; init; }
    public bool IsOptional { get; init; }
    public DialogueDocument? Dialogue { get; init; }
    public List<ChoiceDocument?>? Choices { get; init; }
}
internal sealed class DialogueDocument
{
    public string? BackgroundKey { get; init; }
    public string? StageBackgroundKey { get; init; }
    public List<DialogueParticipantDocument?>? Participants { get; init; }
    public List<DialogueLineDocument?>? Lines { get; init; }
}
internal sealed class DialogueParticipantDocument
{
    public string? Id { get; init; }
    public string? Name { get; init; }
    public string? PortraitKey { get; init; }
    public string? ActorSpriteKey { get; init; }
    public string? AvatarKey { get; init; }
    public int VisibleFromLine { get; init; }
}
internal sealed class DialogueLineDocument
{
    public string? SpeakerId { get; init; }
    public string? Text { get; init; }
    public string? ArchiveText { get; init; }
}
internal sealed class ChoiceDocument
{
    public string? Id { get; init; }
    public string? Description { get; init; }
    public int GoldChange { get; init; }
    public int ReputationChange { get; init; }
    public string? FactionId { get; init; }
    public List<EncounterTroopDocument?>? ReplacementArmy { get; init; }
    public List<EncounterTroopDocument?>? GrantedArmy { get; init; }
}
internal sealed class ProgressionDocument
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
internal sealed class AccessRequirementDocument
{
    public List<string>? RequiredEncounterIds { get; init; }
    public List<string>? RequiredUnlockIds { get; init; }
    public string? QuestId { get; init; }
    public string? ChoiceId { get; init; }
}
