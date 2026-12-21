using Game.Core.Characters;
using Game.Core.Content;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal sealed class ArmyDragPanel(PixelCanvas canvas, AssetCatalog assets, UnitCatalog? units, Hero hero, Action save)
{
    private readonly PixelFont _font = new(canvas);
    private static readonly Rectangle Track = new(491, 364, 298, 42);
    private static readonly Rectangle Minus = new(424, 364, 48, 42), Plus = new(808, 364, 48, 42);
    private static readonly Rectangle Cancel = new(394, 454, 224, 48), Confirm = new(662, 454, 224, 48);
    private static readonly Color Ink = new(35, 27, 23), Gold = new(230, 189, 111), Paper = new(246, 227, 182);
    private int _from = -1, _to = -1, _amount;
    private bool _split, _slider;
    private Point _cursor;
    private Game.Core.Campaigns.BattleFormation Formation => hero.Army.Formation;
    public bool Active => _from >= 0;

    private static int Hit(Point p)
    {
        for (int i = 0; i < Army.MaximumStacks; i++)
            if (ExplorationHud.Slot(i).Contains(p)) return i;
        return -1;
    }

    private void Close()
    {
        _from = _to = -1;
        _slider = _split = false;
    }

    private void Commit(int? amount)
    {
        bool changed = Formation.Transfer(_from, _to, amount);
        Close();
        if (changed) save();
    }

    public bool Update(MouseState mouse, MouseState previous, KeyboardState keys, KeyboardState old)
    {
        _cursor = mouse.Position;
        bool pressed = mouse.LeftButton == ButtonState.Pressed;
        bool click = pressed && previous.LeftButton == ButtonState.Released;
        bool Key(Keys key) => keys.IsKeyDown(key) && old.IsKeyUp(key);
        bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        if (!Active)
        {
            int index = Hit(_cursor);
            if (!click || index < 0 || Formation.Positions[index] is null) return false;
            _from = index;
            _split = shift;
            return true;
        }

        if (Key(Keys.Escape) || mouse.RightButton == ButtonState.Pressed ||
            Formation.Positions[_from] is not { } source)
        {
            Close();
            return true;
        }
        if (_to < 0)
        {
            _split |= shift;
            if (pressed) return true;
            _to = Hit(_cursor);
            if (_to < 0 || _to == _from) Close();
            else if (!_split) Commit(null);
            else if (Formation.Positions[_to] is { } other && other.UnitTypeId != source.UnitTypeId) Close();
            else _amount = Math.Max(1, source.Count / 2);
            return true;
        }

        if (click && Cancel.Contains(_cursor)) Close();
        else if (Key(Keys.Enter) || click && Confirm.Contains(_cursor)) Commit(_amount);
        else
        {
            if (click && Track.Contains(_cursor)) _slider = true;
            if (!pressed) _slider = false;
            if (_slider)
            {
                double ratio = Math.Clamp((_cursor.X - Track.Left) / (double)(Track.Width - 1), 0, 1);
                _amount = 1 + (int)Math.Round(ratio * (source.Count - 1));
            }
            if (Key(Keys.Left) || click && Minus.Contains(_cursor)) _amount = Math.Max(1, _amount - 1);
            if ((Key(Keys.Right) || click && Plus.Contains(_cursor)) && _amount < source.Count) _amount++;
            if (Key(Keys.Home)) _amount = 1;
            if (Key(Keys.End)) _amount = source.Count;
            if (Key(Keys.Space)) _amount = Math.Max(1, source.Count / 2);
        }
        return true;
    }

    public void Draw()
    {
        if (!Active || Formation.Positions[_from] is not { } source) return;
        var unit = units?.Get(source.UnitTypeId);
        void Frame(Rectangle r, Color color) => canvas.Frame(r.X, r.Y, r.Width, r.Height, color, 2);
        void Center(string s, int x, int y, Color color, int size = 2) =>
            _font.Draw(s, x - s.Length * 3 * size, y, color, size);
        void Button(Rectangle r, string label)
        {
            canvas.Rect(r.X, r.Y, r.Width, r.Height, r.Contains(_cursor) ? new Color(100, 70, 43) : new Color(67, 48, 33));
            Frame(r, Gold);
            Center(label, r.Center.X, r.Center.Y - 7, Paper);
        }
        void Sprite(Rectangle r)
        {
            if (unit is not null) assets.TryDrawCropped(canvas, unit.ArtKey, r);
        }
        if (_to < 0)
        {
            Frame(ExplorationHud.Slot(_from), Gold);
            int target = Hit(_cursor);
            if (target >= 0 && target != _from)
            {
                var other = Formation.Positions[target];
                bool foreign = other is not null && other.UnitTypeId != source.UnitTypeId;
                Frame(ExplorationHud.Slot(target), _split && foreign ? Color.IndianRed : Color.LightGreen);
                string hint = _split ? foreign ? "НУЖНО СВОБОДНОЕ МЕСТО" : "ВЫБРАТЬ КОЛИЧЕСТВО" :
                    foreign ? "ПОМЕНЯТЬ МЕСТАМИ" : other is null ? "ПЕРЕМЕСТИТЬ" : "ОБЪЕДИНИТЬ";
                canvas.Rect(458, 548, 364, 38, Ink);
                Center(hint, 640, 559, Gold);
            }
            Sprite(new Rectangle(_cursor.X - 28, _cursor.Y - 60, 56, 60));
            return;
        }
        canvas.Rect(0, 0, 1280, 720, Color.Black * .63f);
        canvas.Rect(344, 170, 592, 360, Ink);
        Frame(new(344, 170, 592, 360), Gold);
        Frame(new(351, 177, 578, 346), new Color(124, 92, 55));
        Center("РАСПРЕДЕЛЕНИЕ ОТРЯДА", 640, 199, Gold, 3);
        Center(unit?.Name ?? source.UnitTypeId, 640, 238, Paper);
        Sprite(new(600, 265, 80, 85));
        Center("ОСТАНЕТСЯ", 468, 277, Paper);
        Center((source.Count - _amount).ToString(), 468, 314, Gold, 3);
        Center("СТАНЕТ", 812, 277, Paper);
        Center(((Formation.Positions[_to]?.Count ?? 0) + _amount).ToString(), 812, 314, Gold, 3);
        Button(Minus, "-");
        Button(Plus, "+");
        int fill = source.Count <= 1 ? 0 : (int)((long)(Track.Width - 1) * (_amount - 1) / (source.Count - 1));
        canvas.Rect(Track.X, 382, Track.Width, 6, new Color(106, 83, 56));
        if (fill > 0) canvas.Rect(Track.X, 382, fill, 6, Gold);
        canvas.Rect(Track.X + fill - 6, 370, 12, 30, Paper);
        Center("ПЕРЕНЕСТИ  " + _amount, 640, 418, Gold);
        Button(Cancel, "ESC  ОТМЕНА");
        Button(Confirm, "ENTER  ГОТОВО");
    }
}
