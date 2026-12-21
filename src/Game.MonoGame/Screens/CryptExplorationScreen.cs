using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

/// <summary>Compact, separate crypt map. Both stairways remain open on every story choice.</summary>
internal sealed class CryptExplorationScreen : IGameScreen
{
    private static readonly Point[] Nodes = [new(161, 316), new(502, 316), new(502, 152), new(743, 484), new(1119, 316)];
    private static readonly (int From, int To)[] Edges = [(0, 1), (1, 2), (1, 3), (1, 4)];
    private static readonly string[] Names = ["ВОСТОЧНАЯ ЛЕСТНИЦА", "ЗАЛ КОРНЕЙ", "УСЫПАЛЬНИЦА МОРВЕН", "НИЖНИЙ ХОД", "ЗАПАДНАЯ ЛЕСТНИЦА"];
    private static readonly string[] Notes =
    [
        "Каменная лестница ведёт обратно к восточному некрополю.",
        "Два прохода ведут к лестницам. Корни разрослись у нижнего хода.",
        "Под плитой лежат осколки старой надписи. Здесь Морвен собрала своё имя.",
        "Ход выводит к полям. Его можно запечатать или увести от него корни.",
        "Западная лестница ведёт к стене рощи. Она остаётся открытой."
    ];
    private readonly PixelCanvas _canvas;
    private readonly PixelFont _font;
    private readonly AssetCatalog _assets;
    private readonly Action _continue;
    private readonly Action _cancel;
    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private int _selected;
    private bool _resolved;
    private bool _sealed;
    private bool _memoryRead;
    private readonly Action _finishMemory;
    internal string ActionLabel => _selected switch
    {
        0 or 4 => "НА ПОВЕРХНОСТЬ",
        2 when _memoryRead => "В ЗАЛ КОРНЕЙ",
        2 => "ОСМОТРЕТЬ ПЛИТУ",
        _ when _resolved && _memoryRead => "К ЛЕСТНИЦЕ",
        _ when _resolved => "К УСЫПАЛЬНИЦЕ",
        _ => "К РАЗГОВОРУ"
    };

    public void Resume(bool resolved, MouseState mouse, KeyboardState keyboard, bool sealedPath = false)
    {
        _resolved = resolved;
        _sealed = sealedPath;
        if (resolved) _selected = 1;
        Remember(mouse, keyboard);
    }
    private bool _showingPlaqueMemory;
    private int _memoryPage;
    private float _fade;
    internal int? MemoryPage => _showingPlaqueMemory ? _memoryPage : null;

    internal void PreviewMemory(int page)
    {
        _selected = 2;
        Interact();
        _memoryPage = Math.Clamp(page, 0, 2);
        _fade = 0;
    }

    public CryptExplorationScreen(PixelCanvas canvas, AssetCatalog assets, Action continueStory,
        Action cancel, MouseState initialMouse, KeyboardState initialKeyboard,
        bool memoryRead, Action finishMemory)
    {
        _canvas = canvas;
        _font = new PixelFont(canvas);
        _assets = assets;
        _continue = continueStory;
        _cancel = cancel;
        _memoryRead = memoryRead;
        _finishMemory = finishMemory;
        _previousMouse = initialMouse;
        _previousKeyboard = initialKeyboard;
    }

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {
        if (Pressed(keyboard, Keys.Escape) || Pressed(keyboard, Keys.Back))
        {
            if (_showingPlaqueMemory) _showingPlaqueMemory = false;
            else _cancel();
            Remember(mouse, keyboard);
            return;
        }
        if (_showingPlaqueMemory)
        {
            _fade = Math.Max(0, _fade - elapsedSeconds * 3);
            if (Pressed(keyboard, Keys.Left) && _memoryPage > 0)
            {
                _memoryPage--;
                _fade = 1;
            }
            else if (Pressed(keyboard, Keys.Enter) || Pressed(keyboard, Keys.Space) ||
                     Pressed(keyboard, Keys.Right) || Clicked(mouse))
            {
                if (++_memoryPage >= 3)
                {
                    _showingPlaqueMemory = false;
                    _memoryRead = true;
                    _finishMemory();
                }
                _fade = 1;
            }
            Remember(mouse, keyboard);
            return;
        }

        if (Pressed(keyboard, Keys.Left)) Move(-1, 0);
        if (Pressed(keyboard, Keys.Right)) Move(1, 0);
        if (Pressed(keyboard, Keys.Up)) Move(0, -1);
        if (Pressed(keyboard, Keys.Down)) Move(0, 1);
        if (Pressed(keyboard, Keys.Enter) || Pressed(keyboard, Keys.Space)) Interact();
        if (Clicked(mouse))
        {
            if (FindNearestNode(mouse.Position) is { } nearest)
            {
                if (_selected == nearest) Interact();
                else _selected = nearest;
            }
            else if (ContinueBounds.Contains(mouse.Position)) Interact();
            else if (BackBounds.Contains(mouse.Position)) _cancel();
        }
        Remember(mouse, keyboard);
    }

