namespace Game.Core.Persistence;

/// <summary>A completed campaign result stored in the local leaderboard.</summary>
public sealed class ScoreEntry
{
    public string CampaignId { get; }
    public string PlayerName { get; }
    public int Score { get; }
    public string RunId { get; }

    public DateTimeOffset? CompletedAt { get; }

    public ScoreEntry(string campaignId, string playerName, int score, string? runId = null, DateTimeOffset? completedAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(playerName);
        CampaignId = campaignId;
        PlayerName = playerName;
        Score = score;
        CompletedAt = completedAt;
        RunId = runId ?? string.Empty;
    }
}
