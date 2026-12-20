namespace Game.MonoGame;

/// <summary>Maps campaign ids to isolated save files beneath the user's save directory.</summary>
public static class CampaignSavePaths
{
    public static string GetCampaignSavePath(string saveDirectory, string campaignId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignId);
        if (campaignId.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-') ||
            campaignId is "." or "..")
            throw new ArgumentException("Campaign id must be a plain file-name component.", nameof(campaignId));

        return Path.Combine(saveDirectory, campaignId + ".json");
    }

    internal static string ForNewRun(string primary)
    {
        if (!File.Exists(primary)) return primary;
        return Path.ChangeExtension(primary, Guid.NewGuid().ToString("N") + ".json");
    }

    internal static IEnumerable<string> Existing(string primary)
    {
        var directory = Path.GetDirectoryName(primary)!;
        if (!Directory.Exists(directory)) yield break;
        if (File.Exists(primary)) yield return primary;
        var prefix = Path.GetFileNameWithoutExtension(primary) + ".";
        foreach (var path in Directory.EnumerateFiles(directory, prefix + "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(name[prefix.Length..], "N", out _))
                yield return path;
        }
    }
}

internal sealed record CampaignSlot(string Id, string Path, DateTime WrittenUtc,
    int Level, int Battles, int Quests, bool Suspended = false);
