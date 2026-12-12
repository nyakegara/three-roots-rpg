using System.Collections.ObjectModel;

namespace Game.Core.Campaigns;

public sealed class Quest
{
    private readonly Dictionary<string, QuestChoice> _choices;
    private readonly ReadOnlyCollection<QuestChoice> _choiceView;

    public string Id { get; }
    public string Title { get; }
    public string? PointOfInterestId { get; }
    public string Narrative { get; }
    public bool IsOptional { get; }
    public QuestDialogue? Dialogue { get; }
    public IReadOnlyList<QuestChoice> Choices => _choiceView;

    public Quest(string id, string title, IEnumerable<QuestChoice> choices, string? pointOfInterestId = null,
        string? narrative = null, bool isOptional = false, QuestDialogue? dialogue = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(choices);
        Id = id;
        Title = title;
        PointOfInterestId = string.IsNullOrWhiteSpace(pointOfInterestId) ? null : pointOfInterestId;
        Narrative = narrative?.Trim() ?? string.Empty;
        IsOptional = isOptional;
        Dialogue = dialogue;
        _choices = new Dictionary<string, QuestChoice>(StringComparer.Ordinal);
        foreach (var choice in choices)
        {
            ArgumentNullException.ThrowIfNull(choice);
            if (!_choices.TryAdd(choice.Id, choice))
            {
                throw new ArgumentException($"Quest contains duplicate choice id '{choice.Id}'.", nameof(choices));
            }
        }

        if (_choices.Count == 0)
        {
            throw new ArgumentException("A quest must offer at least one choice.", nameof(choices));
        }

        _choiceView = Array.AsReadOnly(_choices.Values.ToArray());
    }

    public QuestChoice? GetChoice(string id) => string.IsNullOrWhiteSpace(id) ? null : _choices.GetValueOrDefault(id);
}
