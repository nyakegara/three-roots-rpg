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
}
