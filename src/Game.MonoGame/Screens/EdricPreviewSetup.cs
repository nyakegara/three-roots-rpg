using Game.Core.Campaigns;
using Game.Core.Content;
using Game.Core.Persistence;
using Game.Core.World;

namespace Game.MonoGame.Screens;

internal static class EdricPreviewSetup
{
    public static void PrepareDamBattle(Campaign campaign)
    {
        if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
            !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
            !campaign.ApplyChoice("old-customs", "raise-watch").Success ||
            !campaign.ApplyChoice("dam-approach", "mark-crossing").Success)
            throw new InvalidOperationException("Cannot prepare the undead branch battle capture.");
    }

    public static WorldPointOfInterest PrepareSafety(Campaign campaign, WorldMap map, UnitCatalog units)
    {
        if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
            !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
            !campaign.ApplyChoice("old-customs", "stand-with-living").Success)
            throw new InvalidOperationException("Cannot prepare the human campaign safety preview.");
        if (!campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road", "western-raiders", "necropolis-approach"], false)))
            throw new InvalidOperationException("Cannot prepare the human campaign final battle preview.");
        var point = map.PointsOfInterest.Single(candidate => candidate.Id == "western-necropolis");
        var previewSave = campaign.CreateSave("human-01", map.Id, point.Coordinate) with
        {
            Gold = 0,
            Army = [new SavedTroopStack("human.militia", 1)]
        };
        if (!campaign.TryRestoreSave(previewSave, "human-01", campaign.Hero.FactionId!, map, units, out var error))
            throw new InvalidOperationException("Cannot prepare the human campaign safety army: " + error);
        return point;
    }

    public static WorldPointOfInterest PrepareDialogue(Campaign campaign, WorldMap map, CampaignCaptureStage capture)
    {
        var bell = capture == CampaignCaptureStage.HumanDialogueBeforeMorwen &&
            Environment.GetEnvironmentVariable("THREEROOTS_EDRIC_SCENE") == "bell";
        if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
            !bell && (!campaign.ApplyChoice("bell-house", "take-testimony").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road"], false))))
            throw new InvalidOperationException("Cannot prepare the human dialogue capture.");
        return map.PointsOfInterest.Single(candidate => candidate.Id == (bell ? "bell-house" : "old-customs"));
    }

    public static void PrepareJournal(Campaign campaign)
    {
        if (!campaign.ApplyChoice("citadel-briefing", "begin").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(["silent-ford"], false)) ||
            !campaign.ApplyChoice("bell-house", "take-testimony").Success ||
            !campaign.TryRestoreProgress(new CampaignProgressSnapshot(
                ["silent-ford", "flooded-road", "evacuation-road"], false)) ||
            !campaign.ApplyChoice("old-customs", "raise-watch").Success)
            throw new InvalidOperationException("Cannot prepare the human journal summary capture.");
    }
}
