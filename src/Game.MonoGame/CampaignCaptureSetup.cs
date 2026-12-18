using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Economy;
using Game.Core.Geometry;
using Game.Core.Persistence;
using Game.Core.World;
using Game.Core.Content;

namespace Game.MonoGame;

/// <summary>Buys a reproducible party with real gold and stock only for explicit screenshot fixtures.</summary>
public static class CampaignCaptureSetup
{
    public static void RecruitParty(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var economy = new EconomyRules();
        Buy("starting-clearing", "flora.thorn-guard", 8);
        Buy("starting-clearing", "flora.sprout", 4);

        void Buy(string siteId, string unitId, int count)
        {
            var site = campaign.RecruitmentSites.Single(candidate => candidate.Id == siteId);
            var result = economy.TryRecruit(campaign.Hero, site, unitId, count);
            if (!result.Success) throw new InvalidOperationException("Cannot prepare capture party: " + result.Message);
        }
    }

    public static void PrepareMorwenSiege(Campaign campaign, WorldMap map, UnitCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(catalog);
        if (campaign.Hero.Id != "morven" || map.Id != "undead-01" ||
            !campaign.ApplyChoice("arrival", "begin").Success ||
            !Restore(["roots-at-gate", "overgrown-lane"]) ||
            !campaign.ApplyChoice("name-garden", "share-copy").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach"]) ||
            !campaign.ApplyChoice("root-vault", "seal-path").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls"]) ||
            !campaign.ApplyChoice("fugitives", "demand-guard").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls",
                "bell-tower-watch"]) ||
            !campaign.ApplyChoice("last-refrain", "raise-watch").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls",
                "bell-tower-watch", "west-wall"]))
            throw new InvalidOperationException("Cannot prepare the Morwen siege route capture.");

        var point = map.PointsOfInterest.Single(candidate => candidate.Id == "last-grove");
        var save = campaign.CreateSave("undead-01", map.Id, point.Coordinate) with
        {
            Gold = 500,
            Army =
            [
                new SavedTroopStack("undead.utburd", 12),
                new SavedTroopStack("undead.silat", 8),
                new SavedTroopStack("undead.vetala", 4),
                new SavedTroopStack("undead.nachzehrer", 3),
                new SavedTroopStack("undead.asura-preta", 1)
            ]
        };
        if (!campaign.TryRestoreSave(save, "undead-01", "undead", map, catalog, out var error))
            throw new InvalidOperationException("Cannot restore the Morwen siege route capture: " + error);

        bool Restore(string[] encounters) => campaign.TryRestoreProgress(
            new CampaignProgressSnapshot(encounters, false));
    }

    public static void PrepareMorwenCrypt(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (!PrepareMorwenRootVault(campaign))
            throw new InvalidOperationException("Cannot prepare the Morwen crypt capture.");
    }

    public static void PrepareMorwenRootsMap(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (!PrepareMorwenRootVault(campaign) || !campaign.ApplyChoice("root-vault", "divert-roots").Success)
            throw new InvalidOperationException("Cannot prepare the Morwen map change capture.");
    }

    public static void PrepareMorwenDialogue(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        PrepareMorwenRootsMap(campaign);
        if (!campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls"], false)))
            throw new InvalidOperationException("Cannot prepare the Morwen Liara dialogue capture.");
    }

    private static bool PrepareMorwenRootVault(Campaign campaign) =>
        campaign.Hero.Id == "morven" && campaign.ApplyChoice("arrival", "begin").Success &&
        campaign.TryRestoreProgress(new CampaignProgressSnapshot(["roots-at-gate", "overgrown-lane"], false)) &&
        campaign.ApplyChoice("name-garden", "share-copy").Success &&
        campaign.TryRestoreProgress(new CampaignProgressSnapshot(
            ["roots-at-gate", "overgrown-lane", "crypt-breach"], false));

    public static void PrepareMorwenEpilogue(Campaign campaign, bool execute = false, bool trapped = false)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (campaign.Hero.Id != "morven" || !campaign.ApplyChoice("arrival", "begin").Success ||
            !Restore(["roots-at-gate", "overgrown-lane"]) ||
            !campaign.ApplyChoice("name-garden", "share-copy").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach"]) ||
            !campaign.ApplyChoice("root-vault", trapped ? "seal-path" : "divert-roots").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls"]) ||
            !campaign.ApplyChoice("fugitives", "demand-guard").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls",
                "bell-tower-watch"]) ||
            !campaign.ApplyChoice("last-refrain", "lay-to-rest").Success ||
            !Restore(["roots-at-gate", "overgrown-lane", "crypt-breach", "west-stairs", "flowering-walls",
                "bell-tower-watch", "west-wall", "last-grove"]) ||
            !campaign.ApplyChoice("final-resolution", execute ? "execute" : "deal").Success || !campaign.IsVictory)
            throw new InvalidOperationException("Cannot prepare the Morwen epilogue capture.");

        bool Restore(string[] encounters) => campaign.TryRestoreProgress(
            new CampaignProgressSnapshot(encounters, false));
    }

    public static void AdvanceToMorwenAbility(CampaignBattle session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var battle = session.Battle;
        var ai = new BattleAi();
        for (var step = 0; step < 5000 && !battle.IsFinished; step++)
        {
            if (session.GetMorwenRaiseOptions().Count > 0) return;
            if (battle.ActiveUnit is not { } active)
            {
                battle.StartRound();
                continue;
            }

            var action = ai.ChooseAction(battle, active.Id);
            var applied = action.Type switch
            {
                BattleActionType.Move => battle.Move(active.Id, action.Destination!.Value),
                BattleActionType.Attack => battle.Attack(active.Id, action.TargetId!),
                BattleActionType.Heal => battle.TryHeal(active.Id, action.TargetId!),
                _ => false
            };
            if (!applied)
            {
                battle.EndActivation();
                if (battle.ActiveUnit is null) battle.StartRound();
            }
        }

        throw new InvalidOperationException("Cannot prepare a Morwen ability battle capture with surviving losses.");
    }
}
