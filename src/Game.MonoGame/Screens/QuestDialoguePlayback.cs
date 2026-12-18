using Game.Core.Campaigns;

namespace Game.MonoGame.Screens;

/// <summary>Advances scene dialogue before exposing its campaign choices.</summary>
internal sealed class QuestDialoguePlayback
{
    private readonly Quest _quest;
    private int _lineIndex;
    private bool _choiceMade;

    public QuestDialogue Dialogue { get; private set; }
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
        if (ChoicesVisible) return false;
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
        DialogueLine[] replies = (_quest.Id, choiceId) switch
        {
            ("pasture-choice", "help") => [new("liara", "Отведи дочь к дому. За стадом я схожу сама."),
                new("farmer", "Там в изгороди лаз, за старой грушей. Через него и зайдёшь.")],
            ("pasture-choice", "refuse") => [new("liara", "До вечера соберёте вещи. Загоны оставьте открытыми."),
                new("farmer", "Слышали, соседи? Беритесь за вилы.")],
            ("citadel-briefing", "begin") => [new("commander", "На том берегу ждут сигнала. Дважды махнёшь факелом, лодки отчалят."), new("edric", "Дважды. Передай гребцам, пусть пока держатся у берега.")],
            ("bell-house", "take-testimony") => [new("edric", "Как я узнаю вашу лодку?"), new("caretaker", "У неё борт синий. Звонарь сам красил. У меня до сих пор ступеньки в синих следах.")],
            ("old-customs", "stand-with-living") => [new("edric", "Отряд остаётся со мной. Идём к некрополю."), new("caretaker", "Я соберу людей у спуска. Только как мы узнаем, что уже можно выходить?"), new("edric", "Увидите два взмаха факелом. Раньше не выходите."), new("morwen", "А я попробую добраться до архива одна.")],
            ("old-customs", "raise-watch") => [new("edric", "Слушайте все. Отведите семьи на восток. Я пойду с Морвен."), new("caretaker", "Капитан, а что мне сказать вашим людям, когда они попросят вас подождать?"), new("edric", "Скажите, что это приказ. И пусть оставят мне фонарь."), new("morwen", "Держи. Я и в темноте дорогу найду.")],
            ("dam-approach", "mark-crossing") => [new("edric", "Я привяжу платок к перилам. Здесь ещё можно пройти."), new("morwen", "Тогда ступай следом за мной. Дальше под водой не хватает двух плит.")],
            ("refugee-roll", "leave-copy") => [new("edric", "Отдай список семьям. Пусть сами проверят, все ли на месте."), new("scribe", "Начну с пекаря. У него с весны живёт ещё и сестра с детьми.")],
            ("refugee-roll", "take-list") => [new("edric", "Договорились. Читай старые адреса, я буду искать новые."), new("scribe", "Вот твоя доля. Смотри, эту семью мы дважды посчитали.")],
            ("boat-manifest", "leave-copy") => [new("edric", "Отнеси лист в Дом колокола."), new("pilot", "Сам прочту его вслух. Там половину имён и я с трудом разбираю.")],
            ("boat-manifest", "sell-rivets") => [new("edric", "Заберу скобы. Снабженец за них заплатит."), new("pilot", "Бери и те, что под скамьёй. Я их ещё вчера снял.")],
            ("sluice-register", "preserve-marks") => [new("edric", "Оставлю вам копию. Подпишете, где стояла вода?"), new("keeper", "Подпишу. Только час оставь пустым. Тут я могу соврать.")],
            ("sluice-register", "salvage-brass") => [new("edric", "Снимем планку. За латунь ещё дают деньги."), new("keeper", "Погоди. Дай хоть черту на камне провести, пока видно, где она была.")],
            _ => []
        };
        if (replies.Length > 0)
            Dialogue = new QuestDialogue(Dialogue.BackgroundKey, Dialogue.Participants,
                Dialogue.Lines.Concat(replies), Dialogue.StageBackgroundKey);
        return true;
    }
}
