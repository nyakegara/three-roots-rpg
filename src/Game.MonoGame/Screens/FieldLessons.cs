using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal enum Lesson { Map, Hire, Battle, Mushroom, Wave, Flame, Orchid, Heal, Knight, Hunter, Fire, Vampire, Momentum, Utburd }

internal sealed class FieldLessons(string path)
{
    private sealed record Card(Lesson Topic, string Title, string Art, string[] Lines, string Tip);
    private static readonly Card[] Cards =
    [
        new(Lesson.Map, "Куда идти", "flora.thorn-guard",
            ["Наведите мышь на дорогу. Увидите путь героя.",
             "Щёлкните, чтобы отправиться туда.",
             "Удерживайте Alt, чтобы увидеть проходы."],
            "M — карта местности. J — журнал заданий."),
        new(Lesson.Map, "Как разделить отряд", "human.longbow",
            ["Внизу пять мест для войск. Перетащите отряд",
             "на свободное место с зажатым Shift.",
             "Выберите, сколько бойцов перейдёт туда."],
            "Чтобы объединить отряды одного вида,\nперетащите один на другой без Shift."),
        new(Lesson.Hire, "Цена доверия", "flora.sprout",
            ["Репутация влияет на цены у своей фракции.",
             "Каждое очко даёт скидку 10%. При репутации",
             "ниже нуля за найм придётся доплатить."],
            "Ипомея стоит 20 золотых. При репутации +2\nза неё попросят 16. У чужих скидки нет."),
        new(Lesson.Hire, "Сила отряда", "human.banner-knight",
            ["Урон в карточке указан за одного бойца.",
             "Десять лучников вместе наносят 40 урона.",
             "С потерями сила отряда уменьшается."],
            "Выберите бойца в здании найма, чтобы\nузнать о его способностях."),
        new(Lesson.Battle, "Кто ходит первым", "flora.pod-slinger",
            ["Вверху справа видна очередь ходов.",
             "Бойцы с высокой инициативой ходят раньше.",
             "Число под отрядом — сколько бойцов живы."],
            "Перед атакой наведите мышь на противника\nи проверьте прогноз урона."),
        new(Lesson.Battle, "Высота и укрытия", "human.longbow",
            ["Стреляя сверху вниз, лучник достаёт цель",
             "на девятой клетке вместо седьмой.",
             "Камни ниже стрелка не мешают выстрелу."],
            "В кустах цель защищена от дальнего выстрела.\nПодойдите вплотную или выберите другую цель."),
        new(Lesson.Mushroom, "Гриб-сновидец", "flora.root-warden",
            ["При попадании есть шанс 1 из 8 подчинить",
             "вражеский отряд на три раунда."],
            "Пока действует магия, отдавайте отряду\nприказы. Затем он вернётся к противнику."),
        new(Lesson.Wave, "Волна Нахцерера", "undead.nachzehrer",
            ["Волна поражает всех врагов в радиусе",
             "четырёх клеток. Нахцерер теряет 10%",
             "своих текущих ОЗ."],
            "Нажмите A в ход Нахцерера, когда рядом\nсоберутся несколько отрядов."),
        new(Lesson.Flame, "Пламенный цветок", "flora.ember-bloom",
            ["Выстрел поджигает цель. Огонь наносит",
             "урон ещё три хода этого отряда."],
            "Цифра рядом с пламенем показывает,\nсколько ходов осталось до конца горения."),
        new(Lesson.Orchid, "Орхидея-ассасин", "flora.pod-slinger",
            ["При ударе есть шанс 1 из 6 оглушить",
             "противника. Он пропустит следующий ход."],
            "Над оглушённым отрядом кружатся звёзды."),
        new(Lesson.Heal, "Лечение", "flora.sprout",
            ["В ход целителя нажмите H и укажите раненый",
             "союзный отряд. Лечение заменит атаку.",
             "Расстояние до союзника не важно."],
            "Ипомея вернёт 8 ОЗ. Отряд должен быть жив.\nСебя целитель лечить не может."),
        new(Lesson.Knight, "Рыцарь знамени", "human.banner-knight",
            ["Доспехи снижают урон от дальних атак",
             "на 20%. Вместо 50 ОЗ рыцарь потеряет 40."],
            "Выведите рыцаря вперёд под обстрел,\nпока остальные обходят противника."),
        new(Lesson.Hunter, "Ловчий", "human.order-hunter",
            ["Ловчий наносит стрелкам на 50% больше",
             "урона. Шанс уклониться от удара — 10%."],
            "Ищите проход к стрелкам на фланге."),
        new(Lesson.Fire, "Инквизитор", "human.inquisitor",
            ["Вплотную инквизитор бьёт молотом.",
             "Святой огонь достаёт до шестой клетки."],
            "Наведите мышь на врага, чтобы увидеть\nурон перед атакой."),
        new(Lesson.Vampire, "Ветала", "undead.vetala",
            ["При атаке ветала восстанавливает ОЗ",
             "в размере 20% от нанесённого урона."],
            "Чем сильнее удар, тем больше здоровья\nвернётся отряду."),
        new(Lesson.Momentum, "Асура-прета", "undead.asura-preta",
            ["Уничтожив вражеский отряд, асура-прета",
             "в следующий ход пройдёт на 3 клетки дальше."],
            "Добейте ослабленный отряд, чтобы затем\nпрорваться к стрелкам."),
        new(Lesson.Utburd, "Утбурд", "undead.utburd",
            ["Нажмите H и выберите раненый отряд.",
             "Утбурд вернёт ему 10 ОЗ вместо атаки."],
            "Лечить можно живой союзный отряд на любом\nрасстоянии. Себя утбурд лечить не может.")
    ];

