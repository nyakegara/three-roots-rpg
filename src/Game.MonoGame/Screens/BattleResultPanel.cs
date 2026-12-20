using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.Core.Content;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class BattleResultPanel(PixelCanvas canvas, PixelFont font, UnitCatalog catalog)
{
    private static readonly Color Gold = new(218, 190, 113);
    public static readonly Rectangle RestartButton = new(444, 488, 186, 34);
    public static readonly Rectangle ExitButton = new(650, 488, 186, 34);
    public static readonly Rectangle ReturnButton = new(517, 488, 246, 34);

    public void Draw(Battle battle, CampaignBattle? session, string? error)
    {
        canvas.Rect(0, 0, 1280, 610, Color.Black * 0.6f);
        canvas.Rect(368, 164, 544, 386, new Color(44, 36, 25));
        canvas.Frame(368, 164, 544, 386, Gold, 2);
        var title = battle.Winner == BattleSide.Player ? "ПОБЕДА" : "ПОРАЖЕНИЕ";
        font.Draw(title, 640 - title.Length * 12, 190, Gold, 4);
        font.Draw("ОТРЯД", 402, 244, Gold, 1);
        font.Draw("ВЫЖИЛО / ПОГИБЛО", 732, 244, Gold, 1);
        var index = 0;
        foreach (var unit in battle.Units.Where(unit => unit.OriginalSide == BattleSide.Player))
        {
            var initial = unit.MaximumHitPointsAtBattleStart / unit.HitPointsPerCreature;
            font.Draw(catalog.Get(unit.UnitTypeId)?.Name ?? unit.UnitTypeId, 402, 274 + index * 30, new Color(221, 211, 174), 2);
            font.Draw($"{unit.Count} / {initial - unit.Count}", 732, 274 + index++ * 30, Gold, 2);
        }
        if (session is not null)
        {
            var encounter = session.Encounter;
            font.Draw(error ?? (battle.Winner == BattleSide.Player
                ? $"НАГРАДА: {encounter.GoldReward} ЗОЛОТА, {encounter.ExperienceReward} ОПЫТА."
                : "ПОРАЖЕНИЕ: НАГРАДЫ НЕТ. ПОТЕРИ СОХРАНЯТСЯ."), 402, 444, Gold, 1);
            font.Draw("ВЫЖИВШИЕ ВЕРНУТСЯ В АРМИЮ ПОЛНОСТЬЮ ЗДОРОВЫМИ.", 402, 461, Gold, 1);
            ResultButton(ReturnButton, "ENTER / ESC: НА КАРТУ");
        }
        else
        {
            font.Draw("ПРОБНЫЙ БОЙ: АРМИЯ КАМПАНИИ НЕ ИЗМЕНЯЕТСЯ.", 402, 444, Gold, 1);
            ResultButton(RestartButton, "R: ПОВТОРИТЬ");
            ResultButton(ExitButton, "ESC: В МЕНЮ");
        }
    }

    private void ResultButton(Rectangle rect, string text)
    {
        canvas.Frame(rect.X, rect.Y, rect.Width, rect.Height, Gold, 1);
        font.Draw(text, rect.X + (rect.Width - text.Length * 6) / 2, rect.Y + 13, Gold, 1);
    }
}
