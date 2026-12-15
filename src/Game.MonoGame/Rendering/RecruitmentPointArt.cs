using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

/// <summary>Maps campaign recruitment-site identities to optional exploration-map art.</summary>
public static class RecruitmentPointArt
{
    public const string RootGreenhouse = "poi.flora.root-greenhouse";
    public const string SunnyClearing = "poi.flora.sunny-clearing";
    public const string SporeCircle = "poi.flora.spore-circle";
    public const string HumanOrderBarracks = "poi.human.order-barracks";
    public const string UndeadBurialYard = "poi.undead.burial-yard";

    internal static Rectangle Bounds(Point ground, bool compact, string? recruitmentSiteId = null)
    {
        var humanBarracks = recruitmentSiteId is not null &&
            (recruitmentSiteId.Equals("order-barracks", StringComparison.OrdinalIgnoreCase) ||
             recruitmentSiteId.Equals("human-order-recruitment", StringComparison.OrdinalIgnoreCase));
        var undeadYard = recruitmentSiteId?.Equals("undead-nachzehrer-recruitment", StringComparison.OrdinalIgnoreCase) == true ||
            recruitmentSiteId?.Equals("undead-vetala-recruitment", StringComparison.OrdinalIgnoreCase) == true;
        humanBarracks |= GetAssetKey(recruitmentSiteId) is "poi.human.camp" or "poi.human.cathedral" or "poi.undead.hut" or "poi.undead.crypt";
        var width = humanBarracks || undeadYard ? compact ? 68 : 82 : compact ? 112 : 144;
        var height = humanBarracks || undeadYard ? compact ? 72 : 88 : compact ? 120 : 144;
        return new Rectangle(ground.X - width / 2, ground.Y - height + 8, width, height);
    }

    public static string? GetAssetKey(string? recruitmentSiteId) => recruitmentSiteId?.ToLowerInvariant() switch
    {
        "citadel-recruitment" => "poi.human.camp",
        "western-inquisitor-recruitment" => "poi.human.cathedral",
        "west-bank-recruitment" or "dam-recruitment" => "poi.undead.hut",
        "dam-asura-recruitment" => "poi.undead.crypt",
        "root-greenhouse" or "starting-clearing" => RootGreenhouse,
        "sunny-clearing" or "flora-tier-two" => SunnyClearing,
        "spore-circle" or "flora-tier-three" => SporeCircle,
        "order-barracks" or "human-order-recruitment" => HumanOrderBarracks,
        "undead-nachzehrer-recruitment" or "undead-vetala-recruitment" => UndeadBurialYard,
        _ => null
    };
}
