using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

public static class RecruitmentLayout
{
    public static Rectangle QuantityMinusBounds => new(785, 561, 44, 44);
    public static Rectangle QuantityValueBounds => new(829, 561, 72, 44);
    public static Rectangle QuantityPlusBounds => new(901, 561, 44, 44);
    public static Rectangle Slider => new(957, 561, 132, 44);
    public static Rectangle Maximum => new(1109, 561, 102, 44);
    public static Rectangle Purchase => new(1021, 620, 190, 44);
    public static Rectangle Back => new(1054, 35, 172, 44);
    public static Rectangle Delivery => new(364, 35, 370, 44);
    public static Rectangle Offer(int index) => new(30, 121 + index * 129, 110, 118);

    public static int QuantityDeltaAt(int x, int y)
    {
        if (QuantityMinusBounds.Contains(x, y)) return -1;
        if (QuantityPlusBounds.Contains(x, y)) return 1;
        return 0;
    }

    public static int QuantityAt(int x, int limit)
    {
        if (limit <= 1) return limit;
        var fraction = Math.Clamp((x - Slider.Left) / (double)(Slider.Width - 1), 0, 1);
        return 1 + (int)Math.Round(fraction * (limit - 1));
    }
}
