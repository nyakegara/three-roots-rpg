using Game.Core.Combat;
using Game.Core.Content;
using Microsoft.Xna.Framework;
using static Game.MonoGame.Screens.RecruitmentLayout;

namespace Game.MonoGame.Screens;

internal sealed partial class RecruitmentScreen
{
    private static readonly Color Ink = new(14, 23, 24), Paper = new(255, 244, 208),
        Gold = new(237, 193, 111), Rim = new(143, 123, 78), Muted = new(203, 201, 181);

    private readonly record struct Theme(string Art, Color Panel, Color Selected, Color Light);
    private Theme Palette => _hero.FactionId switch
    {
        "human" => new("menu.1", new(24, 36, 60), new(48, 75, 111), new(165, 211, 255)),
        "undead" => new("menu.2", new(38, 28, 51), new(80, 54, 94), new(214, 175, 245)),
        _ => new("menu.0", new(20, 39, 32), new(52, 83, 54), new(182, 219, 122))
    };

    public void Draw()
    {
        var theme = Palette;
        _assets.TryDraw(_canvas, theme.Art, new Rectangle(0, -325, 2112, 1188));
        _canvas.Rect(0, 0, 1280, 720, Ink * .23f);
        Box(new(30, 20, 1220, 74), Ink * .96f, Rim);
        var title = _siteName.ToUpperInvariant();
        Text(title, 56, 46, Paper, title.Length > (DeliveryLabel is null ? 25 : 16) ? 2 : 3);
        if (NextSite is not null) Button(Delivery, DeliveryLabel!);
        else if (DeliveryLabel is not null) Center(DeliveryLabel, Delivery.Center.X, 49, Gold);
        else Text($"РЕПУТАЦИЯ  {_hero.Reputation:+#;-#;0}", 550, 49, Muted);
        Text($"ЗОЛОТО  {_hero.Gold}", 766, 49, Gold);
        Button(Back, "ESC  НАЗАД");
        if (_selectedOffer < 0) { Text("НЕТ ДОСТУПНЫХ ОТРЯДОВ", 400, 340, Paper); return; }

        for (int i = 0; i < _site.Offers.Count; i++)
        {
            var entry = _site.Offers[i];
            var r = Offer(i);
            bool active = i == _selectedOffer;
            Box(r, active ? theme.Selected : Ink, active ? Gold : Rim);
            Sprite(entry.UnitTypeId, new(r.X + 13, r.Y + 8, 84, 78));
            Center("x" + entry.RemainingStock, r.Center.X, r.Y + 91, active ? Gold : Paper);
        }

        var offer = _site.Offers[_selectedOffer];
        var unit = _units.Get(offer.UnitTypeId);
        if (unit is null) { Text("ОТРЯД НЕДОСТУПЕН", 800, 320, Paper); return; }
        var bounds = new Rectangle(229, 156, 396, 346);
        bounds.Y += bounds.Bottom - _assets.GetCroppedDestination(unit.ArtKey, bounds).Bottom;
        if (_hero.FactionId is "human" or "undead") DrawStoneBase();
        FantasyArt.Oval(_canvas, 427, 496, 105, 14, Ink * .55f);
        Sprite(offer.UnitTypeId, bounds);
        DrawArmy(offer.UnitTypeId);
        DrawDetails(unit);
        DrawOrder();
    }

    private void DrawStoneBase()
    {
        var face = _hero.FactionId == "human" ? new Color(77, 78, 93) : new Color(79, 69, 89);
        FantasyArt.Oval(_canvas, 427, 519, 174, 24, Ink * .65f);
        FantasyArt.Oval(_canvas, 427, 511, 164, 24, Ink);
        FantasyArt.Oval(_canvas, 427, 509, 162, 23, face * .85f);
        FantasyArt.Oval(_canvas, 427, 499, 165, 25, Ink);
        FantasyArt.Oval(_canvas, 427, 498, 162, 24, Rim);
        FantasyArt.Oval(_canvas, 427, 497, 159, 23, face);
        FantasyArt.Oval(_canvas, 427, 497, 141, 19, Ink);
        FantasyArt.Oval(_canvas, 427, 497, 138, 18, face);
        for (int i = -2; i <= 2; i++)
        {
            int x = i * 58;
            int y = 520 - x * x / 970;
            _canvas.Line(new Vector2(427 + x, y), new Vector2(427 + x, y + 10), Ink, 2);
        }
    }

