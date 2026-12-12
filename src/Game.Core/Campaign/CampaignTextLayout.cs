namespace Game.Core.Campaigns;

/// <summary>Column-based campaign text wrapping shared by content validation and the UI.</summary>
public static class CampaignTextLayout
{
    public const int ChoiceColumns = 76;
    public const int ChoiceMaxLines = 8;

    public static IReadOnlyList<string> Wrap(string text, int columns)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        if (string.IsNullOrWhiteSpace(text)) return [];

        var lines = new List<string>();
        var line = string.Empty;
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length > columns)
            {
                if (line.Length > 0) { lines.Add(line); line = string.Empty; }
                for (var offset = 0; offset < word.Length; offset += columns)
                    lines.Add(word.Substring(offset, Math.Min(columns, word.Length - offset)));
                continue;
            }
            if (line.Length > 0 && line.Length + word.Length + 1 > columns)
            {
                lines.Add(line);
                line = string.Empty;
            }
            line += (line.Length == 0 ? string.Empty : " ") + word;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }
}