    public void Draw()
    {
        if (_showingPlaqueMemory)
        {
            DrawPlaqueMemory();
            return;
        }
        _canvas.Rect(0, 0, 1280, 720, new Color(14, 12, 16));
        _assets.TryDraw(_canvas, AssetCatalog.CryptMap, new Rectangle(105, 12, 1070, 602));
        _font.Draw("СКЛЕПЫ ПОД СТЕНОЙ", 147, 53, new Color(226, 196, 125), 2);
        _font.Draw("ОБЕ ЛЕСТНИЦЫ ОТКРЫТЫ", 882, 53, new Color(217, 203, 161), 1);
        for (var index = 0; index < Nodes.Length; index++) DrawNode(index);

        _canvas.Rect(55, 550, 1170, 103, new Color(34, 28, 23) * .94f);
        _canvas.Frame(55, 550, 1170, 103, new Color(148, 111, 57), 2);
        _font.Draw(Names[_selected], 80, 570, new Color(226, 196, 125), 2);
        _font.Draw(_selected == 2 && _memoryRead ? "Морвен вернула плиту на место." : _resolved && _selected is 1 or 3 ? (_sealed ? "Нижний ход заложен камнем. К усыпальнице можно пройти через зал." : "Корни ушли в поля. По нижнему ходу теперь можно провести носилки.") : Notes[_selected], 80, 602, new Color(217, 203, 161), 1);
        DrawButton(ContinueBounds, ActionLabel, true);
        DrawButton(BackBounds, "ВЫЙТИ ИЗ СКЛЕПА", false);
        _font.Draw("СТРЕЛКИ — ХОДИТЬ     ENTER — ОСМОТРЕТЬ     ESC — НАЗАД", 333, 675,
            new Color(217, 203, 161), 1);
    }

    private static readonly Rectangle ContinueBounds = new(955, 566, 232, 34);
    private static readonly Rectangle BackBounds = new(955, 611, 232, 30);

    internal static int? FindNearestNode(Point position) => Enumerable.Range(0, Nodes.Length)
        .Select(index => (Index: index,
            Distance: Vector2.DistanceSquared(position.ToVector2(), Nodes[index].ToVector2())))
        .Where(item => item.Distance <= 54 * 54)
        .OrderBy(item => item.Distance)
        .Select(item => (int?)item.Index)
        .FirstOrDefault();

    private void DrawNode(int index)
    {
        var node = Nodes[index];
        var selected = index == _selected;
        var radius = selected ? 10 : 6;
        var fill = index switch
        {
            0 or 4 => new Color(184, 155, 103),
            2 => new Color(107, 111, 101),
            3 => new Color(105, 75, 58),
            _ => new Color(95, 116, 72)
        };
        _canvas.Rect(node.X - radius, node.Y - radius, radius * 2, radius * 2, fill);
        _canvas.Frame(node.X - radius, node.Y - radius, radius * 2, radius * 2,
            selected ? new Color(246, 220, 152) : new Color(54, 43, 31), selected ? 3 : 2);
        var done = index == 2 ? _memoryRead : _resolved && index is 1 or 3;
        var label = Names[index] + (done ? " (ОСМОТРЕНО)" : "");
        _canvas.Rect(node.X - label.Length * 3 - 4, node.Y + 16, label.Length * 6 + 8, 15, new Color(25, 20, 17));
        _font.Draw(label, node.X - label.Length * 3, node.Y + 20, new Color(237, 224, 192), 1);
    }

    private void DrawPlaqueMemory()
    {
        var (art, first, second) = _memoryPage switch
        {
            0 => ("cut.spring", "По весне земля оттаивала и на поверхность выходили осколки.",
                "За эти годы Морвен выложила ими целый ряд вдоль стены."),
            1 => ("cut.shard", "— Вот и последний. Ну что, теперь отпустишь?",
                "— Погоди. Дай сперва прочитать."),
            _ => ("cut.keys", "— Морвен, — прочла она. Страж положил ключи на камень.",
                "— Побудь со мной до утра.")
        };
        StoryFrame.Draw(_canvas, _assets, _font, art, first, second,
            $"{_memoryPage + 1} / 3     " + (_memoryPage == 2 ? "ENTER — В СКЛЕП" : "ENTER — ДАЛЬШЕ"));
        if (_fade > 0) _canvas.Rect(0, 0, 1280, 720, Color.Black * _fade);
    }

    private void Interact()
    {
        if (_selected == 2 && _memoryRead) _selected = 1;
        else if (_selected == 2)
        {
            _memoryPage = 0;
            _fade = 1;
            _showingPlaqueMemory = true;
        }
        else if (_selected is 0 or 4) _cancel();
        else if (!_resolved) _continue();
        else _selected = _memoryRead ? 0 : 2;
    }

    private void Move(int dx, int dy)
    {
        var options = Edges.Select(edge => edge.From == _selected ? edge.To : edge.To == _selected ? edge.From : -1)
            .Where(index => index >= 0)
            .Where(index => dx == 0 || Math.Sign(Nodes[index].X - Nodes[_selected].X) == dx)
            .Where(index => dy == 0 || Math.Sign(Nodes[index].Y - Nodes[_selected].Y) == dy)
            .OrderBy(index => dx == 0 ? 0 : Math.Abs(Nodes[index].Y - Nodes[_selected].Y))
            .ToArray();
        if (options.Length > 0) _selected = options[0];
    }

    private void DrawButton(Rectangle bounds, string label, bool primary)
    {
        var fill = primary ? new Color(83, 73, 48) : new Color(53, 45, 37);
        _canvas.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height, fill);
        _canvas.Frame(bounds.X, bounds.Y, bounds.Width, bounds.Height,
            primary ? new Color(226, 196, 125) : new Color(148, 111, 57), 2);
        _font.Draw(label, bounds.X + 20, bounds.Y + 11, new Color(237, 224, 192), 1);
    }


    private bool Clicked(MouseState mouse) => mouse.LeftButton == ButtonState.Pressed &&
        _previousMouse.LeftButton == ButtonState.Released;
    private bool Pressed(KeyboardState keyboard, Keys key) => keyboard.IsKeyDown(key) && !_previousKeyboard.IsKeyDown(key);
    private void Remember(MouseState mouse, KeyboardState keyboard)
    {
        _previousMouse = mouse;
        _previousKeyboard = keyboard;
    }
}
