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

    internal static Rectangle Bounds(Point ground, bool compact)
    {
        var width = compact ? 68 : 82;
        var height = compact ? 72 : 88;
        return new Rectangle(ground.X - width / 2, ground.Y - height + 8, width, height);
    }

    internal static bool HitTest(Point ground, bool compact, Point pointer) =>
        Bounds(ground, compact).Contains(pointer);
}
