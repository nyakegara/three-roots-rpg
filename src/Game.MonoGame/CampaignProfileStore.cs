using System.Text.Json;

namespace Game.MonoGame;

public sealed class CampaignProfileStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static IReadOnlyList<CampaignAchievement> Achievements { get; } = Array.AsReadOnly(new[]
    {
        new CampaignAchievement("flora-victory", "ХРАНИТЕЛЬНИЦА", "Защитить остров Лиары.", "portrait.flora"),
        new CampaignAchievement("edric-evacuation", "ДВА ВЗМАХА ФАКЕЛОМ", "Вывести людей из таможни.", "vn.avatar.pilot"),
        new CampaignAchievement("edric-archive", "ИМЕНА ИЗ АРХИВА", "Спасти опись в таможне.", "vn.avatar.scribe"),
        new CampaignAchievement("both-edric-pasts", "ОБЕ ПРЕДЫСТОРИИ", "Оба финала Эдрика.", "vn.avatar.edric"),
        new CampaignAchievement("morwen-ferry", "ОБРАТНЫЙ РЕЙС", "Забрать отряд у кормчего.", "vn.avatar.ferryman"),
        new CampaignAchievement("morwen-rest", "СЛУЖБА ОКОНЧЕНА", "Упокоить смену у затвора.", "vn.avatar.mother"),
        new CampaignAchievement("morwen-seeds", "БУДУЩАЯ РОЩА", "Пропустить воз садовника.", "vn.avatar.gardener"),
        new CampaignAchievement("morwen-all-side-stories", "ЧЕТЫРЕ ИСТОРИИ", "Все 4 дела за одну игру.", "vn.avatar.keeper"),
        new CampaignAchievement("morwen-no-emergency-supply", "СВОИМИ СИЛАМИ", "Победить без подмоги.", "vn.avatar.choir"),
        new CampaignAchievement("morwen-deal-accepted", "ДОЛГ ЗА ЖИЗНЬ", "Добиться выдачи караула.", "vn.avatar.caretaker"),
        new CampaignAchievement("morwen-deal-refused", "КАРАУЛ УШЁЛ", "Получить отказ Лиары.", "vn.avatar.watchman"),
        new CampaignAchievement("morwen-execute", "БЕЗ СВИДЕТЕЛЕЙ", "Казнить Лиару.", "vn.avatar.morwen")
    });
    private static readonly HashSet<string> KnownAchievementIds = Achievements
        .Select(achievement => achievement.Id).ToHashSet(StringComparer.Ordinal);

    public string Path { get; } = System.IO.Path.GetFullPath(path ??
        throw new ArgumentNullException(nameof(path)));

    public CampaignProfileLoadResult Load()
    {
        if (!File.Exists(Path)) return new(true, false, null, null, [], []);
        try
        {
            var profile = JsonSerializer.Deserialize<CampaignProfile>(File.ReadAllText(Path));
            if (profile is null || profile.SchemaVersion != 1 || profile.CompletedCampaigns is null ||
                profile.AchievementIds is null || profile.CompletedCampaigns.Any(entry => entry is null ||
                    string.IsNullOrWhiteSpace(entry.CampaignId) || string.IsNullOrWhiteSpace(entry.EndingId) ||
                    entry.CampaignId == "human-01" && entry.EndingId is not ("raise-watch" or "stand-with-living")) ||
                profile.LastHumanEndingId is not null &&
                    (profile.LastHumanEndingId is not ("raise-watch" or "stand-with-living") ||
                     !profile.CompletedCampaigns.Any(entry => entry.CampaignId == "human-01" &&
                         entry.EndingId == profile.LastHumanEndingId)))
                return new(false, false, "Профиль прохождения повреждён.", null, [], []);
            var endings = profile.CompletedCampaigns.Where(entry => entry.CampaignId == "human-01")
                .Select(entry => entry.EndingId).Distinct(StringComparer.Ordinal).ToArray();
            var achievementIds = profile.AchievementIds.Where(KnownAchievementIds.Contains)
                .ToHashSet(StringComparer.Ordinal);
            // Old profiles already contain the evidence for the first two chapters.
            if (profile.CompletedCampaigns.Any(e => e.CampaignId == "flora-01" && e.EndingId == "victory"))
                achievementIds.Add("flora-victory");
            if (endings.Contains("stand-with-living")) achievementIds.Add("edric-evacuation");
            if (endings.Contains("raise-watch")) achievementIds.Add("edric-archive");
            if (endings.Length == 2) achievementIds.Add("both-edric-pasts");
            return new(true, endings.Length > 0, null,
                profile.LastHumanEndingId ?? endings.LastOrDefault(), endings, achievementIds.ToArray(),
                profile.CompletedCampaigns.Any(e => e.CampaignId == "flora-01" && e.EndingId == "victory"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(false, false, "Не удалось прочитать профиль прохождения.", null, [], []);
        }
    }

    public bool RecordFloraVictory(out string error)
    {
        var profile = LoadForWrite(out error);
        if (profile is null) return false;
        var victory = new CampaignProfileEntry("flora-01", "victory");
        if (profile.CompletedCampaigns.Contains(victory)) return true;
        profile.CompletedCampaigns.Add(victory);
        return Write(profile, out error);
    }

    public bool RecordHumanEnding(string endingId, out string error)
    {
        error = string.Empty;
        if (endingId is not ("raise-watch" or "stand-with-living"))
        {
            error = "Для завершения главы II не найден выбранный исход.";
            return false;
        }

        var profile = LoadForWrite(out error);
        if (profile is null) return false;
        var changed = profile.LastHumanEndingId != endingId;
        profile.LastHumanEndingId = endingId;
        if (!profile.CompletedCampaigns.Any(entry => entry.CampaignId == "human-01" && entry.EndingId == endingId))
        {
            profile.CompletedCampaigns.Add(new CampaignProfileEntry("human-01", endingId));
            changed = true;
        }
        var endings = profile.CompletedCampaigns.Where(entry => entry.CampaignId == "human-01")
            .Select(entry => entry.EndingId).ToHashSet(StringComparer.Ordinal);
        if (endings.Contains("raise-watch") && endings.Contains("stand-with-living"))
        {
            changed |= !profile.AchievementIds.Contains("both-edric-pasts", StringComparer.Ordinal);
            profile.AchievementIds.Add("both-edric-pasts");
        }
        return !changed || Write(profile, out error);
    }

    public bool RecordAchievements(IEnumerable<string> achievementIds, out string error)
    {
        ArgumentNullException.ThrowIfNull(achievementIds);
        error = string.Empty;
        var profile = LoadForWrite(out error);
        if (profile is null) return false;
        var changed = false;
        foreach (var id in achievementIds.Where(KnownAchievementIds.Contains).Distinct(StringComparer.Ordinal))
        {
            changed |= !profile.AchievementIds.Contains(id, StringComparer.Ordinal);
            profile.AchievementIds.Add(id);
        }
        profile.AchievementIds = profile.AchievementIds.Where(KnownAchievementIds.Contains)
            .Distinct(StringComparer.Ordinal).ToList();
        return !changed || Write(profile, out error);
    }

    private CampaignProfile? LoadForWrite(out string error)
    {
        error = string.Empty;
        var loaded = Load();
        if (!loaded.Success)
        {
            error = loaded.Message ?? "Профиль прохождения не прочитан.";
            return null;
        }
        if (!File.Exists(Path)) return new CampaignProfile();
        try
        {
            return JsonSerializer.Deserialize<CampaignProfile>(File.ReadAllText(Path)) ?? new CampaignProfile();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            error = "Не удалось прочитать профиль прохождения.";
            return null;
        }
    }

    private bool Write(CampaignProfile profile, out string error)
    {
        error = string.Empty;
        try
        {
            profile.CompletedCampaigns = profile.CompletedCampaigns
                .DistinctBy(entry => (entry.CampaignId, entry.EndingId)).ToList();
            profile.AchievementIds = profile.AchievementIds.Where(KnownAchievementIds.Contains)
                .Distinct(StringComparer.Ordinal).ToList();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            if (File.Exists(Path))
            {
                var backup = Path + ".backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + ".json";
                File.Copy(Path, backup, overwrite: false);
            }
            var temporary = Path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(profile, Options));
                File.Move(temporary, Path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           JsonException or ArgumentException)
        {
            error = "Не удалось сохранить профиль прохождения.";
            return false;
        }
    }
}

public sealed record CampaignAchievement(string Id, string Title, string Description, string Icon)
{
    public bool IsSecret => Id is not ("morwen-all-side-stories" or "morwen-no-emergency-supply");
}

public sealed record CampaignProfileLoadResult(bool Success, bool MorwenUnlocked, string? Message,
    string? HumanEndingId, IReadOnlyList<string> HumanEndingIds, IReadOnlyList<string> AchievementIds,
    bool FloraWon = false)
{
    public int OpenChapter => MorwenUnlocked ? 3 : FloraWon ? 2 : 1;
}

public sealed record CampaignProfileEntry(string CampaignId, string EndingId);

public sealed class CampaignProfile
{
    public int SchemaVersion { get; init; } = 1;
    public List<CampaignProfileEntry> CompletedCampaigns { get; set; } = [];
    public List<string> AchievementIds { get; set; } = [];
    public string? LastHumanEndingId { get; set; }
}
