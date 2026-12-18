using Game.Core.Campaigns;

namespace Game.MonoGame.Screens;

/// <summary>Journal entries are limited to decisions and encounters already open in this run.</summary>
internal static class CampaignJournalEntries
{
    public const int QuestListTop = 176;
    public const int QuestRowPitch = 53;
    public const int QuestRowHeight = 48;
    public const int QuestVisibleRows = 6;

    public static int? QuestRowAtPointerY(int y)
    {
        var offset = y - QuestListTop;
        if (offset < 0) return null;
        var row = offset / QuestRowPitch;
        return row < QuestVisibleRows && offset % QuestRowPitch < QuestRowHeight ? row : null;
    }

    internal static string? IslandOutcome(Campaign campaign, string quest, string decision)
    {
        var battles = campaign.CompletedEncounterIds;
        return (quest, decision) switch
        {
            ("pasture-choice", "help") when battles.Contains("plants-pasture-battle") =>
                "Стадо спасено. Северная тропа открыта. У пастбища можно нанять крестьян.",
            ("pasture-choice", "refuse") when battles.Contains("farmers-pasture-battle") =>
                "Крестьяне ушли. Северная тропа открыта. В поселениях флоры вам дают скидку.",
            ("pasture-choice", _) => IslandObjective(campaign),
            ("artifact-ash-quest", "claim") => battles.Contains("artifact-ash")
                ? "Оберег у вас. Получено 75 золота." : "Победите стража, чтобы забрать оберег.",
            ("artifact-spore-quest", "claim") => battles.Contains("artifact-spore")
                ? "Венец у вас. Получено 90 золота." : "Победите стража, чтобы забрать венец.",
            (_, "leave") => "Реликвия осталась под охраной.",
            _ => null
        };
    }

    internal static string IslandObjective(Campaign campaign)
    {
        var battles = campaign.CompletedEncounterIds;
        if (!campaign.CompletedQuestIds.Contains("guide-introduction")) return "Поговорите с проводником у берега.";
        if (!campaign.CompletedQuestIds.Contains("pasture-choice")) return "Идите на юг к пастбищу. Поговорите с крестьянами.";
        if (!campaign.IsUnlocked("north-gate"))
            return campaign.SelectedChoiceIds.GetValueOrDefault("pasture-choice") == "help"
                ? "Отгоните растения от загона. После победы можно нанять крестьян."
                : "Победите крестьян у пастбища, чтобы открыть северную тропу.";
        if (!battles.Contains("burned-forest")) return "Разбейте рыцарей на севере у выжженной рощи. Откроется наём Т2.";
        if (!battles.Contains("mountain-outpost")) return "Пройдите через горную заставу к западному берегу.";
        if (!battles.Contains("mushroom-outpost")) return "Снимите осаду грибного аванпоста. Откроется наём Т3.";
        return "Победите предводителя людей у кораблей на западном берегу.";
    }

    public static IReadOnlyList<Quest> VisibleQuests(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var completed = campaign.CompletedQuestIds;
        return campaign.Quests.Where(quest => campaign.CanAccessQuest(quest.Id) || completed.Contains(quest.Id))
            .ToArray();
    }

    public static IReadOnlyList<CampaignEncounter> VisibleEncounters(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var completed = campaign.CompletedEncounterIds;
        return campaign.Encounters.Where(encounter => campaign.CanAccessEncounter(encounter.Id) ||
                                                       completed.Contains(encounter.Id))
            .ToArray();
    }
}
