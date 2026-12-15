using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

/// <summary>Named human campaign locations use their own map art instead of generic markers.</summary>
public static class HumanLocationArt
{
    public const string BellHouse = "poi.human.bell-house";
    public const string OldCustoms = "poi.human.old-customs";

    public static string? GetAssetKey(string? pointOfInterestId) => pointOfInterestId?.ToLowerInvariant() switch
    {
        "bell-house" => BellHouse,
        "old-customs" => OldCustoms,
        _ => null
    };

    internal static void DrawRefugeeRollMarker(PixelCanvas canvas, Point ground, bool active)
    {
        var paper = active ? new Color(232, 210, 146) : new Color(184, 155, 99);
        var ink = new Color(57, 39, 27);
        var x = ground.X - 12;
        var y = ground.Y - 26;
        ContactShadow.Draw(canvas, new Rectangle(ground.X - 12, ground.Y + 1, 24, 4));
        canvas.Rect(x, y, 24, 27, new Color(52, 38, 27));
        canvas.Frame(x, y, 24, 27, new Color(227, 181, 100), 2);
        canvas.Rect(x + 4, y + 4, 16, 19, paper);
        canvas.Line(new Vector2(x + 7, y + 9), new Vector2(x + 16, y + 9), ink, 2);
        canvas.Line(new Vector2(x + 7, y + 13), new Vector2(x + 16, y + 13), ink, 1);
        canvas.Line(new Vector2(x + 7, y + 17), new Vector2(x + 13, y + 17), ink, 1);
        canvas.Rect(x + 16, y + 16, 5, 5, new Color(139, 54, 42));
    }

    internal static Rectangle Bounds(Point ground, bool compact)
    {
        var width = compact ? 68 : 82;
        var height = compact ? 72 : 88;
        return new Rectangle(ground.X - width / 2, ground.Y - height + 8, width, height);
    }

    internal static bool HitTest(Point ground, bool compact, Point pointer) =>
        Bounds(ground, compact).Contains(pointer);
}