    private void DrawDetails(UnitDefinition unit)
    {
        Box(new(748, 112, 502, 584), Palette.Panel * .98f, Gold);
        _canvas.Frame(756, 120, 486, 568, Rim, 1);
        Center(unit.Name, 999, 145, Paper, unit.Name.Length <= 24 ? 3 : 2);
        Center(unit.IsRanged ? "ДАЛЬНИЙ БОЙ" : "БЛИЖНИЙ БОЙ", 999, 185, Palette.Light);
        void Stat(int i, string title, int value)
        {
            int y = 220 + i * 29;
            Text(title, 837, y, Muted);
            Text(value.ToString(), 1110, y, Paper);
            _canvas.Rect(837, y + 21, 320, 1, Palette.Selected);
        }
        Stat(0, "ЗДОРОВЬЕ", unit.HitPoints);
        Stat(1, "УРОН", unit.Damage);
        Stat(2, "ХОД", unit.Movement);
        Stat(3, "ДАЛЬНОСТЬ", unit.Range);
        Stat(4, "СКОРОСТЬ", unit.Speed);
        var (name, first, second) = unit.Ability switch
        {
            UnitAbility.HealAlly => ("H   ЛЕЧЕНИЕ", $"ВОССТАНАВЛИВАЕТ {BattleRules.GetHealingAmountForType(unit.Id)} ОЗ", "СОЮЗНИКУ ВМЕСТО АТАКИ."),
            UnitAbility.Hunter => ("ОХОТА НА СТРЕЛКОВ", "+50% УРОНА ПО СТРЕЛКАМ.", "ШАНС УКЛОНИТЬСЯ ОТ УДАРА 10%."),
            UnitAbility.Burn => ("ПОДЖОГ", "10% УРОНА ОТРЯДА КАЖДЫЙ ХОД", "В ТЕЧЕНИЕ ТРЁХ ХОДОВ ЦЕЛИ."),
        UnitAbility.Stun => ("ОГЛУШЕНИЕ", "С ШАНСОМ 1 ИЗ 6 ЦЕЛЬ", "ПРОПУСКАЕТ СЛЕДУЮЩИЙ ХОД."),
        UnitAbility.Vampirism => ("ВАМПИРИЗМ", "ВОЗВРАЩАЕТ В ВИДЕ ОЗ 20%", "НАНЕСЁННОГО УРОНА."),
        UnitAbility.Momentum => ("НАТИСК", "ПОСЛЕ УНИЧТОЖЕНИЯ ОТРЯДА", "+3 К ХОДУ НА ОДИН ХОД."),
        UnitAbility.KnightWard => ("ЗАЩИТА ОТ СТРЕЛ", "ПОЛУЧАЕТ НА 20% МЕНЬШЕ УРОНА", "ОТ ДАЛЬНИХ АТАК."),
            UnitAbility.ConvertOnHit => ("СПОРОВЫЙ МОРОК", "ПРИ ПОПАДАНИИ С ШАНСОМ 1 ИЗ 8", "ПОДЧИНЯЕТ ВРАГА НА 3 РАУНДА."),
            UnitAbility.RadiantModes => ("МОЛОТ И СВЯТОЙ ОГОНЬ", "ВБЛИЗИ БЬЁТ МОЛОТОМ, ОГНЁМ", "БЬЁТ НА 6 КЛЕТОК."),
            UnitAbility.SacrificePulse => ("A   УДАРНАЯ ВОЛНА", "БЬЁТ ВСЕХ ВРАГОВ В РАДИУСЕ 4.", "ТЕРЯЕТ 10% ТЕКУЩЕГО ЗДОРОВЬЯ."),
            _ when unit.IsRanged => ("СТРЕЛЬБА", "С ВЫСОТЫ БЬЁТ НА 2 КЛЕТКИ ДАЛЬШЕ.", "КУСТЫ СКРЫВАЮТ ЦЕЛЬ ОТ СТРЕЛ."),
            _ => ("ПЕРВАЯ ЛИНИЯ", "АТАКУЕТ ВПЛОТНУЮ. ПРИКРЫВАЕТ", "СТРЕЛКОВ ОТ БЛИЖНЕГО БОЯ.")
        };
        Text(name, 785, 380, Palette.Light);
        Text(first, 785, 409, Paper);
        Text(second, 785, 433, Paper);
        _canvas.Rect(785, 466, 426, 1, Rim);
    }

