using Game.Core.Campaigns;

namespace Game.Core.Content;

internal static class QuestDialogueLoader
{
    private const int MaxDialogueParticipants = 9;

    public static QuestDialogue? Load(DialogueDocument? document, string questId,
        string path, ICollection<ContentError> errors)
    {
        if (document is null) return null;
        var initialErrorCount = errors.Count;
        if (string.IsNullOrWhiteSpace(document.BackgroundKey))
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue requires backgroundKey."));

        var participants = new List<DialogueParticipant>();
        var participantIds = new HashSet<string>(StringComparer.Ordinal);
        var participantArrivalLines = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var participant in document.Participants ?? [])
        {
            if (participant is null || string.IsNullOrWhiteSpace(participant.Id) ||
                string.IsNullOrWhiteSpace(participant.Name) || string.IsNullOrWhiteSpace(participant.PortraitKey) ||
                participant.VisibleFromLine < 0 || participant.VisibleFromLine >= (document.Lines?.Count ?? 0))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue participants require id, name, portraitKey, and a visibleFromLine within the dialogue."));
                continue;
            }
            var participantId = participant.Id.Trim();
            if (!participantIds.Add(participantId))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue contains duplicate participant id '{participantId}'."));
                continue;
            }
            participantArrivalLines.Add(participantId, participant.VisibleFromLine);
            participants.Add(new DialogueParticipant(participantId, participant.Name,
                participant.PortraitKey, participant.VisibleFromLine, participant.ActorSpriteKey ?? string.Empty,
                participant.AvatarKey ?? string.Empty));
        }
        if ((document.Participants?.Count ?? 0) > MaxDialogueParticipants)
            errors.Add(new ContentError(path,
                $"Quest '{questId}' dialogue supports at most {MaxDialogueParticipants} participants."));
        if (participants.Count == 0)
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue must define at least one participant."));
        var stageSpriteCount = participants.Count(participant => !string.IsNullOrWhiteSpace(participant.ActorSpriteKey));
        if (stageSpriteCount > 0 && stageSpriteCount != participants.Count)
            errors.Add(new ContentError(path,
                $"Quest '{questId}' dialogue must define actorSpriteKey for every participant or omit it for all."));
        // The choir shares the rear of Morwen's stage slot.
        var hasChoir = participants.Any(p => p.Id == "choir" && p.ActorSpriteKey == "vn.actor.choir")
            && participants.Any(p => p.Id == "morwen");
        if (stageSpriteCount > 0 && participants.Count > (hasChoir ? 4 : 3))
            errors.Add(new ContentError(path,
                $"Quest '{questId}' visual-novel actor sprites support at most 3 participants."));

        var lines = new List<DialogueLine>();
        var lineIndex = 0;
        foreach (var line in document.Lines ?? [])
        {
            if (line is null || string.IsNullOrWhiteSpace(line.SpeakerId) || string.IsNullOrWhiteSpace(line.Text))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue lines require speakerId and text."));
                lineIndex++;
                continue;
            }
            var speakerId = line.SpeakerId.Trim();
            if (!participantIds.Contains(speakerId))
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue line references unknown speaker '{line.SpeakerId}'."));
                lineIndex++;
                continue;
            }
            if (participantArrivalLines[speakerId] > lineIndex)
            {
                errors.Add(new ContentError(path,
                    $"Quest '{questId}' dialogue speaker '{line.SpeakerId}' appears after their first line."));
                lineIndex++;
                continue;
            }
            if (line.ArchiveText is not null && string.IsNullOrWhiteSpace(line.ArchiveText))
            {
                errors.Add(new ContentError(path, $"Quest '{questId}' has empty archiveText."));
                lineIndex++;
                continue;
            }
            lines.Add(new DialogueLine(speakerId, line.Text, line.ArchiveText));
            lineIndex++;
        }
        if (lines.Count == 0)
            errors.Add(new ContentError(path, $"Quest '{questId}' dialogue must define at least one line."));

        if (errors.Count != initialErrorCount || string.IsNullOrWhiteSpace(document.BackgroundKey) ||
            participants.Count == 0 || lines.Count == 0)
            return null;
        return new QuestDialogue(document.BackgroundKey, participants, lines,
            document.StageBackgroundKey ?? string.Empty);
    }
}
