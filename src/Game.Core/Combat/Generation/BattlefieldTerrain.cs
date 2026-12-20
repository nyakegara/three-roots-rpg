namespace Game.Core.Combat.Generation;

public enum BattlefieldTerrain
{
    Forest, Pasture, Ash, Mountain, Ridge, Coast, Flood, Citadel, Cemetery, Crypt, Grove, Bank, Dam
}

/// <summary>Campaign terrain keys are independent of encounter names and seeds.</summary>
public static class BattlefieldTerrains
{
    public static BattlefieldTerrain? Parse(string? id) => id switch
    {
        null or "generated" or "forest" => BattlefieldTerrain.Forest,
        "mountain-outpost" => BattlefieldTerrain.Mountain,
        "pasture" => BattlefieldTerrain.Pasture,
        "ash" => BattlefieldTerrain.Ash,
        "ridge" => BattlefieldTerrain.Ridge,
        "bank" => BattlefieldTerrain.Bank,
        "dam" => BattlefieldTerrain.Dam,
        "coast" => BattlefieldTerrain.Coast,
        "flood" => BattlefieldTerrain.Flood,
        "citadel" => BattlefieldTerrain.Citadel,
        "cemetery" => BattlefieldTerrain.Cemetery,
        "crypt" => BattlefieldTerrain.Crypt,
        "grove" => BattlefieldTerrain.Grove,
        _ => null
    };
}
