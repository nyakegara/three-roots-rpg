using Game.Core.Campaigns;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class DialogueStage(PixelCanvas canvas, AssetCatalog assets,
    IReadOnlyList<DialogueParticipant> participants, DialogueParticipant? choir)
{
    internal const int PanelY = 426;
    internal const int ActorDisplayScale = 2;
    private const int ActorDisplayWidth = 224;
    private const int ActorDisplayHeight = 288;
    private const int ActorBaseline = PanelY;

    public void Draw(QuestDialoguePlayback playback)
    {
        var visibleLine = Math.Min(playback.LineIndex, playback.Dialogue.Lines.Count - 1);
        var currentSpeaker = playback.Dialogue.Lines[visibleLine].SpeakerId;
        if (choir is not null && visibleLine >= choir.VisibleFromLine)
            assets.TryDraw(canvas, choir.ActorSpriteKey!, new Rectangle(12, 65, 480, 240),
                currentSpeaker == choir.Id ? 0.82f : 0.52f);
        var hasStageSprites = participants.Any(participant =>
            !string.IsNullOrWhiteSpace(participant.ActorSpriteKey));
        if (hasStageSprites)
        {
            for (var index = 0; index < participants.Count; index++)
            {
                var participant = participants[index];
                if (participant.VisibleFromLine > visibleLine) continue;
                var (bounds, scale) = StagePlacement(index, participants.Count, participant.ActorSpriteKey);
                var flipHorizontally = ShouldFlipStageActor(index, participants,
                    currentSpeaker == choir?.Id ? "morwen" : currentSpeaker);
                if (participant.Id == currentSpeaker)
                    DrawParticipant(participant, bounds, scale, flipHorizontally);
                else
                    using (canvas.PushTint(new Color(154, 154, 170)))
                        DrawParticipant(participant, bounds, scale, flipHorizontally);
            }
            return;
        }

        // Legacy dialogues keep their established portrait grid until they receive a coordinated cast set.
        var legacyCast = participants.Where(participant => participant.VisibleFromLine <= visibleLine).ToArray();
        for (var index = 0; index < legacyCast.Length; index++)
        {
            var participant = legacyCast[index];
            if (string.IsNullOrWhiteSpace(participant.PortraitKey)) continue;
            var bounds = LegacyActorBounds(index, legacyCast.Length);
            if (participant.Id == currentSpeaker)
            {
                assets.TryDrawCropped(canvas, participant.PortraitKey, bounds);
            }
            else
                using (canvas.PushTint(new Color(154, 154, 170)))
                    assets.TryDrawCropped(canvas, participant.PortraitKey, bounds);
        }
    }

    private void DrawParticipant(DialogueParticipant participant, Rectangle bounds, int scale, bool flipHorizontally)
    {
        if (participant.ActorSpriteKey == "vn.actor.pilot" &&
            assets.TryDrawCropped(canvas, "vn.actor.pilot.stage",
                new Rectangle(bounds.Center.X - 151, PanelY - 312, 302, 770), flipHorizontally)) return;
        if (DrawStageActor(participant.ActorSpriteKey, bounds, scale, flipHorizontally)) return;
        if (!assets.HasAsset(participant.ActorSpriteKey) && !string.IsNullOrWhiteSpace(participant.PortraitKey))
            assets.TryDrawCropped(canvas, participant.PortraitKey, bounds, flipHorizontally);
    }

    internal static (Rectangle Bounds, int Scale) StagePlacement(int index, int count, string? key)
    {
        var slot = ActorBounds(index, count);
        if (key == "vn.actor.edric")
            return (new Rectangle(slot.Center.X - 168, PanelY - 432, 336, 432), 3);
        if (key == "unit.flora.thorn-guard")
            return (new Rectangle(slot.Center.X - 236, PanelY - 358, 472, 496), 1);
        if (key == "unit.human.militia")
            return (new Rectangle(slot.Center.X - 253, PanelY - 320, 506, 512), 1);
        if (key == AssetCatalog.FloraHero)
        {
            // Keep the staff visible and hide the lower quarter behind the panel.
            const int floraWidth = 360;
            const int floraHeight = 480;
            return (new Rectangle(slot.Center.X - floraWidth / 2, PanelY - floraHeight * 3 / 4,
                floraWidth, floraHeight), 1);
        }
        if (count > 3 || key is not ("vn.actor.commander" or "vn.actor.caretaker" or
            "vn.actor.mother" or "vn.actor.watchman" or "vn.actor.ferryman" or "vn.actor.gardener" or
            "vn.actor.morwen" or "vn.actor.scribe" or "vn.actor.pilot" or "vn.actor.keeper"))
            return (slot, ActorDisplayScale);

        // The panel masks the bottom 40 rows of full-length sprites. Edric is already cropped.
        const int scale = 3;
        const int width = 112 * scale;
        var x = (slot.Center.X - width / 2 + 1) / scale * scale;
        return (new Rectangle(x, PanelY - 104 * scale, width, 144 * scale), scale);
    }

    private bool DrawStageActor(string? key, Rectangle bounds, int scale, bool flipHorizontally) =>
        key is AssetCatalog.FloraHero or "unit.flora.thorn-guard" or "unit.human.militia"
            ? assets.TryDrawCropped(canvas, key, bounds, flipHorizontally)
            : !string.IsNullOrWhiteSpace(key) &&
              assets.TryDrawIntegerScaled(canvas, key, bounds, scale, flipHorizontally);

    internal static Rectangle ActorBounds(int index, int count)
    {
        if (count is >= 1 and <= 3)
        {
            var slotX = count switch
            {
                1 => 528,
                2 => index == 0 ? 320 : 736,
                _ => index switch { 0 => 160, 1 => 528, _ => 896 }
            };
            return new Rectangle(slotX, ActorBaseline - ActorDisplayHeight, ActorDisplayWidth, ActorDisplayHeight);
        }

        return LegacyActorBounds(index, count);
    }

    internal static bool ShouldFlipStageActor(int actorIndex,
        IReadOnlyList<DialogueParticipant> participants, string speakerId)
    {
        if (actorIndex < 0 || actorIndex >= participants.Count || participants.Count < 2)
            return false;

        var speakerIndex = -1;
        var edricIndex = -1;
        for (var index = 0; index < participants.Count; index++)
        {
            if (participants[index].Id == speakerId) speakerIndex = index;
            if (participants[index].Id == "edric") edricIndex = index;
        }
        if (speakerIndex < 0) return false;

        var targetIndex = actorIndex == speakerIndex
            ? (participants[actorIndex].Id != "edric" && edricIndex >= 0
                ? edricIndex
                : FindNearestActor(actorIndex, participants.Count))
            : speakerIndex;
        if (targetIndex < 0 || targetIndex == actorIndex) return false;

        var actorBounds = StagePlacement(actorIndex, participants.Count,
            participants[actorIndex].ActorSpriteKey).Bounds;
        var targetBounds = StagePlacement(targetIndex, participants.Count,
            participants[targetIndex].ActorSpriteKey).Bounds;
        return targetBounds.Center.X < actorBounds.Center.X;
    }

    internal static bool ShouldFlipSpeakerAvatar(int speakerIndex,
        IReadOnlyList<DialogueParticipant> participants, string speakerId) =>
        participants.Any(participant => !string.IsNullOrWhiteSpace(participant.ActorSpriteKey)) &&
        ShouldFlipStageActor(speakerIndex, participants, speakerId);

    private static int FindNearestActor(int actorIndex, int count) =>
        count < 2 ? -1 : actorIndex == 0 ? 1 : actorIndex - 1;

    private static Rectangle LegacyActorBounds(int index, int count)
    {
        const int areaX = 30;
        const int areaY = 76;
        const int areaWidth = 1220;
        const int areaHeight = 338;
        var columns = count switch { <= 1 => 1, <= 3 => count, 4 => 2, _ => 3 };
        var rows = (int)Math.Ceiling(count / (double)columns);
        var cellWidth = areaWidth / columns;
        var cellHeight = areaHeight / rows;
        var width = Math.Min(columns == 1 ? 300 : columns == 2 ? 280 : 250, cellWidth - 20);
        var height = Math.Min(320, cellHeight - 8);
        var column = index % columns;
        var row = index / columns;
        var x = areaX + column * cellWidth + (cellWidth - width) / 2;
        var y = areaY + row * cellHeight + (cellHeight - height) / 2;
        return new Rectangle(x, y, width, height);
    }
}
