using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal static class StoryFrame
{
    public static void Draw(PixelCanvas canvas, AssetCatalog assets, PixelFont font,
        string art, string first, string second, string hint)
    {
        assets.TryDraw(canvas, art, new Rectangle(0, 0, 1280, 720));
        for (var y = 520; y < 720; y += 4)
            canvas.Rect(0, y, 1280, 4, new Color(10, 9, 15) * Math.Min(.96f, (y - 520) / 110f));
        Center(first, 602, new Color(255, 222, 164));
        Center(second, 637, new Color(255, 247, 226));
        font.Draw(hint, 1232 - hint.Length * 6, 692, new Color(223, 199, 157), 1);

        void Center(string line, int y, Color color)
        {
            var x = 640 - line.Length * 6;
            font.Draw(line, x + 2, y + 2, Color.Black, 2);
            font.Draw(line, x, y, color, 2);
        }
    }
}