    private void DrawOrder()
    {
        var offer = _site.Offers[_selectedOffer];
        int limit = Limit();
        var price = _economy.GetAdjustedUnitCost(_hero, _site, offer);
        var cost = price == offer.BaseUnitCost ? $"ЦЕНА  {price} ЗОЛ." : $"ЦЕНА  {offer.BaseUnitCost} > {price} ЗОЛ.";
        Text(cost, 785, 485, Gold);
        Text($"РЕП. {_hero.Reputation:+#;-#;0}", 1110, 485, Muted);
        Text("КОЛИЧЕСТВО", 785, 531, Muted);
        Text($"В НАЛИЧИИ  {offer.RemainingStock}", 1045, 531, Paper);
        Button(QuantityMinusBounds, "-", enabled: _quantity > 1);
        Center(_quantity.ToString(), QuantityValueBounds.Center.X, 572, Paper, 3);
        Button(QuantityPlusBounds, "+", enabled: _quantity < limit);
        Button(Maximum, "МАКС", enabled: _quantity < limit);
        var track = Slider;
        int filled = limit <= 1 ? 0 : (int)((long)(track.Width - 1) * (_quantity - 1) / (limit - 1));
        _canvas.Rect(track.X, 581, track.Width, 5, Rim);
        if (filled > 0) _canvas.Rect(track.X, 581, filled, 5, Palette.Light);
        Box(new(track.X + filled - 5, 570, 12, 26), limit > 1 ? Gold : Rim, Paper);
        Text($"ИТОГО  {price * _quantity} ЗОЛ.", 785, 634, Gold);
        Button(Purchase, $"НАНЯТЬ  {_quantity}", true, limit > 0);
        string info = limit > 0 ? _message : offer.RemainingStock == 0 ? "ЗАПАС ИСЧЕРПАН" :
            _hero.Gold < price ? "НЕ ХВАТАЕТ ЗОЛОТА" : "В АРМИИ НЕТ МЕСТА";
        Center(info, 999, 672, Palette.Light, 1);
    }

    private void DrawArmy(string selected)
    {
        Box(new(30, 547, 688, 149), Ink * .95f, Rim);
        Text("АРМИЯ ПОСЛЕ НАЙМА", 57, 567, Gold);
        var stacks = _hero.Army.Formation.Positions;
        bool existing = stacks.Any(stack => stack?.UnitTypeId == selected);
        int addAt = Enumerable.Range(0, stacks.Count).FirstOrDefault(i => existing ? stacks[i]?.UnitTypeId == selected : stacks[i] is null, -1);
        for (int i = 0; i < 5; i++)
        {
            var stack = stacks.ElementAtOrDefault(i);
            bool added = _quantity > 0 && i == addAt;
            int x = 57 + i * 94;
            Box(new(x, 596, 86, 74), added ? Palette.Selected : Ink, added ? Palette.Light : Rim);
            if (stack is null && !added) continue;
            var id = stack?.UnitTypeId ?? selected;
            bool wide = id is "undead.nachzehrer" or "undead.asura-preta";
            Sprite(id, wide ? new(x + 3, 598, 75, 63) : new(x + 4, 600, 45, 62));
            var count = ((stack?.Count ?? 0) + (added ? _quantity : 0)).ToString();
            if (wide) _canvas.Rect(x + 51, 641, 32, 21, Ink);
            Center(count, x + 65, 643, Paper, count.Length > 3 ? 1 : 2);
            if (added) Center("+" + _quantity, x + 65, 611, Palette.Light, _quantity > 99 ? 1 : 2);
        }
        Text("ПОПОЛНЕНИЕ", 551, 600, Muted);
        int wait = _site.BattlesUntilRestock;
        Text(wait > 0 ? $"ЧЕРЕЗ {wait} {(wait == 1 ? "БОЙ" : "БОЯ")}" : "ЗАПАС ПОЛОН", 551, 631, Paper);
    }

    private void Sprite(string id, Rectangle bounds)
    {
        if (_units.Get(id) is not { } unit || !_assets.TryDrawCropped(_canvas, unit.ArtKey, bounds))
            Center("?", bounds.Center.X, bounds.Center.Y - 7, Gold);
    }

    private void Text(string s, int x, int y, Color color, int scale = 2) => _font.Draw(s, x, y, color, scale);
    private void Center(string s, int x, int y, Color color, int scale = 2) => Text(s, x - s.Length * 3 * scale, y, color, scale);

    private void Box(Rectangle r, Color bg, Color edge)
    {
        _canvas.Rect(r.X, r.Y, r.Width, r.Height, bg);
        _canvas.Frame(r.X, r.Y, r.Width, r.Height, edge, 2);
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 2; j++) _canvas.Rect(i == 0 ? r.X : r.Right - 5, j == 0 ? r.Y : r.Bottom - 5, 5, 5, edge);
    }

    private void Button(Rectangle r, string label, bool primary = false, bool enabled = true)
    {
        bool hover = enabled && r.Contains(_previousMouse.Position);
        Box(r, primary && enabled ? Gold : hover ? Palette.Selected : Palette.Panel, hover || primary && enabled ? Paper : Rim);
        Center(label, r.Center.X, r.Center.Y - 7, !enabled ? Rim : primary ? Ink : Paper);
    }
}
