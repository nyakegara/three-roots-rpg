using Game.Core.Campaigns;

namespace Game.MonoGame.Screens;

/// <summary>Advances scene dialogue before exposing its campaign choices.</summary>
internal sealed class QuestDialoguePlayback
{
    private readonly Quest _quest;
    private int _lineIndex;
    private bool _choiceMade;

    public QuestDialogue Dialogue { get; }
    public int LineIndex => _lineIndex;
    public bool ChoicesVisible => _lineIndex == Dialogue.Lines.Count;
    public bool ChoiceMade => _choiceMade;
    public DialogueLine? CurrentLine => ChoicesVisible ? null : Dialogue.Lines[_lineIndex];
    public DialogueParticipant? CurrentSpeaker => CurrentLine is { } line
        ? Dialogue.GetParticipant(line.SpeakerId)
        : null;

    public QuestDialoguePlayback(Quest quest, QuestDialogue dialogue)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(dialogue);
        _quest = quest;
        Dialogue = dialogue;
    }

    public bool Advance()
    {
        if (ChoicesVisible || _choiceMade) return false;
        _lineIndex++;
        return true;
    }

    public void FastForwardToChoices() => _lineIndex = Dialogue.Lines.Count;

    public bool TrySelectChoice(string choiceId, out QuestChoice? choice)
    {
        choice = null;
        if (!ChoicesVisible || _choiceMade) return false;
        choice = _quest.GetChoice(choiceId);
        if (choice is null) return false;
        _choiceMade = true;
        return true;
    }
}
