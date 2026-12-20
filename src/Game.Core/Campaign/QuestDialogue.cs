using System.Collections.ObjectModel;

namespace Game.Core.Campaigns;

/// <summary>Speaker and scene data for one campaign conversation.</summary>
public sealed class QuestDialogue
{
    private readonly Dictionary<string, DialogueParticipant> _participantsById;
    private readonly ReadOnlyCollection<DialogueParticipant> _participantView;
    private readonly ReadOnlyCollection<DialogueLine> _lineView;

    public string BackgroundKey { get; }
    public string StageBackgroundKey { get; }
    public IReadOnlyList<DialogueParticipant> Participants => _participantView;
    public IReadOnlyList<DialogueLine> Lines => _lineView;

    public QuestDialogue(string backgroundKey, IEnumerable<DialogueParticipant> participants,
        IEnumerable<DialogueLine> lines, string stageBackgroundKey = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backgroundKey);
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(stageBackgroundKey);

        var participantList = participants.ToArray();
        if (participantList.Length == 0 || participantList.Any(participant => participant is null))
            throw new ArgumentException("A dialogue must have at least one participant.", nameof(participants));
        _participantsById = new Dictionary<string, DialogueParticipant>(StringComparer.Ordinal);
        foreach (var participant in participantList)
            if (!_participantsById.TryAdd(participant.Id, participant))
                throw new ArgumentException($"Dialogue contains duplicate participant id '{participant.Id}'.",
                    nameof(participants));

        var lineList = lines.ToArray();
        if (lineList.Length == 0 || lineList.Any(line => line is null))
            throw new ArgumentException("A dialogue must contain at least one line.", nameof(lines));
        if (participantList.Any(participant => participant.VisibleFromLine >= lineList.Length))
            throw new ArgumentException("Every dialogue participant must appear before the conversation ends.",
                nameof(participants));
        for (var index = 0; index < lineList.Length; index++)
        {
            var line = lineList[index];
            if (!_participantsById.TryGetValue(line.SpeakerId, out var participant))
                throw new ArgumentException($"Dialogue line references unknown speaker '{line.SpeakerId}'.",
                    nameof(lines));
            if (participant.VisibleFromLine > index)
                throw new ArgumentException($"Dialogue speaker '{line.SpeakerId}' appears after their first line.",
                    nameof(lines));
        }

        BackgroundKey = backgroundKey.Trim();
        StageBackgroundKey = stageBackgroundKey.Trim();
        _participantView = Array.AsReadOnly(participantList);
        _lineView = Array.AsReadOnly(lineList);
    }

    public QuestDialogue WithArchiveText()
    {
        if (!Lines.Any(line => line.ArchiveText is not null)) return this;
        var variant = Lines.Select(line => line.ArchiveText is null
            ? line : new DialogueLine(line.SpeakerId, line.ArchiveText));
        return new QuestDialogue(BackgroundKey, Participants, variant, StageBackgroundKey);
    }

    public DialogueParticipant? GetParticipant(string id) =>
        string.IsNullOrWhiteSpace(id) ? null : _participantsById.GetValueOrDefault(id);
}

public sealed record DialogueParticipant
{
    public string Id { get; }
    public string Name { get; }
    public string PortraitKey { get; }
    public string ActorSpriteKey { get; }
    public string AvatarKey { get; }
    public int VisibleFromLine { get; }

    public DialogueParticipant(string id, string name, string portraitKey, int visibleFromLine = 0,
        string actorSpriteKey = "", string avatarKey = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(portraitKey);
        ArgumentNullException.ThrowIfNull(actorSpriteKey);
        ArgumentNullException.ThrowIfNull(avatarKey);
        ArgumentOutOfRangeException.ThrowIfNegative(visibleFromLine);
        Id = id.Trim();
        Name = name.Trim();
        PortraitKey = portraitKey.Trim();
        ActorSpriteKey = actorSpriteKey.Trim();
        AvatarKey = avatarKey.Trim();
        VisibleFromLine = visibleFromLine;
    }
}

public sealed record DialogueLine
{
    public string SpeakerId { get; }
    public string Text { get; }

    public string? ArchiveText { get; }

    public DialogueLine(string speakerId, string text, string? archiveText = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speakerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        SpeakerId = speakerId.Trim();
        Text = text.Trim();
        ArchiveText = archiveText?.Trim();
    }
}
