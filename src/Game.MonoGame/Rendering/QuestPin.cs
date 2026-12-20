using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

internal static class QuestPin
{
    internal static void Draw(PixelCanvas canvas, int x, int foot, int scale = 2)
    {
        var ink = new Color(40, 23, 19);
        var gold = new Color(255, 207, 79);
        void Box(int dx, int dy, int w, int h, Color color) =>
            canvas.Rect(x + dx * scale, foot + dy * scale, w * scale, h * scale, color);

        Box(-7, -18, 14, 14, ink);
        Box(-5, -19, 10, 16, ink);
        for (int i = 0; i < 5; i++) Box(-5 + i, -5 + i, 10 - 2 * i, 1, ink);
        Box(-6, -17, 12, 12, gold);
        Box(-5, -18, 10, 14, gold);
        Box(-5, -16, 10, 10, ink);
        Box(-4, -17, 8, 12, ink);
        Box(-1, -16, 2, 6, Color.LightYellow);
        Box(-1, -9, 2, 2, gold);
        Box(-2, -4, 4, 1, gold);
        Box(-1, -3, 2, 1, gold);
    }
}
