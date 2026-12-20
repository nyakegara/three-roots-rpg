using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal readonly struct BattleInput(MouseState mouse, MouseState previousMouse,
    KeyboardState keyboard, KeyboardState previousKeyboard)
{
    public bool LeftClick => mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released;
    public bool Clicked(Rectangle button) => LeftClick && button.Contains(mouse.Position);
    public bool Pressed(Keys key) => keyboard.IsKeyDown(key) && !previousKeyboard.IsKeyDown(key);
}
