using Game.Core.Campaigns;
using Game.Core.Characters;
using Game.Core.World;

namespace Game.Core.Content;

public sealed record CampaignRecruitment(string UnitId, int StartingStock, int UnitCost);

public sealed record CampaignRecruitmentOffer(string UnitId, int StartingStock, int UnitCost);

public sealed class CampaignRecruitmentSite
{
    public string Id { get; }
    public string PointOfInterestId { get; }
    public string FactionId { get; }
    public bool AllowForeignUnits { get; }
    public int IntroducedInContentVersion { get; }
    public IReadOnlyList<CampaignRecruitmentOffer> Offers { get; }

    public CampaignRecruitmentSite(string id, string pointOfInterestId,
        IEnumerable<CampaignRecruitmentOffer> offers, string factionId, bool allowForeignUnits = false,
        int introducedInContentVersion = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(pointOfInterestId);
        ArgumentException.ThrowIfNullOrWhiteSpace(factionId);
        ArgumentNullException.ThrowIfNull(offers);
        Id = id;
        PointOfInterestId = pointOfInterestId;
        FactionId = factionId;
        AllowForeignUnits = allowForeignUnits;
        Offers = Array.AsReadOnly(offers.ToArray());
        if (introducedInContentVersion < 0)
            throw new ArgumentOutOfRangeException(nameof(introducedInContentVersion));
        IntroducedInContentVersion = introducedInContentVersion;
    }
}

public sealed record CampaignQuest(string PointOfInterestId, Quest Quest);

/// <summary>Immutable data needed to start one standalone mini-campaign.</summary>
public sealed class CampaignDefinition
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string PlayerFactionId { get; }
    public string EnemyFactionId { get; }
    public string MapFile { get; }
    public WorldMap Map { get; }
    public string HeroId { get; }
    public string HeroName { get; }
    public int StartingGold { get; }
    public IReadOnlyList<CampaignRecruitment> Recruitment { get; }
    public IReadOnlyList<CampaignRecruitmentSite> RecruitmentSites { get; }
    public IReadOnlyList<CampaignQuest> Quests { get; }
    public IReadOnlyList<CampaignEncounter> Encounters { get; }
    public IReadOnlyList<EncounterTroop> StartingArmy { get; }
    public CampaignProgressionRules Progression { get; }
    public int ContentVersion { get; }

    internal CampaignDefinition(string id, string name, string description, string playerFactionId,
        string enemyFactionId, string mapFile, WorldMap map, string heroId, string heroName,
        int startingGold, IEnumerable<CampaignRecruitment> recruitment,
        IEnumerable<CampaignRecruitmentSite> recruitmentSites, IEnumerable<CampaignQuest> quests,
        IEnumerable<CampaignEncounter> encounters, IEnumerable<EncounterTroop>? startingArmy = null,
        CampaignProgressionRules? progression = null, int contentVersion = 0)
    {
        Id = id;
        Name = name;
        Description = description;
        PlayerFactionId = playerFactionId;
        EnemyFactionId = enemyFactionId;
        MapFile = mapFile;
        Map = map;
        HeroId = heroId;
        HeroName = heroName;
        StartingGold = startingGold;
        Recruitment = Array.AsReadOnly(recruitment.ToArray());
        RecruitmentSites = Array.AsReadOnly(recruitmentSites.ToArray());
        Quests = Array.AsReadOnly(quests.ToArray());
        Encounters = Array.AsReadOnly(encounters.ToArray());
        StartingArmy = Array.AsReadOnly((startingArmy ?? []).ToArray());
        Progression = progression ?? new CampaignProgressionRules();
        if (contentVersion < 0) throw new ArgumentOutOfRangeException(nameof(contentVersion));
        ContentVersion = contentVersion;
    }

    public Campaign CreateGameState(string? inheritedEdricEnding = null)
    {
        var hero = new Hero(HeroId, HeroName, StartingGold, factionId: PlayerFactionId);
        foreach (var troop in StartingArmy)
            if (!hero.Army.TryAdd(troop.UnitTypeId, troop.Count))
                throw new InvalidOperationException($"Could not add starting army stack '{troop.UnitTypeId}'.");
        var ending = Id == "undead-01" && inheritedEdricEnding is ("raise-watch" or "stand-with-living")
            ? inheritedEdricEnding : null;
        var runtimeQuests = Quests.Select(entry =>
        {
            var quest = entry.Quest;
            if (Id != "undead-01") return quest;
            var narrative = ending == "raise-watch"
                ? "С книгой из архива Морвен помогает семьям найти могилы. У ворот мать узнаёт вещи сына. Он знал тропу к мельнице, где ещё ждут помощи."
                : "Морвен вернулась без книги и сверяет бирки у могил. У ворот мать узнаёт вещи сына. Он знал тропу к мельнице, где ещё ждут помощи.";
            var dialogue = quest.Dialogue;
            if (dialogue is not null && quest.Id == "arrival")
            {
                var lines = dialogue.Lines.ToArray();
                lines[5] = new DialogueLine("morwen", ending == "raise-watch"
                    ? "В книге из архива я нашла имена всей смены. А где лежит твой сын, мы узнали только благодаря этой ленте."
                    : "Книги у меня нет. С утра сверяю бирки. Если бы не ты, я бы до вечера его искала.");
                dialogue = new QuestDialogue(dialogue.BackgroundKey, dialogue.Participants, lines,
                    dialogue.StageBackgroundKey);
            }
            else if (dialogue is not null && quest.Id == "final-resolution")
            {
                var lines = dialogue.Lines.ToArray();
                lines[8] = new DialogueLine("edric", ending == "raise-watch"
                    ? "Я помог тебе вынести книгу. Сам пойду к семьям и скажу, кому я отдал имена их детей."
                    : "Я вывел часть людей из низины. Они мне верят. И я расскажу им, за что комендант отдал ключи.");
                lines[9] = new DialogueLine("morwen", ending == "raise-watch"
                    ? "Скажи. Моего слова теперь довольно, чтобы поднять всю смену. Ты ведь уже видел."
                    : "Я не отдам долине ключи от плотины. Можешь так им и передать.");
                dialogue = new QuestDialogue(dialogue.BackgroundKey, dialogue.Participants, lines,
                    dialogue.StageBackgroundKey);
            }
            if (quest.Id != "arrival" && !ReferenceEquals(dialogue, quest.Dialogue))
                return new Quest(quest.Id, quest.Title, quest.Choices, quest.PointOfInterestId,
                    quest.Narrative, quest.IsOptional, dialogue);
            if (quest.Id != "arrival") return quest;
            return new Quest(quest.Id, quest.Title, quest.Choices, quest.PointOfInterestId, narrative,
                quest.IsOptional, dialogue);
        }).ToArray();
        return new Campaign(hero, runtimeQuests, RecruitmentSites.Select(site => new Game.Core.Economy.RecruitmentSite(
            site.Id, site.Offers.Select(offer => new Game.Core.Economy.RecruitmentOffer(
                offer.UnitId, offer.UnitCost, offer.StartingStock)), site.FactionId, site.AllowForeignUnits,
            site.IntroducedInContentVersion)), Encounters, Progression, Map, ContentVersion, ending);
    }
}
