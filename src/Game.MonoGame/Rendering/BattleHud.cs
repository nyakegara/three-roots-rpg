using Game.Core.Campaigns;
using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Geometry;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

/// <summary>Compact wood-and-bronze battle commands, unit details, and initiative strip.</summary>
internal sealed class BattleHud(PixelCanvas canvas, AssetCatalog assets, UnitCatalog units)
{
    public string HeroId { get; set; } = "flora";
    public string HeroFactionId { get; set; } = "flora";

    internal static string FactionLabel(string? factionId) => factionId switch
    {
        "human" => "ЛЮДИ",
        "undead" => "НЕЖИТЬ",
        _ => "ФЛОРА"
    };
    internal static bool CanIssueCommands(Battle battle, bool actionInProgress) =>
        !actionInProgress && !battle.IsFinished && battle.ActiveUnit is { IsAlive: true, Side: BattleSide.Player };

    internal static string AttackDamageLabel(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.Ability != UnitAbility.RadiantModes)
            return $"УРОН {BattleRules.GetBaseAttackDamage(unit)}";
        var ranged = BattleRules.GetBaseAttackDamage(unit,
            new HexCoord(unit.Position.Q + 2, unit.Position.R));
        var melee = BattleRules.GetBaseAttackDamage(unit,
            new HexCoord(unit.Position.Q + 1, unit.Position.R));
        return $"УРОН ДАЛЬН. {ranged} / МОЛОТ {melee}";
    }

    public static readonly Rectangle EndTurnButton = new(1046, 641, 210, 42);
    public static readonly Rectangle GridButton = new(814, 623, 103, 37);
    public static readonly Rectangle AbilityButton = new(924, 623, 114, 37);
    public static readonly Rectangle RaiseButton = new(814, 666, 224, 36);
    private readonly PixelFont _font = new(canvas);
    private static readonly Color Bronze = new(172, 128, 71);
    private static readonly Color Gold = new(242, 195, 112);
    private static readonly Color Text = new(252, 239, 205);
    private static readonly Color Shadow = new(26, 22, 20);
    private static readonly Color Ally = new(142, 187, 94);
    private static readonly Color Enemy = new(221, 107, 81);
    private Color Background => HeroId switch
    {
        "morven" or "undead" => new(39, 26, 47),
        "edric" or "human" => new(26, 34, 52),
        _ => new(30, 44, 31)
    };
    private Color Accent => HeroId switch
    {
        "morven" or "undead" => new(210, 172, 236),
        "edric" or "human" => new(159, 200, 238),
        _ => new(182, 217, 129)
    };

    public void Draw(Battle battle, string message, BattleUnit? hoveredUnit, bool healMode, bool showGrid,
        CampaignBattle? session, bool targeting, bool actionInProgress, HexCoord? hoveredCell)
    {
        var active = battle.ActiveUnit;
        var turn = battle.IsFinished ? "ИТОГ" : active?.Side == BattleSide.Player ? "ВАШ ХОД" : "ХОД ВРАГА";
        Panel(14, 14, 297, 100);
        var portrait = new Rectangle(25, 25, 78, 78);
        if (!assets.TryDraw(canvas, AssetCatalog.PortraitKey(HeroId), portrait))
            FantasyArt.DrawPortrait(canvas, portrait, true);
        var hero = HeroId switch { "edric" or "human" => "ЭДРИК", "morven" or "undead" => "МОРВЕН", _ => "ЛИАРА" };
        _font.Draw(hero, 118, 30, Accent);
        _font.Draw($"РАУНД {battle.Round}", 118, 56, Text);
        _font.Draw(turn, 118, 82, Gold);
        DrawInitiative(battle);
        DrawRoots(battle);

        canvas.Rect(0, 610, 1280, 110, Shadow);
        Panel(8, 610, 362, 103);
        Panel(377, 610, 414, 103);
        Panel(798, 610, 474, 103);
        if ((hoveredUnit ?? active) is { } unit)
        {
            var destination = hoveredUnit is null && hoveredCell is { } cell && !actionInProgress
                ? battle.Map.GetTile(cell)?.Height : null;
            DrawUnit(unit, destination);
        }
        DrawMessage(message);
        var ready = CanIssueCommands(battle, actionInProgress);
        Button(GridButton, "G СЕТКА", true, showGrid);
        if (active is { Ability: UnitAbility.HealAlly or UnitAbility.SacrificePulse })
            Button(AbilityButton, active.Ability == UnitAbility.HealAlly ? "H ЛЕЧИТЬ" : "A ВОЛНА",
                ready && !targeting && !battle.HasAttacked(active.Id), healMode);
        if (session is { HasMorwenAbility: true })
        {
            var available = ready && !session.MorwenAbilityUsed && session.GetMorwenRaiseOptions().Count > 0;
            Button(RaiseButton, targeting ? "ESC ОТМЕНА" : session.MorwenAbilityUsed ? "ИСПОЛЬЗОВАНО" : "M ПОДНЯТЬ ПАВШИХ",
                available || targeting, targeting);
        }
        else if (active is not null && ready)
            _font.Draw($"ХОД {(battle.HasMoved(active.Id) ? "-" : "+")}  АТАКА {(battle.HasAttacked(active.Id) ? "-" : "+")}", 822, 678, Accent);
        Button(EndTurnButton, active?.Side == BattleSide.Enemy ? "ХОД ВРАГА" : "ЗАВЕРШИТЬ ХОД",
            ready && !targeting, ready && !targeting);
    }

    private void DrawUnit(BattleUnit unit, int? destination)
    {
        Icon(unit, new Rectangle(20, 621, 76, 80));
        var name = units.Get(unit.UnitTypeId)?.Name ?? unit.UnitTypeId;
        Fit(name, 108, 628, 244, unit.Side == BattleSide.Player ? Accent : Enemy);
        var max = unit.MaximumHitPointsAtBattleStart;
        Fit($"ОЗ {unit.RemainingHitPoints}/{max}  БОЙЦОВ {unit.Count}", 108, 654, 244, Text);
        canvas.Rect(108, 679, 240, 8, Shadow);
        canvas.Rect(109, 680, (int)(238L * unit.RemainingHitPoints / Math.Max(1, max)), 6,
            unit.Side == BattleSide.Player ? Ally : Enemy);
        Fit(AttackDamageLabel(unit), 391, 626, 128, Text);
        _font.Draw($"ХОД {unit.Movement}", 528, 626, Text);
        var elevation = $"ВЫСОТА {unit.Height}";
        if (destination is { } height && height != unit.Height) elevation += $" > {height}";
        Fit(elevation, 624, 626, 154, Text);
        var ability = unit.Ability switch
        {
            UnitAbility.SacrificePulse => "УДАРНАЯ ВОЛНА / РАДИУС 4 / -10% ОЗ",
            UnitAbility.Burn => "ПОДЖОГ 10% НА 3 ХОДА",
            UnitAbility.Stun => "ОГЛУШЕНИЕ НА ХОД / 1 ИЗ 6",
            UnitAbility.Vampirism => "ВАМПИРИЗМ 20%",
            UnitAbility.Momentum => "УБИЙСТВО: +3 К СЛЕД. ХОДУ",
            UnitAbility.KnightWard => "ДАЛЬНИЙ УРОН -20%",
            UnitAbility.Hunter => "+50% ПО СТРЕЛКАМ / УКЛОНЕНИЕ 10%",
            UnitAbility.ConvertOnHit => "ПОДЧИНЕНИЕ НА 3 РАУНДА / 1 ИЗ 8",
            UnitAbility.HealAlly => $"ЛЕЧЕНИЕ +{BattleRules.GetHealingAmount(unit)} ОЗ",
            UnitAbility.RadiantModes => $"ОГОНЬ ДО {BattleRules.HolyFireRange} / МОЛОТ РЯДОМ",
            _ => unit.IsRanged ? $"ДАЛЬНОСТЬ {unit.Range} / +2 С ВЫСОТЫ" : "БЛИЖНИЙ БОЙ"
        };
        Fit(ability, 391, 647, 384, Accent);
        canvas.Rect(391, 665, 385, 1, Bronze);
    }

    private void DrawMessage(string message)
    {
        if (message.Length <= 32) { _font.Draw(message, 391, 680, Gold); return; }
        var y = 673;
        while (message.Length > 64)
        {
            var split = message.LastIndexOf(' ', 64);
            if (split <= 0) split = 64;
            _font.Draw(message[..split], 391, y, Text, 1);
            message = message[split..].TrimStart();
            y += 12;
        }
        _font.Draw(message, 391, y, Text, 1);
    }

    private void DrawInitiative(Battle battle)
    {
        var order = battle.RemainingInitiative.Take(8).ToArray();
        if (order.Length == 0) return;
        var width = order.Length * 58 + 19;
        Panel(1266 - width, 14, width, 82);
        var x = 1278 - width;
        foreach (var unit in order)
        {
            var active = unit.Id == battle.ActiveUnit?.Id;
            canvas.Rect(x, 25, 53, 60, Shadow);
            canvas.Frame(x, 25, 53, 60, active ? Gold : Bronze, active ? 3 : 1);
            Icon(unit, new Rectangle(x + 4, 28, 45, 52));
            canvas.Rect(x + 3, 80, 47, 3, unit.Side == BattleSide.Player ? Ally : Enemy);
            var count = unit.Count.ToString();
            var scale = count.Length <= 2 ? 2 : 1;
            var size = count.Length * 6 * scale + 4;
            canvas.Rect(x + 50 - size, 62, size, 18, Shadow);
            _font.Draw(count, x + 52 - size, 64, Text, scale);
            x += 58;
        }
    }

    private void Icon(BattleUnit unit, Rectangle bounds)
    {
        var key = unit.IsHero ? AssetCatalog.HeroKey(HeroId) : units.Get(unit.UnitTypeId)?.ArtKey;
        if (key is null || !assets.TryDrawCropped(canvas, key, bounds))
            assets.TryDrawCropped(canvas, AssetCatalog.HumanGuard, bounds);
    }

    internal static readonly Color RootActive = new(184, 126, 223);
    internal static readonly Color RootPending = new(255, 220, 142);

    private void DrawRoots(Battle battle)
    {
        if (battle.VolleyTarget != null)
        {
            Panel(330, 14, 448, 96);
            _font.Draw($"ГРАД СТРЕЛ    /    {Battle.VolleyDamage} УРОНА", 350, 29, Gold, 2);
            _font.Draw($"ДО РАУНДА {battle.Round + 1} ПОКИНЬТЕ КРАСНУЮ ЗОНУ", 345, 69, Text, 2);
            return;
        }
        var active = battle.ActiveRoots.Count > 0;
        var pending = battle.PendingRoots.Count > 0;
        if (!active && !pending) return;
        Panel(330, 14, 448, 96);
        _font.Draw("КОРНИ ЛИАРЫ", 350, 29, Gold);
        _font.Draw("ДВИЖЕНИЕ ЗАПРЕЩЕНО", 546, 29, Text);
        canvas.Rect(349, 51, 410, 1, Bronze);
        if (active)
        {
            canvas.Rect(351, 69, 14, 14, RootActive);
            _font.Draw("СЕЙЧАС", 375, 69, Text);
        }
        if (pending)
        {
            var x = active ? 499 : 351;
            canvas.Frame(x, 69, 14, 14, RootPending, 2);
            _font.Draw("В СЛЕДУЮЩЕМ РАУНДЕ", x + 24, 69, Text);
        }
    }

    private void Fit(string text, int x, int y, int width, Color color) =>
        _font.Draw(text, x, y, color, text.Length * 12 <= width ? 2 : 1);

    private void Panel(int x, int y, int w, int h)
    {
        canvas.Rect(x, y, w, h, Background);
        canvas.Frame(x, y, w, h, Bronze, 2);
        foreach (var dx in new[] { x, x + w - 5 })
            foreach (var dy in new[] { y, y + h - 5 })
                canvas.Rect(dx, dy, 5, 5, Gold);
    }

    private void Button(Rectangle bounds, string text, bool enabled, bool selected)
    {
        var fill = enabled && selected;
        canvas.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height, fill ? Gold : Background);
        canvas.Frame(bounds.X, bounds.Y, bounds.Width, bounds.Height, enabled ? Gold : Bronze, 2);
        _font.Draw(text, bounds.Center.X - text.Length * 6, bounds.Center.Y - 7,
            fill ? Background : enabled ? Text : Bronze);
    }
}
