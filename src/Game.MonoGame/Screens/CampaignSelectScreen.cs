using Game.Core.Persistence;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal sealed class CampaignSelectScreen : IGameScreen
{
    internal static readonly string[] Chapters = ["flora-01", "human-01", "undead-01"];
    private static readonly string[] Names = ["ЛИАРА", "ЭДРИК", "МОРВЕН"];
    private static readonly string[] Titles = ["ЗАЩИТА ОСТРОВА", "ГРАНИЦА РАССВЕТА", "САД БЕЗ РАССВЕТА"];
    private static readonly string[] Actors = [AssetCatalog.FloraHero, AssetCatalog.HumanHero, AssetCatalog.UndeadHero];
    private static readonly string[][] Intro =
    [
        ["На берег высадились люди.", "Лиара спешит на помощь", "защитникам острова."],
        ["Вода прибывает. В списке", "на эвакуацию Эдрик", "не находит целых улиц."],
        ["Морвен снова дома.", "Пока её не было, корни", "вскрыли старые склепы."]
    ];
    private static readonly string[] Items = ["ПРОДОЛЖИТЬ", "КАМПАНИИ", "ТАБЛИЦА ЛИДЕРОВ", "ДОСТИЖЕНИЯ", "НАСТРОЙКИ", "ВЫХОД"];
    private static readonly Color Gold = new(228, 185, 113), Paper = new(255, 239, 205),
        Brass = new(154, 118, 71), Ink = new(20, 19, 25), Muted = new(177, 166, 149);
    private static readonly Rectangle Back = new(536, 621, 208, 44);
    private enum Page { Home, Cards, Ranking, Achievements, Settings, Saves, ConfirmNew }
    private readonly PixelCanvas _canvas;
    private readonly AssetCatalog _assets;
    private readonly PixelFont _font;
    private readonly CampaignProfileLoadResult _profile;
    private readonly IReadOnlyList<CampaignSlot> _slots;
    private int _saveIndex = -1, _saveOffset;
    private bool _accept;
    internal Action<CampaignSlot>? ContinueRun { get; init; }
    internal bool LoadError { get; set; }
    private static readonly Rectangle Latest = new(303, 150, 674, 46);
    private static readonly Rectangle NewGame = new(375, 370, 530, 50);
    private static readonly Rectangle Cancel = new(375, 438, 530, 50);
    private static Rectangle SaveRow(int i) => new(268, 213 + 87 * i, 744, 78);
    private const int VisibleSaves = 4;
    private readonly LeaderboardStore? _scores;
    private readonly Action<string> _start;
    private readonly Action _exit, _toggle;
    internal Action? OpenSound { get; init; }
    private int _setting;
    private readonly Func<bool> _fullscreen;
    private Page _page;
    private int _item, _chapter;
    private KeyboardState _keys;
    private MouseState _mouse;
    private float _time;
    private IReadOnlyList<ScoreEntry> _rows = [];
    private bool _scoreError;
    private int Theme => _profile.OpenChapter - 1;

    public CampaignSelectScreen(PixelCanvas canvas, AssetCatalog assets, CampaignProfileLoadResult profile,
        IReadOnlyList<CampaignSlot>? slots, LeaderboardStore? scores, Action<string> start, Action exit, Action toggle, Func<bool> fullscreen)
    {
        _canvas = canvas;
        _assets = assets;
        _font = new PixelFont(canvas);
        _profile = profile;
        _slots = slots ?? [];
        _scores = scores;
        _start = start;
        _exit = exit;
        _toggle = toggle;
        _fullscreen = fullscreen;
        _item = _slots.Count == 0 ? 1 : 0;
        _chapter = Theme;
    }

    internal static CampaignSelectScreen Preview(PixelCanvas canvas, AssetCatalog assets)
    {
        var mode = Environment.GetEnvironmentVariable("THREEROOTS_MENU") ?? "cards3";
        var profile = new CampaignProfileLoadResult(true, mode.EndsWith('3'), null, null, [], mode == "achievements" ? ["flora-victory", "edric-archive", "morwen-seeds"] : [], mode.EndsWith('2'));
        CampaignSlot[] samples = [
            new("undead-01", "", DateTime.UtcNow, 4, 5, 6, true),
            new("human-01", "", DateTime.UtcNow.AddHours(-2), 3, 3, 5),
            new("flora-01", "", DateTime.UtcNow.AddDays(-1), 2, 2, 3),
            new("undead-01", "", DateTime.UtcNow.AddDays(-2), 1, 0, 1)
        ];
        var screen = new CampaignSelectScreen(canvas, assets, profile, mode.StartsWith("saves") ? samples : null, null, _ => { }, () => { }, () => { }, () => true);
        screen._page = mode == "achievements" ? Page.Achievements : mode.StartsWith("saves") ? Page.Saves : mode.StartsWith("cards") ? Page.Cards : mode.StartsWith("rank") ? Page.Ranking : Page.Home;
        if (mode == "ranking")
        {
            screen._page = Page.Ranking;
            screen._rows = [new("flora-01", "Лиара", 1820, completedAt: DateTimeOffset.Now),
                new("flora-01", "Лиара", 1260)];
        }
        return screen;
    }

    private static Rectangle Button(int i) => new(460, 243 + i * 58, 360, 48);
    private static Rectangle Card(int i) => new(102 + 372 * i, 101, 332, 498);
    private static Rectangle Tab(int i) => new(253 + 260 * i, 152, 254, 44);

    private void ReadRanking()
    {
        _scoreError = false;
        try { _rows = _scores?.GetTop(Chapters[_chapter], 10) ?? []; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _rows = [];
            _scoreError = true;
        }
    }

    private void Launch(int i)
    {
        if (i > Theme) return;
        _chapter = i;
        if (_slots.Any(slot => slot.Id == Chapters[i] || slot.Suspended))
        {
            _accept = false;
            _page = Page.ConfirmNew;
        }
        else _start(Chapters[i]);
    }

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {
        _time = (_time + elapsedSeconds) % 3600;
        bool Key(Keys key) => keyboard.IsKeyDown(key) && _keys.IsKeyUp(key);
        var click = mouse.LeftButton == ButtonState.Pressed && _mouse.LeftButton == ButtonState.Released;
        var moved = mouse.Position != _mouse.Position || click;
        var confirm = Key(Keys.Enter) || Key(Keys.Space);
        var delta = Key(Keys.Up) || Key(Keys.Left) ? -1 : Key(Keys.Down) || Key(Keys.Right) ? 1 : 0;
        if (Key(Keys.Escape) || _page != Page.Home && (Key(Keys.Back) || click && Back.Contains(mouse.Position)))
        {
            if (_page != Page.Home) _page = _page == Page.ConfirmNew ? Page.Cards : Page.Home;
        }
        else if (_page == Page.Saves)
        {
            var wheel = Math.Sign(_mouse.ScrollWheelValue - mouse.ScrollWheelValue);
            if (Key(Keys.Home)) _saveIndex = -1;
            _saveIndex = Math.Clamp(_saveIndex + delta + wheel, -1, _slots.Count - 1);
            if (click)
            {
                if (Latest.Contains(mouse.Position)) _saveIndex = -1;
                else
                {
                    for (int i = 0; i < VisibleSaves && i + _saveOffset < _slots.Count; i++)
                        if (SaveRow(i).Contains(mouse.Position))
                        {
                            _saveIndex = i + _saveOffset;
                            confirm = true;
                        }
                }
            }
            _saveOffset = Math.Clamp(_saveOffset, Math.Max(0, _saveIndex - VisibleSaves + 1), Math.Max(0, _saveIndex));
            if (confirm || click && Latest.Contains(mouse.Position))
                ContinueRun?.Invoke(_slots[Math.Max(0, _saveIndex)]);
        }
        else if (_page == Page.ConfirmNew)
        {
            if (delta != 0) _accept = delta < 0;
            if (click && NewGame.Contains(mouse.Position) || confirm && _accept) _start(Chapters[_chapter]);
            else if (click && Cancel.Contains(mouse.Position) || confirm) _page = Page.Cards;
        }
        else if (Key(Keys.A)) _page = _page == Page.Achievements ? Page.Home : Page.Achievements;
        else if (_page is Page.Home or Page.Cards && (Key(Keys.D1) || Key(Keys.NumPad1))) Launch(0);
        else if (_page is Page.Home or Page.Cards && (Key(Keys.D2) || Key(Keys.NumPad2))) Launch(1);
        else if (_page is Page.Home or Page.Cards && (Key(Keys.D3) || Key(Keys.NumPad3))) Launch(2);
        else if (_page == Page.Home)
        {
            int first = _slots.Count == 0 ? 1 : 0;
            _item = Math.Clamp(_item + delta, first, Items.Length - 1);
            for (var i = first; moved && i < Items.Length; i++)
                if (Button(i).Contains(mouse.Position)) _item = i;
            if (confirm || click && Button(_item).Contains(mouse.Position))
            {
                if (_item == 0 && _slots.Count > 0)
                {
                    _saveIndex = -1;
                    _saveOffset = 0;
                    _page = Page.Saves;
                }
                else if (_item == 5) _exit();
                else
                {
                    _page = (Page)_item;
                    _chapter = Theme;
                    if (_page == Page.Ranking) ReadRanking();
                }
            }
        }
        else if (_page == Page.Cards)
        {
            _chapter = Math.Clamp(_chapter + delta, 0, Theme);
            for (var i = 0; moved && i <= Theme; i++)
                if (Card(i).Contains(mouse.Position)) _chapter = i;
            if (confirm || click && Card(_chapter).Contains(mouse.Position)) Launch(_chapter);
        }
        else if (_page == Page.Ranking)
        {
            var next = Math.Clamp(_chapter + delta, 0, 2);
            for (var i = 0; click && i < 3; i++)
                if (Tab(i).Contains(mouse.Position)) next = i;
            if (next != _chapter) { _chapter = next; ReadRanking(); }
        }
        else if (_page == Page.Settings)
        {
            _setting = Math.Clamp(_setting + delta, 0, 1);
            for (int i = 0; moved && i < 2; i++)
                if (Button(i).Contains(mouse.Position)) _setting = i;
            if (confirm || click && Button(_setting).Contains(mouse.Position))
            {
                if (_setting == 0) OpenSound?.Invoke();
                else _toggle();
            }
        }
        _mouse = mouse;
        _keys = keyboard;
    }

    private void Label(string value, int x, int y, Color color, int size = 2) =>
        _font.Draw(value, x - (value.Length * 6 - 1) * size / 2, y, color, size);

    private void Panel(Rectangle r, bool active)
    {
        _canvas.Rect(r.X, r.Y, r.Width, r.Height, Ink * .95f);
        _canvas.Frame(r.X, r.Y, r.Width, r.Height, active ? Gold : Brass, 2);
        _canvas.Frame(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12, Brass, 1);
        foreach (var x in new[] { r.Left, r.Right - 2 })
            foreach (var y in new[] { r.Top, r.Bottom - 2 })
                Diamond(x, y, 5, Gold);
    }

    private void Diamond(int x, int y, int r, Color color)
    {
        for (var i = -r; i <= r; i++)
        {
            int a = r - Math.Abs(i);
            _canvas.Rect(x - a, y + i, a * 2 + 1, 1, color);
        }
    }

    private void Row(Rectangle r, string label, bool active, bool enabled = true)
    {
        if (active)
        {
            _canvas.Rect(r.X, r.Y, r.Width, r.Height, new Color(90, 62, 36));
            _canvas.Frame(r.X, r.Y, r.Width, r.Height, Gold, 2);
            Diamond(r.Left + 18, r.Center.Y, 4, Gold);
            Diamond(r.Right - 18, r.Center.Y, 4, Gold);
        }
        Label(label, r.Center.X, r.Center.Y - 7, !enabled ? new Color(125, 119, 111) : active ? Paper : Muted);
    }

    private void DrawSaves()
    {
        Panel(new Rectangle(214, 58, 852, 548), true);
        Label("СОХРАНЕНИЯ", 640, 97, Gold, 3);
        var latest = _slots[0];
        Row(Latest, "ПРОДОЛЖИТЬ  /  " + Names[Array.IndexOf(Chapters, latest.Id)], _saveIndex == -1);
        for (int i = 0; i < VisibleSaves && i + _saveOffset < _slots.Count; i++)
        {
            var index = i + _saveOffset;
            var slot = _slots[index];
            var r = SaveRow(i);
            var chapter = Array.IndexOf(Chapters, slot.Id);
            var focus = _saveIndex == index || r.Contains(_mouse.Position);
            _canvas.Rect(r.X, r.Y, r.Width, r.Height, focus ? new Color(82, 58, 36) : new Color(41, 33, 30));
            _canvas.Frame(r.X, r.Y, r.Width, r.Height, focus ? Gold : Brass, focus ? 2 : 1);
            _assets.TryDrawCropped(_canvas, Actors[chapter], new Rectangle(r.X + 13, r.Y + 6, 62, 66));
            _font.Draw(Names[chapter] + "  /  " + Titles[chapter], r.X + 87, r.Y + 14, Gold);
            _font.Draw($"УР. {slot.Level}   БОЁВ {slot.Battles}   ЗАДАНИЙ {slot.Quests}", r.X + 87, r.Y + 46, Paper);
            var date = slot.WrittenUtc.ToLocalTime();
            Label(slot.Suspended ? "НА ПАУЗЕ" : date.ToString("dd.MM.yyyy"), r.Right - 92, r.Y + 15, Paper);
            Label(slot.Suspended ? "В ИГРЕ" : date.ToString("HH:mm:ss"), r.Right - 92, r.Y + 46, Gold);
        }
        Label($"СТРЕЛКИ ИЛИ КОЛЕСО — ВЫБОР    ENTER — ЗАГРУЗИТЬ    {Math.Max(0, _saveIndex) + 1} / {_slots.Count}",
            640, 573, Paper, 1);
    }

    public void Draw()
    {
        DrawLandscape();
        if (_page == Page.Home)
        {
            Panel(new Rectangle(424, 84, 432, 550), true);
            DrawTitle();
            for (var i = 0; i < Items.Length; i++) Row(Button(i), Items[i], _item == i, i != 0 || _slots.Count > 0);
            Label(LoadError ? "СОХРАНЕНИЕ НЕ УДАЛОСЬ ОТКРЫТЬ" : _profile.Message ?? (_slots.Count == 0 ? "ВЫБЕРИТЕ КАМПАНИЮ" : "ПРОДОЛЖИТЬ  /  " + Titles[Array.IndexOf(Chapters, _slots[0].Id)]), 640, 601, Gold, 1);
            return;
        }

        _canvas.Rect(0, 0, 1280, 720, Color.Black * .52f);
        if (_page == Page.Cards)
        {
            Label("НОВАЯ КАМПАНИЯ", 640, 42, Paper, 3);
            for (int i = 0; i < 3; i++) DrawCard(i);
        }
        else if (_page == Page.Saves) DrawSaves();
        else if (_page == Page.ConfirmNew)
        {
            Panel(new Rectangle(285, 158, 710, 390), true);
            Label("НОВАЯ ИГРА", 640, 200, Gold, 3);
            Label(Titles[_chapter], 640, 253, Paper);
            Label("ПРЕЖНИЕ СОХРАНЕНИЯ ОСТАНУТСЯ В СПИСКЕ.", 640, 305, Paper);
            if (_slots.Any(s => s.Suspended))
                Label("ТЕКУЩАЯ ИГРА ЗАКРОЕТСЯ. ОСТАНЕТСЯ АВТОСОХРАНЕНИЕ.", 640, 337, Gold, 1);
            Row(NewGame, "НАЧАТЬ СНАЧАЛА", _accept || NewGame.Contains(_mouse.Position));
            Row(Cancel, "ОТМЕНА", !_accept && !NewGame.Contains(_mouse.Position));
        }
        else
        {
            Panel(new Rectangle(214, 58, 852, 548), true);
            Label(Items[(int)_page], 640, 98, Gold, 3);
            if (_page == Page.Ranking) DrawRanking();
            else if (_page == Page.Settings)
            {
                Row(Button(0), "ЗВУК", _setting == 0);
                Row(Button(1), _fullscreen() ? "ПОЛНЫЙ ЭКРАН" : "ОКНО 1280 / 720", _setting == 1);
                Label("F10 — ЗВУК В ИГРЕ", 640, 405, Paper);
                Label("F11 — СМЕНИТЬ РЕЖИМ ЭКРАНА", 640, 443, Paper);
            }
            else
            {
                DrawAchievements();
            }
        }
        Panel(Back, Back.Contains(_mouse.Position));
        Label("ESC  НАЗАД", 640, 636, Paper);
    }

    private void DrawAchievements()
    {
        var list = CampaignProfileStore.Achievements;
        var count = list.Count(a => _profile.AchievementIds.Contains(a.Id));
        Label($"ОТКРЫТО  {count} / {list.Count}", 640, 134, Paper, 1);
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            bool earned = _profile.AchievementIds.Contains(a.Id);
            int x = 238 + i % 2 * 408, y = 158 + i / 2 * 70;
            _canvas.Rect(x, y, 396, 64, earned ? new Color(65, 47, 33) : new Color(32, 29, 37));
            _canvas.Frame(x, y, 396, 64, earned ? Gold : new Color(83, 69, 60), 1);
            if (!earned && a.IsSecret)
            {
                Diamond(x + 33, y + 32, 21, Brass);
                Diamond(x + 33, y + 32, 19, Ink);
                _font.Draw("?", x + 27, y + 24, Gold, 2);
                _font.Draw("СКРЫТОЕ ДОСТИЖЕНИЕ", x + 68, y + 24, Muted, 2);
                continue;
            }
            _assets.TryDrawCropped(_canvas, a.Icon, new Rectangle(x + 6, y + 5, 54, 54));
            if (!earned) _canvas.Rect(x + 5, y + 4, 56, 56, Ink * .53f);
            _font.Draw(a.Title, x + 68, y + 11, earned ? Gold : Paper, 2);
            _font.Draw(a.Description, x + 68, y + 36, earned ? Paper : Muted, 2);
            Diamond(x + 379, y + 17, 6, earned ? Gold : Brass);
            if (!earned) Diamond(x + 379, y + 17, 4, Ink);
        }
        Label("НАГРАДЫ МОРВЕН ЗАПИСЫВАЮТСЯ ПОСЛЕ ПОБЕДЫ В ГЛАВЕ", 640, 584, Muted, 1);
    }

    private void DrawRanking()
    {
        for (var i = 0; i < 3; i++) Row(Tab(i), Names[i], i == _chapter);
        Label(Titles[_chapter], 640, 219, Paper);
        if (_rows.Count == 0)
        {
            Label(_scoreError ? "НЕ УДАЛОСЬ ПРОЧИТАТЬ РЕЗУЛЬТАТЫ" : "ПОКА НЕТ ПОБЕД", 640, 365, Gold);
            if (!_scoreError) Label("ЗДЕСЬ ПОЯВЯТСЯ 10 ЛУЧШИХ ПРОХОЖДЕНИЙ", 640, 409, Muted);
            return;
        }
        void Entry(int y, string place, string hero, string score, string date, Color color)
        {
            Label(place, 330, y, color);
            Label(hero, 485, y, color);
            Label(score, 655, y, color);
            Label(date, 858, y, color);
        }
        Entry(256, "МЕСТО", "ГЕРОЙ", "ОЧКИ", "ДАТА И ВРЕМЯ", Gold);
        for (var i = 0; i < _rows.Count; i++)
        {
            var name = _rows[i].PlayerName.Replace('\n', ' ').Replace('\r', ' ');
            Entry(292 + i * 30, (i + 1).ToString(), name[..Math.Min(name.Length, 17)], _rows[i].Score.ToString(),
                _rows[i].CompletedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "-", Paper);
        }
    }

    private void DrawCard(int i)
    {
        var r = Card(i);
        var x = r.Center.X;
        var locked = i > Theme;
        Panel(r, _chapter == i);
        var portrait = !locked && _assets.TryDraw(_canvas, "menu.silhouette." + i,
            new Rectangle(r.X + 16, 117, 300, 300));
        if (!portrait)
        {
            _assets.TryDraw(_canvas, "menu.card." + i, new Rectangle(r.X + 16, 117, 300, 360));
            _canvas.Rect(r.X + 16, 117, 300, 360, Ink * (locked ? .83f : .23f));
        }
        for (int j = 0; j < 48; j++)
            _canvas.Rect(r.X + 16, (portrait ? 321 : 381) + j * 2, 300, 2, Ink * (j / 47f));
        _canvas.Rect(x - 65, 117, 130, 36, Ink);
        Label("ГЛАВА " + new string('I', i + 1), x, 128, Gold);
        if (locked)
        {
            for (int j = -4; j <= 4; j++)
                _canvas.Rect(x + j * 5 - 3, 244 + j * j / 2, 7, Math.Abs(j) == 4 ? 25 : 7, Brass);
            _canvas.Rect(x - 37, 275, 74, 58, Ink);
            _canvas.Frame(x - 37, 275, 74, 58, Gold, 3);
            Diamond(x, 297, 7, Gold);
            _canvas.Rect(x - 3, 299, 7, 17, Gold);
            Label("ЗАКРЫТО", x, 431, Muted);
            Label("Пройдите главу " + new string('I', i), x, 501, Paper);
            return;
        }
        if (!portrait)
        {
            var slot = new Rectangle(x - 110, 164, 220, 228);
            slot.Y += slot.Bottom - _assets.GetCroppedDestination(Actors[i], slot).Bottom;
            _assets.TryDrawCropped(_canvas, Actors[i], slot);
        }
        _canvas.Rect(x - 115, 404, 230, 1, _chapter == i ? Gold : Brass);
        Diamond(x, 404, 4, Gold);
        Label(Names[i], x + 2, 424, Ink, 3);
        Label(Names[i], x, 422, Paper, 3);
        Label(Titles[i], x, 462, Gold);
        for (var j = 0; j < 3; j++) Label(Intro[i][j], x, 502 + j * 23, Paper);
        if (_chapter == i) Diamond(x, 581, 5, Gold);
    }

    private static readonly string[] Lettering =
    [
        "111111111/110111011/100111001/000111000/000111000/000111000/000111000/000111000/000111000/000111000/001111100",
        "111111110/011000111/011000011/011000011/011000111/011111110/011000000/011000000/011000000/011000000/111100000",
        "111000111/011000110/011000110/011001110/011011110/011110110/011100110/011000110/011000110/011000110/111000111",
        "111100111/011000110/011001100/011011000/011110000/011111000/011011000/011001100/011000110/011000110/111100111",
        "001111100/011000110/111000111/110000011/110000011/110000011/110000011/110000011/111000111/011000110/001111100",
        "111000111/011000110/011000110/011000110/011000110/011111110/011000110/011000110/011000110/011000110/111000111",
        "001111111/011000110/110000110/110000110/011000110/001111110/000110110/001100110/011000110/011000110/111000111"
    ];

    private void DrawTitle()
    {
        int x = 450;
        foreach (var letter in "ТРИ КОРНЯ")
        {
            if (letter == ' ') { x += 36; continue; }
            var rows = Lettering["ТРИКОНЯ".IndexOf(letter)].Split('/');
            for (int y = 0; y < rows.Length; y++)
                for (int j = 0; j < 9; j++)
                    if (rows[y][j] == '1')
                        _canvas.Rect(x + j * 4, 137 + y * 4, 4, 4, y < 8 ? Paper : Gold);
            x += 44;
        }
        for (int d = -1; d <= 1; d += 2)
        {
            _canvas.Rect(d < 0 ? 476 : 672, 211, 132, 2, Brass);
            for (var j = 0; j < 5; j++) _canvas.Rect(638 + d * (j + 1) * 4, 204 + j * 4, 4, 4, Gold);
        }
        _canvas.Rect(638, 195, 4, 29, Gold);
    }

    private void DrawLandscape()
    {
        _assets.TryDraw(_canvas, "menu." + Theme, new Rectangle(0, 0, 1280, 720));
        float t = _time;
        if (Theme < 2)
        {
            for (int i = 0; i < 145; i++)
            {
                var x = i * 157 % 1230;
                var y = 490 + i * 51 % 212;
                if (Theme == 0 ? y < 538 || x < 280 || x > 1100 : x > 894 && y > 544 || x < 302 && y < 503) continue;
                _canvas.Rect(x + (int)(6 * MathF.Sin(t * 2 + i)), y, 4 + i % 19, 2,
                    (Theme == 0 ? Paper : Gold) * Math.Max(0, .56f * MathF.Sin(i + t * 2)));
            }
        }
        if (Theme == 0)
            for (int i = 0; i < 58; i++)
            {
                float p = (t * .95f + i * .627f) % 1;
                _canvas.Rect(1165 + i * 23 % 42 - (int)(35 * p), 333 + (int)(p * 175), 2, 8, Color.White * .25f);
            }
        for (int i = 0; i < 65; i++)
        {
            int x = i * 381 % 1380 - 50 + (int)(MathF.Sin(t * .6f + i) * 28);
            int y = ((i * 127 + (int)(t * (Theme == 2 ? 38 : -12))) % 740 + 740) % 740 - 10;
            float alpha = .5f + .46f * MathF.Sin(i + t * 2);
            if (Theme == 2)
            {
                _canvas.Rect(x, y, 5, 3, Paper * alpha);
                _canvas.Rect(x + 3, y + 2, 3, 2, Color.Pink * alpha);
            }
            else if (Theme == 0 || y > 340)
            {
                _canvas.Rect(x - 2, y - 2, 6, 6, Gold * (.25f * alpha));
                _canvas.Rect(x, y, 2, 2, Paper * alpha);
            }
        }
    }
}
