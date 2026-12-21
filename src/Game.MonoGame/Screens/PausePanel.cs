using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal enum PanelAction { None, Resume, MainMenu }

internal sealed class PausePanel
{
    private static readonly string[] Labels = ["ОБЩАЯ ГРОМКОСТЬ", "МУЗЫКА", "ЭФФЕКТЫ"];
    private static readonly Color Gold = new(238, 195, 115), Ink = new(27, 21, 28), Brass = new(146, 104, 60);
    private const int Left = 621, Width = 210;
    private readonly string _path;
    private AudioSettings _saved;
    private int _selected, _drag = -1;
    private bool _pause, _failed, _guide, _fromPause;
    private static readonly Rectangle GuideButton = new(350, 433, 580, 35);

    internal void OpenGuide()
    {
        Open(true);
        _guide = true;
    }
    internal bool Visible { get; private set; }
    internal AudioSettings Settings { get; private set; }
    internal bool PreviewEffect { get; private set; }

    internal PausePanel(string path)
    {
        _path = path;
        Settings = _saved = AudioSettings.Load(path);
    }

    internal void Open(bool pause)
    {
        _guide = _fromPause = false;
        _pause = pause;
        _selected = 0;
        _drag = -1;
        Visible = true;
        _failed = false;
    }

    private int Level(int i) => i switch { 0 => Settings.Master, 1 => Settings.Music, _ => Settings.Effects };
    private void Adjust(int i, int level)
    {
        var value = Math.Clamp(level, 0, 100);
        Settings = i switch
        {
            0 => Settings with { Master = value },
            1 => Settings with { Music = value },
            _ => Settings with { Effects = value }
        };
    }

    internal bool Save()
    {
        if (Settings == _saved) return true;
        if (!Settings.Save(_path)) return false;
        _saved = Settings;
        return true;
    }

    private static Rectangle Row(int i) => i switch
    {
        < 3 => new(350, 195 + 59 * i, 580, 50),
        3 => new(350, 385, 280, 46),
        4 => new(650, 385, 280, 46),
        5 => new(350, 470, 580, 48),
        _ => new(350, 530, 580, 48)
    };

    internal PanelAction Update(MouseState mouse, bool clicked, KeyboardState keys, KeyboardState previous)
    {
        bool Press(Keys k) => keys.IsKeyDown(k) && previous.IsKeyUp(k);
        PreviewEffect = false;
        if (_guide)
        {
            if (Press(Keys.Escape) || Press(Keys.F1) || Press(Keys.Enter) ||
                clicked && new Rectangle(450, 585, 380, 45).Contains(mouse.Position))
            {
                _guide = false;
                if (!_fromPause) { Visible = false; return PanelAction.Resume; }
            }
            return PanelAction.None;
        }
        if (_pause && (Press(Keys.F1) || clicked && GuideButton.Contains(mouse.Position)))
        {
            _guide = _fromPause = true;
            _drag = -1;
            return PanelAction.None;
        }
        var last = _pause ? 6 : 5;
        if (Press(Keys.Up)) _selected = Math.Max(0, _selected - 1);
        if (Press(Keys.Down)) _selected = Math.Min(last, _selected + 1);
        int hit = -1;
        for (int i = 0; i <= last; i++)
            if (Row(i).Contains(mouse.Position)) hit = i;
        if (clicked && hit >= 0)
        {
            _selected = hit;
            if (hit < 3 && mouse.X >= Left - 12) _drag = hit;
        }
        if (_drag >= 0)
        {
            if (mouse.LeftButton == ButtonState.Pressed)
                Adjust(_drag, (int)Math.Round((mouse.X - Left) * 100d / Width));
            else
            {
                PreviewEffect = _drag == 2;
                _drag = -1;
            }
        }
        if (_selected < 3 && (Press(Keys.Left) || Press(Keys.Right)))
        {
            Adjust(_selected, Level(_selected) + (Press(Keys.Left) ? -5 : 5));
            PreviewEffect = _selected == 2;
        }
        var action = clicked ? hit : Press(Keys.Enter) || Press(Keys.Space) ? _selected : -1;
        if (action == 3) Settings = Settings with { Muted = !Settings.Muted };
        if (action == 4) Settings = new();
        if (action < 5 && !Press(Keys.Escape) && !Press(Keys.F10)) return PanelAction.None;
        if (!Save() && !_failed)
        {
            _failed = true;
            return PanelAction.None;
        }
        Visible = false;
        return action == 6 ? PanelAction.MainMenu : PanelAction.Resume;
    }