    private static readonly Rectangle Back = new(252, 514, 156, 44), Next = new(800, 514, 228, 44),
        Skip = new(421, 514, 366, 44);
    private int _seen = Read(path);
    private int _start, _end;
    internal int Index { get; private set; }
    internal bool Visible { get; private set; }
    private bool _manual;

    private static int Read(string file)
    {
        try { return File.Exists(file) && int.TryParse(File.ReadAllText(file), out int value) ? value : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    internal void OpenRecruit(string id)
    {
        if (_seen == -1) return;
        var topic = id switch
        {
            "flora.sprout" => Lesson.Heal,
            "undead.utburd" => Lesson.Utburd,
            "human.banner-knight" => Lesson.Knight,
            "human.order-hunter" => Lesson.Hunter,
            "human.inquisitor" => Lesson.Fire,
            "undead.vetala" => Lesson.Vampire,
            "undead.asura-preta" => Lesson.Momentum,
            "flora.root-warden" => Lesson.Mushroom,
            "flora.pod-slinger" => Lesson.Orchid,
            "flora.ember-bloom" => Lesson.Flame,
            "undead.nachzehrer" => Lesson.Wave,
            _ => (Lesson?)null
        };
        if (topic.HasValue) Open(topic.Value);
    }

    internal void Open(Lesson topic, bool manual = false)
    {
        if (!manual && (_seen & (1 << (int)topic)) != 0) return;
        _manual = manual;
        Visible = true;
        Index = Array.FindIndex(Cards, c => c.Topic == topic);
        _start = manual ? 0 : Index;
        _end = manual ? Cards.Length - 1 : Array.FindLastIndex(Cards, c => c.Topic == topic);
    }

    internal void Update(Point mouse, bool click, KeyboardState keys, KeyboardState previous)
    {
        bool Press(Keys key) => keys.IsKeyDown(key) && previous.IsKeyUp(key);
        bool skip = click && Skip.Contains(mouse);
        if (!skip && !Press(Keys.Escape) && !Press(Keys.F2))
        {
            if (Press(Keys.Left) || click && Back.Contains(mouse))
                { Index = Math.Max(_start, Index - 1); return; }
            else if (Press(Keys.Right) || Press(Keys.Enter) || click && Next.Contains(mouse))
            {
                if (Index < _end) { Index++; return; }
            }
            else return;
        }
        Visible = false;
        if (_manual) return;
        _seen |= skip ? -1 : 1 << (int)Cards[Index].Topic;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, _seen.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal void Draw(PixelCanvas canvas, AssetCatalog assets)
    {
        var font = new PixelFont(canvas);
        var gold = new Color(236, 196, 123);
        var card = Cards[Index];
        canvas.Rect(0, 0, 1280, 720, Color.Black * .56f);
        canvas.Rect(220, 130, 840, 458, new Color(24, 28, 27));
        canvas.Frame(220, 130, 840, 458, new Color(168, 126, 67), 3);
        canvas.Frame(227, 137, 826, 444, gold * .38f, 1);
        font.Draw($"ОБУЧЕНИЕ   /   {Index - _start + 1} ИЗ {_end - _start + 1}", 255, 166, gold, 2);
        font.Draw(_manual ? "F2    ЗАКРЫТЬ" : "F2   К ИГРЕ", 846, 166, gold, 2);
        canvas.Rect(254, 202, 772, 1, gold * .45f);
        canvas.Rect(255, 236, 174, 218, new Color(43, 52, 45));
        canvas.Frame(255, 236, 174, 218, gold * .6f, 2);
        assets.TryDrawCropped(canvas, "unit." + card.Art, new Rectangle(266, 249, 152, 192));
        font.Draw(card.Title.ToUpperInvariant(), 458, 237, gold, 3);
        for (int i = 0; i < card.Lines.Length; i++)
            font.Draw(card.Lines[i].ToUpperInvariant(), 458, 294 + 27 * i, Color.Wheat, 2);
        canvas.Rect(458, 389, 4, 58, gold);
        int y = 393;
        foreach (var line in card.Tip.Split('\n'))
        {
            font.Draw(line.ToUpperInvariant(), 474, y, new Color(177, 213, 176), 2);
            y += 26;
        }
        void Button(Rectangle r, string label, bool active)
        {
            if (!active) return;
            canvas.Rect(r.X, r.Y, r.Width, r.Height, new Color(62, 49, 33));
            canvas.Frame(r.X, r.Y, r.Width, r.Height, gold * .75f, 1);
            font.Draw(label, r.Center.X - label.Length * 6, r.Y + 14, gold, 2);
        }
        Button(Back, "НАЗАД", Index > _start);
        Button(Skip, _manual ? "ESC   ЗАКРЫТЬ" : "ПРОПУСТИТЬ ОБУЧЕНИЕ", true);
        Button(Next, Index == _end ? "ENTER   К ИГРЕ" : "ENTER   ДАЛЕЕ", true);
    }
}
