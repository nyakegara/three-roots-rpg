using Game.Core.Campaigns;
using Game.Core.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal sealed class FerryScreen(PixelCanvas canvas, AssetCatalog assets, UnitCatalog units, Campaign campaign,
    Action close, MouseState initialMouse, KeyboardState initialKeyboard) : IGameScreen
{
    private readonly PixelFont _font = new(canvas);
    private MouseState _mouse = initialMouse;
    private KeyboardState _keys = initialKeyboard;
    private int _slot;
    private int _count = 1;
    private static readonly Rectangle Less = new(391, 404, 54, 42);
    private static readonly Rectangle More = new(526, 404, 54, 42);
    private static readonly Rectangle All = new(592, 404, 100, 42);
    private static readonly Rectangle Send = new(672, 510, 270, 46);
    private static readonly Rectangle Back = new(340, 510, 234, 46);
    private static Rectangle Card(int i) => new(342 + 122 * i, 244, 110, 125);
    private int Limit => campaign.Hero.Army.Stacks.Count == 0 ? 0 :
        Math.Min(int.MaxValue / 2, campaign.Hero.Army.Stacks[_slot].Count - (campaign.Hero.Army.Stacks.Count == 1 ? 1 : 0));

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {
        bool Press(Keys key) => keyboard.IsKeyDown(key) && _keys.IsKeyUp(key);
        bool Click(Rectangle r) => mouse.LeftButton == ButtonState.Pressed && _mouse.LeftButton == ButtonState.Released
            && r.Contains(mouse.Position);
        if (Press(Keys.Escape) || Click(Back)) close();
        else if (campaign.Ferry == null && campaign.HasTimeForFerry && campaign.Hero.Army.Stacks.Count > 0)
        {
            for (int i = 0; i < campaign.Hero.Army.Stacks.Count; i++)
                if (Click(Card(i)) || Press((Keys)((int)Keys.D1 + i))) { _slot = i; _count = 1; }
            if (Click(Less) || Press(Keys.Left)) _count--;
            if (Click(More) || Press(Keys.Right)) _count++;
            if (Click(All) || Press(Keys.End)) _count = Limit;
            _count = Math.Clamp(_count, 1, Math.Max(1, Limit));
            if ((Click(Send) || Press(Keys.Enter)) && campaign.SendWithFerryman(_slot, _count)) close();
        }
        _mouse = mouse;
        _keys = keyboard;
    }

    public void Draw()
    {
        var gold = new Color(233, 196, 128);
        canvas.Rect(0, 0, 1280, 720, Color.Black * .68f);
        canvas.Rect(300, 137, 680, 454, new Color(33, 30, 42));
        canvas.Frame(300, 137, 680, 454, gold, 2);
        _font.Draw("СТАРАЯ ПРИСТАНЬ", 342, 168, gold, 2);
        Button(Back, "НАЗАД   ESC");
        if (campaign.Ferry is { } trip)
        {
            _font.Draw(units.Get(trip.UnitId)!.Name + "  " + trip.Count, 342, 266, Color.Wheat, 2);
            _font.Draw("ДО ВОЗВРАЩЕНИЯ ОСТАЛОСЬ БОЁВ  " + campaign.FerryBattlesLeft, 342, 333, gold, 2);
            _font.Draw("После рейса забери отряд здесь, у пристани.", 342, 389, Color.Wheat, 2);
            return;
        }
        if (!campaign.HasTimeForFerry || campaign.Hero.Army.Stacks.Count == 0)
        {
            _font.Draw("До осады лодка уже не успеет вернуться.", 342, 297, Color.Wheat, 2);
            return;
        }
        _font.Draw("Один рейс. Выбери отряд и число бойцов. Хотя бы один боец должен остаться с Морвен.", 342, 208, Color.Wheat, 1);
        for (int i = 0; i < campaign.Hero.Army.Stacks.Count; i++)
        {
            var r = Card(i);
            var stack = campaign.Hero.Army.Stacks[i];
            var unit = units.Get(stack.UnitTypeId)!;
            canvas.Frame(r.X, r.Y, r.Width, r.Height, i == _slot ? gold : Color.Gray, 2);
            assets.TryDrawCropped(canvas, unit.ArtKey, new Rectangle(r.X + 18, r.Y + 6, 74, 73));
            _font.Draw(unit.Name, r.X + 6, r.Y + 83, Color.Wheat, 1);
            _font.Draw(stack.Count.ToString(), r.X + 10, r.Y + 100, gold, 2);
        }
        if (Limit == 0) { _font.Draw("Нельзя оставить Морвен без войска.", 342, 409, gold, 2); return; }
        Button(Less, "-");
        Button(More, "+");
        Button(All, "МАКС.");
        _font.Draw(_count.ToString(), 458, 417, Color.Wheat, 2);
        _font.Draw("Вернутся через два боя. Забрать на пристани: " + _count * 2, 342, 470, gold, 2);
        Button(Send, "ОТПРАВИТЬ   ENTER");
    }

    private void Button(Rectangle r, string text)
    {
        canvas.Frame(r.X, r.Y, r.Width, r.Height, Color.Tan, 2);
        _font.Draw(text, r.Center.X - text.Length * 6, r.Center.Y - 7, Color.Wheat, 2);
    }
}
