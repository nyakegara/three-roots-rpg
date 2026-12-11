using Game.Core.Combat;

namespace Game.MonoGame.Screens;

/// <summary>Chooses the secondary action clip when a unit uses a special ability.</summary>
public static class BattleAnimationSelector
{
    public static string HumanPoseKey(string artKey, bool secondary) =>
        artKey == "unit.human.inquisitor" && secondary ? artKey + ".cast" : artKey + ".attack";

    public static bool UsesSecondaryClip(BattleUnit actor, bool healing = false, bool conversion = false)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return healing && actor.Ability == UnitAbility.HealAlly ||
               conversion && actor.Ability == UnitAbility.ConvertOnHit;
    }

    public static bool UsesSecondaryClip(BattleUnit actor, BattleUnit target,
        bool healing = false, bool conversion = false)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        return UsesSecondaryClip(actor, healing, conversion) ||
               actor.Ability == UnitAbility.RadiantModes &&
               BattleRules.GetEffectiveAttackMode(actor, target.Position) == AttackMode.HolyFire;
    }
}
