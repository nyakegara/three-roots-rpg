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
            ("arrival", "begin") => [new("morwen", "Ступай с капитаном. Доведи их до мельницы и возвращайся к матери."),
                new("mother", "Он всегда срезал через луг. Крикните ему, что там теперь по горло.")],
            ("name-garden", "share-copy") => [new("morwen", "Берите и первые. Только оставьте мне подлинник."),
                new("mother", "Дайте перо. Я начну с нашего двора. Там две сестры, у них и отчества одинаковые.")],
            ("name-garden", "keep-book") => [new("morwen", "Опись останется у меня. Кого ищете, того и назовите."),
                new("mother", "А если за ним некому прийти? Вы сами посмотрите, сколько там таких.")],
            ("root-vault", "seal-path") => [new("morwen", "Заложите нижний ход камнем. До самого свода."),
                new("edric", "Там же носилки едва проходят. Как я теперь вынесу раненых?"),
                new("morwen", "Оставишь их в роще.")],
            ("root-vault", "divert-roots") => [new("morwen", "Отведите корни под пашню. Здесь оставьте место для носилок."),
                new("edric", "Я пошлю людей на поля. Может, хоть с краю успеют сжать.")],
            ("fugitives", "demand-guard") => [new("liara", "К вечеру я тоже буду там. Если кто захочет уйти с тобой, я его отпущу."),
                new("watchman", "Я останусь. И отвечать за остальных больше не стану.")],
            ("last-refrain", "lay-to-rest") => [new("morwen", "Смена окончена. Можете идти."),
                new("mother", "Я уж думала, вы забыли, что обещали. Дайте мне минутку с ним.")],
            ("last-refrain", "raise-watch") => [new("mother", "Зачем вы ударили второй раз? Он уже шёл ко мне."),
                new("morwen", "Смена, к западной стене. Первым идёт тот, кто знает дорогу.")],
            ("ferryman", "release-ferryman") => [new("morwen", "Вернёшься — оставь их здесь. Я сама за ними приду."),
                new("ferryman", "Скажешь, кого везти, и отчалим. Только выбирай сейчас, пока вода высокая.")],
            ("ferryman", "keep-ferryman") => [new("morwen", "Шестерых у переправы заберёшь сейчас. А к утру жду тебя здесь."),
                new("ferryman", "Я и вчера слышал, что это последний рейс. Хоть жене скажите, где я.")],
            ("scribe-ledger", "tell-families") => [new("morwen", "Эдрик, отнеси обе бумаги семьям. Писарь пойдёт с тобой."),
                new("scribe", "Можно я сам прочту им список? С начала. Пока я ещё никого не вычеркнул.")],
            ("scribe-ledger", "sell-silence") => [new("morwen", "Оставь кошель. Бумаги заберу я."),
                new("scribe", "Погодите. Мы же договорились, вы их сожжёте."),
                new("morwen", "Ты заплатил за молчание.")],
            ("seed-cart", "let-seeds-pass") => [new("morwen", "Пропустите его. Садовник, кто поведёт телегу обратно?"),
                new("gardener", "Я и поведу. До двора корни раздвину, а оттуда могу привезти ваших. Куда скажете."),
                new("morwen", "Тогда заедешь к тем, с кем я уже договорилась. Без моего слова тебе бойцов не дадут.")],
            ("seed-cart", "take-supplies") => [new("morwen", "Везите всё на пристань. Деньги принесёте мне."),
                new("gardener", "Постойте, хоть мешковину намочите. До вечера у них корни высохнут.")],
            ("first-watchman", "return-sign") => [new("morwen", "Вот твой знак. Ты свободен."),
                new("watchman", "Когда мы нашли последний осколок, я хотел попросить тебя об этом. А ты так радовалась, что я решил подождать до утра.")],
            ("first-watchman", "destroy-record") => [new("watchman", "Зачем ты её в огонь? Там же твоя подпись."),
                new("morwen", "Я помню, что подписала. Заступишь на рассвете.")],
            ("final-resolution", "deal") => [new("morwen", "Отдай мне караул. Тебе и твоим людям я сохраню жизнь."),
                new("liara", "Сначала пусть старший подойдёт ближе. Я хочу, чтобы он слышал мой ответ.")],
            ("final-resolution", "execute") => [new("morwen", "Сомкните кольцо. Лиару казнить."),
                new("edric", "Морвен, она уже сложила оружие."),
                new("morwen", "Я видела."),
                new("edric", "Стрелки, к причалу! Пока последняя лодка не отойдёт, держим берег."),
                new("morwen", "У тебя осталось семь лучников, капитан."),
                new("edric", "Семь. А за ними — те, кто уцелел в роще. Видишь мёртвых у сходней?"),
                new("edric", "Они всю ночь носили раненых на руках. Я спросил, кто останется со мной. Остались все.")],
            _ => []
        };
        if (replies.Length > 0)
            Dialogue = new QuestDialogue(Dialogue.BackgroundKey, Dialogue.Participants,
                Dialogue.Lines.Concat(replies), Dialogue.StageBackgroundKey);
        return true;
    }
}