    internal void Draw(PixelCanvas canvas)
    {
        var font = new PixelFont(canvas);
        void Center(string s, int y, Color color, int size = 2) =>
            font.Draw(s, 640 - s.Length * 3 * size, y, color, size);
        canvas.Rect(0, 0, 1280, 720, Color.Black * .68f);
        canvas.Rect(305, 83, 670, 554, Ink);
        canvas.Frame(305, 83, 670, 554, Gold, 2);
        canvas.Frame(312, 90, 656, 540, Brass, 1);
        if (_guide)
        {
            Center("ПОЛЕВОЙ СПРАВОЧНИК", 114, Gold, 3);
            int y = 172;
            void Entry(string title, string line, string tip)
            {
                font.Draw(title, 345, y, Gold, 2);
                font.Draw(line, 345, y + 23, Color.Wheat, 2);
                font.Draw(tip, 345, y + 43, Color.Wheat, 2);
                y += 81;
            }
            Entry("УКРЫТИЕ", "В КУСТАХ НЕЛЬЗЯ ПОПАСТЬ В ЦЕЛЬ ИЗДАЛЕКА.",
                "ПОДОЙДИТЕ ВПЛОТНУЮ ИЛИ СМЕНИТЕ ЦЕЛЬ.");
            Entry("ВЫСОТА", "СТРЕЛЯЯ ВНИЗ, ВЫ БЬЁТЕ НА 2 КЛЕТКИ ДАЛЬШЕ.",
                "ПРОВЕРЬТЕ, НЕ ЗАКРЫВАЕТ ЛИ КАМЕНЬ ОБЗОР.");
            Entry("ЛЕЧЕНИЕ И МАГИЯ", "H — ЛЕЧИТЬ СОЮЗНИКА ВМЕСТО АТАКИ.",
                "ГРИБ МОЖЕТ ПЕРЕМАНИТЬ ОТРЯД НА 3 РАУНДА.");
            Entry("НАЙМ", "КАЖДОЕ ОЧКО РЕПУТАЦИИ СНИЖАЕТ ЦЕНУ НА 10%.",
                "ПРИ ОТРИЦАТЕЛЬНОЙ РЕПУТАЦИИ ЦЕНА РАСТЁТ.");
            Entry("ПЕРЕД БОЕМ", "ЛКМ ПО ОТРЯДУ — РАЗДЕЛИТЬ. SHIFT + ЛКМ — ОДИН.",
                "ПКМ — СОЕДИНИТЬ. ПОСЛЕ БОЯ ОТРЯДЫ СОБЕРУТСЯ.");
            canvas.Frame(450, 585, 380, 36, Brass, 1);
            Center("ESC   НАЗАД", 595, Gold, 2);
            return;
        }
        if (_pause) Center("F1   ПОЛЕВОЙ СПРАВОЧНИК", 444, Gold, 2);
        Center(_pause ? "ПАУЗА" : "НАСТРОЙКИ ЗВУКА", 121, Gold, 3);
        canvas.Rect(350, 169, 580, 2, Brass);
        for (var i = 0; i <= (_pause ? 6 : 5); i++)
        {
            var r = Row(i);
            bool active = _selected == i;
            canvas.Rect(r.X, r.Y, r.Width, r.Height, active ? new Color(74, 51, 40) : new Color(44, 34, 36));
            canvas.Frame(r.X, r.Y, r.Width, r.Height, active ? Gold : Brass, active ? 2 : 1);
            if (i < 3)
            {
                font.Draw(Labels[i], r.X + 18, r.Y + 18, Color.Wheat);
                var w = Width * Level(i) / 100;
                canvas.Rect(Left, r.Y + 21, Width, 8, Ink);
                if (w > 0) canvas.Rect(Left, r.Y + 21, w, 8, Settings.Muted ? Brass : Gold);
                canvas.Rect(Left + w - 5, r.Y + 14, 10, 22, Color.Wheat);
                font.Draw(Level(i) + "%", 854, r.Y + 18, Gold);
                continue;
            }
            var title = i switch
            {
                3 => Settings.Muted ? "ВКЛЮЧИТЬ ЗВУК" : "ВЫКЛЮЧИТЬ ЗВУК",
                4 => "ПО УМОЛЧАНИЮ",
                5 => _pause ? "ПРОДОЛЖИТЬ" : "ГОТОВО",
                _ => "В ГЛАВНОЕ МЕНЮ"
            };
            font.Draw(title, r.Center.X - title.Length * 6, r.Center.Y - 7, active ? Gold : Color.Wheat);
        }
        if (!_pause) Center("ГРОМКОСТЬ МЕНЯЕТСЯ СРАЗУ", 551, Color.Wheat);
        Center(_failed ? "НЕ УДАЛОСЬ СОХРАНИТЬ. ESC — ЗАКРЫТЬ" :
            "СТРЕЛКИ — НАСТРОИТЬ     ENTER — ВЫБРАТЬ     ESC — НАЗАД", 600, Gold, 1);
    }
}
