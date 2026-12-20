using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Geometry;
using Game.MonoGame.Rendering;

namespace Game.MonoGame.Screens;

/// <summary>Подготовка кадров демонстрационного боя без доступа к экрану кампании.</summary>
internal sealed class BattlePreviewSetup
{
    internal sealed record AttackPreview(BattleUnit Actor, BattleUnit Target, int Frames, float Step, float Remaining);

    public AttackPreview? Animation { get; private set; }
    public HexCoord? Hover { get; private set; }
    public bool HealMode { get; private set; }
    public string? Message { get; private set; }

    public static BattleDemo CreateDemo(UnitCatalog catalog, int seed, BattleCaptureStage capture) =>
        BattleDemo.Create(catalog, seed,
            inquisitorPreview: capture == BattleCaptureStage.HolyFire,
            fullRoster: capture == BattleCaptureStage.Initiative,
            mountain: capture == BattleCaptureStage.Outpost,
            undeadPreview: capture == BattleCaptureStage.Undead,
            hunterPreview: capture is BattleCaptureStage.HunterAttack or BattleCaptureStage.HunterRest);

    public BattlePreviewSetup(BattleCaptureStage capture, BattleInteraction interaction, BattleHighlights highlights)
    {
        var battle = interaction.Battle;
        if (capture == BattleCaptureStage.HolyFire)
        {
            var caster = battle.Units.First(unit => unit.UnitTypeId == "human.inquisitor");
            for (var step = 0; step < battle.Units.Count && battle.ActiveUnit != caster; step++)
                battle.EndActivation();
            highlights.Refresh(interaction);
            var target = battle.Units.First(unit => unit.Side != caster.Side &&
                caster.Position.DistanceTo(unit.Position) > 1);
            Animation = new(caster, target, 4, 0.08f, 0.48f);
            Message = "ПРЕДПРОСМОТР: АВТОМАТИЧЕСКАЯ АТАКА ИНКВИЗИТОРА.";
            return;
        }
        if (capture == BattleCaptureStage.Initiative)
        {
            BattleCaptureSetup.Advance(battle, capture);
            highlights.Refresh(interaction);
            Message = "ОЧЕРЕДЬ: ТЕКУЩИЙ ОТРЯД СЛЕВА. ПОХОДИВШИЕ УБРАНЫ ДО НОВОГО РАУНДА.";
            return;
        }
        if (capture is BattleCaptureStage.HunterAttack or BattleCaptureStage.HunterRest)
        {
            var cell = BattleCaptureSetup.Advance(battle, capture);
            highlights.Refresh(interaction);
            if (capture == BattleCaptureStage.HunterAttack)
            {
                var actor = battle.ActiveUnit!;
                var target = battle.Units.Single(unit => unit.IsAlive && unit.Position == cell);
                if (!battle.Attack(actor.Id, target.Id))
                    throw new InvalidOperationException("Cannot execute the hunter capture attack.");
                Animation = new(actor, target, 4, 0.08f, 0.48f);
            }
            Message = capture == BattleCaptureStage.HunterAttack
                ? "ЛОВЧИЙ: ПРИСЕДАЮЩАЯ АТАКА СОХРАНЯЕТ МАСШТАБ ТЕЛА." : "ЛОВЧИЙ: ПОЗА ПЕРЕД ДОСТУПНОЙ АТАКОЙ.";
            return;
        }
        if (capture is BattleCaptureStage.Range or BattleCaptureStage.BlockedShot)
        {
            for (var step = 0; step < battle.Units.Count * 2 &&
                 battle.ActiveUnit?.UnitTypeId != "flora.sprout"; step++)
            {
                battle.EndActivation();
                if (battle.ActiveUnit is null) battle.StartRound();
            }
            highlights.Refresh(interaction);
            Hover = highlights.Attack.Where(cell => !highlights.Movement.Contains(cell) &&
                    battle.Units.All(unit => unit.Position != cell) &&
                    (capture != BattleCaptureStage.BlockedShot ||
                     !BattleRules.CanAttackTile(battle.ActiveUnit!, battle.Map.GetTile(cell)!, battle.Map)))
                .OrderBy(cell => cell.DistanceTo(battle.ActiveUnit!.Position))
                .LastOrDefault();
            Message = "ЗЕЛЁНЫЙ: ХОД. СВЕТЛОЕ ЗОЛОТО С ТЁМНОЙ ОБВОДКОЙ: ДАЛЬНОСТЬ. КРАСНЫЙ: ЦЕЛЬ.";
            return;
        }
        if (capture is BattleCaptureStage.Target or BattleCaptureStage.AfterAttack or BattleCaptureStage.ActionLock)
        {
            Hover = BattleCaptureSetup.Advance(battle,
                capture == BattleCaptureStage.ActionLock ? BattleCaptureStage.Target : capture);
            highlights.Refresh(interaction);
            if (capture == BattleCaptureStage.ActionLock)
            {
                var actor = battle.ActiveUnit!;
                var target = battle.Units.Single(unit => unit.IsAlive && unit.Position == Hover);
                if (!battle.Attack(actor.Id, target.Id))
                    throw new InvalidOperationException("Cannot execute the action-lock capture attack.");
                Animation = new(actor, target, 4, 0.1f, 0.4f);
                highlights.Refresh(interaction);
                return;
            }
            Message = "КРАСНЫЙ КОНТУР: ЦЕЛЬ МОЖНО АТАКОВАТЬ СЕЙЧАС.";
            if (capture == BattleCaptureStage.AfterAttack)
            {
                Hover = highlights.Movement.OrderBy(cell => cell.DistanceTo(battle.ActiveUnit!.Position)).FirstOrDefault();
                Message = "АТАКА ИСПОЛЬЗОВАНА. ЗЕЛЁНЫЕ КЛЕТКИ: МОЖНО ЕЩЁ ПЕРЕМЕСТИТЬСЯ.";
            }
            return;
        }
        if (capture is BattleCaptureStage.RangedTarget or BattleCaptureStage.SpriteTarget)
        {
            Hover = BattleCaptureSetup.Advance(battle, BattleCaptureStage.RangedTarget);
            highlights.Refresh(interaction);
            Message = "ЗОЛОТО: РАДИУС. КРАСНЫЙ: ДОСТУПНАЯ ЦЕЛЬ. МЕЧ: АТАКА.";
            return;
        }
        if (capture is BattleCaptureStage.Arrow or BattleCaptureStage.Magic or
            BattleCaptureStage.ArrowImpact or BattleCaptureStage.MagicImpact or BattleCaptureStage.Melee)
        {
            if (capture == BattleCaptureStage.Melee)
            {
                var meleeActor = battle.Units.First(unit => unit.UnitTypeId == "flora.thorn-guard");
                var meleeTarget = battle.Units.First(unit => unit.Side != meleeActor.Side);
                for (var step = 0; step < battle.Units.Count && battle.ActiveUnit != meleeActor; step++)
                    battle.EndActivation();
                highlights.Refresh(interaction);
                Animation = new(meleeActor, meleeTarget, 4, 0.1f, 0.4f);
                Message = "ПРЕДПРОСМОТР: УДАР КАБАЧКА БЕЗ СНАРЯДА.";
                return;
            }
            var arrow = capture is BattleCaptureStage.Arrow or BattleCaptureStage.ArrowImpact;
            var impact = capture is BattleCaptureStage.ArrowImpact or BattleCaptureStage.MagicImpact;
            var attackerId = arrow ? "human.longbow" : "flora.ember-bloom";
            var attacker = battle.Units.First(unit => unit.UnitTypeId == attackerId);
            var target = battle.Units.First(unit => unit.Side != attacker.Side);
            for (var step = 0; step < battle.Units.Count && battle.ActiveUnit != attacker; step++)
                battle.EndActivation();
            highlights.Refresh(interaction);
            Animation = new(attacker, target, (impact ? 8 : 4), impact ? 0.075f : 0.08f, AttackAnimationTiming.Duration - (impact ? 0.6f : 0.32f));
            Message = arrow ? "ПРЕДПРОСМОТР: СТРЕЛА." : "ПРЕДПРОСМОТР: ПЛАМЕННЫЙ СНАРЯД.";
            return;
        }
        if (capture != BattleCaptureStage.Opening)
        {
            Hover = BattleCaptureSetup.Advance(battle, capture);
            HealMode = capture == BattleCaptureStage.Healing;
            Message = HealMode ? "H: ЛЕЧЕНИЕ. ЛКМ ПО РАНЕНОМУ СОЮЗНИКУ ВОССТАНОВИТ 10 ОЗ." : "БОЙ ЗАВЕРШЁН.";
            highlights.Refresh(interaction);
        }
    }
}
