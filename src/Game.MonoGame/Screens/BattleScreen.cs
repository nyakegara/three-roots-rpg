using Game.Core.Combat;
using Game.Core.Combat.AI;
using Game.Core.Campaigns;
using Game.Core.Combat.Generation;
using Game.Core.Content;
using Game.Core.Geometry;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

/// <summary>Playable tactical battle. Rules and turn ownership remain in Game.Core.</summary>
internal sealed class BattleScreen : IGameScreen
{
    private readonly PixelCanvas _canvas;
    private readonly AssetCatalog _assets;
    private readonly UnitCatalog _catalog;
    private readonly PixelFont _font;
    private readonly BattleHud _hud;
    private readonly Action _exit;
    private readonly int _seed;
    private readonly CampaignBattle? _campaignBattle;
    private readonly Func<EncounterResolution>? _returnToMap;
    private string? _resultError;
    private readonly BattleHighlights _highlights = new();
    private BattleInteraction _interaction = null!;
    private BattlefieldRenderer _field = null!;
    private MouseState _currentMouse;
    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private HexCoord? _hover;
    private bool _showGrid = true;
    private bool _healMode;
    private bool _morwenTargeting;
    private readonly float _nightBlend;

    private float _volleySeconds;
    private int _volleyRound;
    private float _commanderSeconds;
    private float _morwenFlashSeconds;
    private float _opponentDelay = 0.7f;
    private string? _actionUnitId;
    private string? _actionTargetId;
    private bool _actionSecondary;
    private float _actionSeconds;
    private BattleAttackEffect? _attackEffect;
    private const string MovementHint = "ЛКМ: ПОКАЗАТЬ ПУТЬ. ПОВТОРНАЯ ЛКМ: ПЕРЕМЕСТИТЬ ОТРЯД.";
    private string _message = MovementHint;
    private string? _effect;
    private bool _playedResult;
    internal bool CanPause => !_morwenTargeting && !Battle.IsFinished;
    internal bool IsSiege => _campaignBattle?.Encounter.Id is "last-grove" or "edric-stand";

    internal string? TakeSound()
    {
        if (Battle.IsFinished && !VolleyQueued && !_playedResult && _actionSeconds <= 0)
        {
            _playedResult = true;
            return Battle.Winner == BattleSide.Player ? "victory" : "defeat";
        }
        var effect = _effect;
        _effect = null;
        return effect;
    }

    private Battle Battle => _interaction.Battle;
    private bool VolleyQueued => Battle.VolleyImpact != null && _volleyRound != Battle.Round;
    private bool CanIssueCommands => !VolleyQueued && BattleHud.CanIssueCommands(Battle, _actionSeconds > 0f);
    private static readonly Color Gold = new(218, 190, 113);
    private static readonly Color Green = new(149, 190, 107);
    private static readonly Color Red = new(210, 118, 89);
    private static readonly Color Blue = new(125, 195, 185);
    private static readonly int[] EdgeByNeighbor = [1, 0, 5, 4, 3, 2];
    private readonly BattleResultPanel _results;
    private BattleCommanderRenderer _commanders = null!;

    public BattleScreen(PixelCanvas canvas, AssetCatalog assets, UnitCatalog catalog,
        int seed, bool night, Action exit, BattleCaptureStage capture = BattleCaptureStage.Opening)
        : this(canvas, assets, catalog, exit, night)
    {
        _seed = seed;
        var demo = BattlePreviewSetup.CreateDemo(catalog, seed, capture);
        LoadBattle(demo.Battle, demo.Field);
        if (capture is BattleCaptureStage.Opening or BattleCaptureStage.Undead or BattleCaptureStage.Outpost) return;

        var preview = new BattlePreviewSetup(capture, _interaction, _highlights);
        _hover = preview.Hover;
        _healMode = preview.HealMode;
        _message = preview.Message ?? _message;
        if (preview.Animation is { } animation)
        {
            BeginAttackAnimation(animation.Actor, animation.Target);
            for (var frame = 0; frame < animation.Frames; frame++)
                _attackEffect!.Advance(animation.Step);
            _actionSeconds = animation.Remaining;
        }
        if (capture == BattleCaptureStage.SpriteTarget) CaptureSpriteTarget();
    }

    internal bool PrepareMorwenRaisePreview()
    {
        if (_campaignBattle is null || _campaignBattle.GetMorwenRaiseOptions().Count == 0) return false;
        _morwenTargeting = true;
        _message = "ПРЕДПРОСМОТР: ВЫБЕРИТЕ ОТРЯД, ЧТОБЫ ПОДНЯТЬ ЧАСТЬ ПОТЕРЬ.";
        _highlights.Refresh(_interaction);
        return true;
    }

    public BattleScreen(PixelCanvas canvas, AssetCatalog assets, UnitCatalog catalog, CampaignBattle session,
        Func<EncounterResolution> returnToMap, Action exit, MouseState initialMouse, KeyboardState initialKeyboard)
        : this(canvas, assets, catalog, exit, session.IsNight)
    {
        _hud.HeroId = session.HeroId;
        _hud.HeroFactionId = session.PlayerFactionId;
        _seed = session.Encounter.Seed;
        _campaignBattle = session;
        _returnToMap = returnToMap;
        LoadBattle(session.Battle, session.Field);
        _previousMouse = initialMouse;
        _previousKeyboard = initialKeyboard;
    }

    private BattleScreen(PixelCanvas canvas, AssetCatalog assets, UnitCatalog catalog, Action exit, bool night)
    {
        _canvas = canvas;
        _assets = assets;
        _catalog = catalog;
        _font = new PixelFont(canvas);
        _results = new BattleResultPanel(canvas, _font, catalog);
        _hud = new BattleHud(canvas, assets, catalog);
        _exit = exit;
        _nightBlend = night ? 1f : 0f;
    }

    private void Restart()
    {
        var demo = BattleDemo.Create(_catalog, _seed);
        LoadBattle(demo.Battle, demo.Field);
    }

    private void LoadBattle(Battle battle, GeneratedBattlefield field)
    {
        _volleyRound = 0;
        _volleySeconds = 0;
        _interaction = new BattleInteraction(battle);
        _field = new BattlefieldRenderer(_canvas, _assets, field.Map, field.Props, field.Terrain);
        _commanders = new BattleCommanderRenderer(_canvas, _assets, _font, _field, _campaignBattle);
        _healMode = false;
        _hover = null;
        _opponentDelay = 0.7f;
        _actionUnitId = null;
        _actionTargetId = null;
        _actionSeconds = 0f;
        _attackEffect = null;
        _message = MovementHint;
        _highlights.Refresh(_interaction);
    }

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {

        _commanderSeconds += Math.Clamp(elapsedSeconds, 0f, 0.1f);
        _morwenFlashSeconds = Math.Max(0f, _morwenFlashSeconds - Math.Clamp(elapsedSeconds, 0f, 0.1f));
        _currentMouse = mouse;
        if (mouse.Y < 610 && mouse.Y >= 0)
        {
            var spriteHit = HitTestBattle(mouse.Position);
            _hover = _healMode
                ? spriteHit
                : ResolveGroundPriority(spriteHit, _field.HitTest(mouse.Position));
        }
        else
        {
            _hover = null;
        }
        var input = new BattleInput(mouse, _previousMouse, keyboard, _previousKeyboard);
        if (input.Pressed(Keys.G) || input.Clicked(BattleHud.GridButton)) _showGrid = !_showGrid;


        if (_actionSeconds > 0f)
        {
            _actionSeconds = Math.Max(0f, _actionSeconds - Math.Clamp(elapsedSeconds, 0f, 0.1f));
            if (_volleySeconds > 0) _volleySeconds = _actionSeconds;
            _attackEffect?.Advance(elapsedSeconds);
        }
        else if (VolleyQueued)
        {
            _volleyRound = Battle.Round;
            _actionSeconds = _volleySeconds = .9f;
            _actionUnitId = null;
            _actionTargetId = Battle.VolleyVictimId;
            _attackEffect = null;
            _effect = "arrow";
            _message = Battle.VolleyVictimId == null ? "СТРЕЛЫ УШЛИ В ЗЕМЛЮ." : "ГРАД СТРЕЛ: 50 УРОНА.";
        }
        else if (Battle.IsFinished) HandleResult(input);
        else if (!HandleMorwen(input))
        {
            if (_interaction.IsPlayerTurn) HandlePlayerTurn(input);
            else UpdateOpponent(elapsedSeconds);
        }
        _previousMouse = mouse;
        _previousKeyboard = keyboard;
    }

    private bool HandleMorwen(BattleInput input)
    {
        if (_campaignBattle is not { HasMorwenAbility: true } campaignBattle) return false;
        if (!_morwenTargeting && (input.Pressed(Keys.M) || input.Clicked(BattleHud.RaiseButton)))
        {
            if (campaignBattle.MorwenAbilityUsed)
                _message = "МОРВЕН УЖЕ ПОДНЯЛА ПАВШИХ В ЭТОМ БОЮ.";
            else if (Battle.ActiveUnit?.Side != BattleSide.Player)
                _message = "ДОЖДИТЕСЬ СВОЕГО ХОДА, ЧТОБЫ ПРИЗВАТЬ ПАВШИХ.";
            else if (campaignBattle.GetMorwenRaiseOptions().Count == 0)
                _message = "В ЖИВЫХ ОТРЯДАХ НЕТ ПАВШИХ, КОТОРЫХ МОЖНО ПОДНЯТЬ.";
            else
            {
                _morwenTargeting = true;
                _healMode = false;
                _message = "ВЫБЕРИТЕ ЖИВОЙ ОТРЯД. ПОДНИМЕТСЯ ЧАСТЬ ЕГО ПОТЕРЬ.";
            }
            return true;
        }
        if (_morwenTargeting)
        {
            if (input.Pressed(Keys.Escape) || input.Clicked(BattleHud.RaiseButton))
            {
                _morwenTargeting = false;
                _message = "ПОДЪЁМ ОТМЕНЁН.";
            }
            else if (input.LeftClick && _hover is { } targetCell)
            {
                var target = Battle.Units.FirstOrDefault(unit => unit.IsAlive && unit.Side == BattleSide.Player &&
                    unit.Position == targetCell);
                if (target is null) _message = "ВЫБЕРИТЕ ОТМЕЧЕННЫЙ ЖИВОЙ ОТРЯД.";
                else
                {
                    var result = campaignBattle.TryUseMorwenAbility(target.UnitTypeId, target.Id);
                    var countWord = result.RaisedCount % 10 == 1 && result.RaisedCount % 100 != 11
                        ? "бойца" : result.RaisedCount % 10 is >= 2 and <= 4 &&
                          result.RaisedCount % 100 is not (>= 12 and <= 14) ? "бойца" : "бойцов";
                    _message = result.Success
                        ? $"Морвен подняла {result.RaisedCount} {countWord}. Они принимают урон первыми и уйдут после боя."
                        : result.Message;
                    if (result.Success) { _morwenFlashSeconds = 0.8f; _effect = "raise"; }
                }
                _morwenTargeting = false;
            }
            return true;
        }
        return false;
    }

    private void HandleResult(BattleInput input)
    {
        if (_returnToMap is not null)
        {
            if (input.Pressed(Keys.Enter) || input.Pressed(Keys.Escape) || input.Clicked(BattleResultPanel.ReturnButton))
            {
                var result = _returnToMap();
                if (!result.Success) _resultError = "НЕ УДАЛОСЬ ПРИМЕНИТЬ ИТОГ. ПОВТОРИТЕ ВОЗВРАТ.";
            }
        }
        else if (input.Pressed(Keys.R) || input.Clicked(BattleResultPanel.RestartButton)) Restart();
        else if (input.Pressed(Keys.Escape) || input.Clicked(BattleResultPanel.ExitButton)) _exit();
    }

    private void HandlePlayerTurn(BattleInput input)
    {
        _opponentDelay = 0.7f;
        if (input.Pressed(Keys.Enter) || input.Clicked(BattleHud.EndTurnButton))
        {
            _interaction.EndPlayerTurn();
            _healMode = false;
            _message = "ХОД ПЕРЕДАН СЛЕДУЮЩЕМУ ОТРЯДУ.";
            _highlights.Refresh(_interaction);
        }
        else if ((input.Pressed(Keys.A) || input.Clicked(BattleHud.AbilityButton)) && Battle.ActiveUnit is { Ability: UnitAbility.SacrificePulse } pulse)
        {
            if (_interaction.TryAttackArea())
            {
                BeginAreaAttackAnimation(pulse);
                _message = "НАХЦЕРЕР: УДАРНАЯ ВОЛНА ПО ВСЕМ ВРАГАМ В РАДИУСЕ 4.";
            }
            else _message = "В РАДИУСЕ УДАРНОЙ ВОЛНЫ НЕТ ВРАГОВ ИЛИ АТАКА УЖЕ ИСПОЛЬЗОВАНА.";
            _highlights.Refresh(_interaction);
        }
        else if (input.Pressed(Keys.H) && Battle.ActiveUnit is { Ability: UnitAbility.HealAlly } ||
                 input.Clicked(BattleHud.AbilityButton))
        {
            if (Battle.ActiveUnit is { Ability: UnitAbility.HealAlly } active && !Battle.HasAttacked(active.Id))
            {
                _healMode = !_healMode;
                _message = _healMode ? "ЛЕЧЕНИЕ: ЛКМ ПО РАНЕНОМУ СОЮЗНИКУ. +10 ОЗ ДО НАЧАЛЬНОГО МАКСИМУМА."
                    : "ЛЕЧЕНИЕ ОТМЕНЕНО.";
            }
        }
        else if (input.LeftClick && _hover is { } coordinate)
            SelectCell(coordinate);
    }

    private void UpdateOpponent(float elapsedSeconds)
    {
        _opponentDelay -= Math.Clamp(elapsedSeconds, 0f, 0.1f);
        if (_opponentDelay > 0) return;
        var actor = Battle.ActiveUnit;
        var action = _interaction.StepOpponent();
        _opponentDelay = 0.7f;
        if (actor is not null && action?.Type == BattleActionType.Attack && Find(action.TargetId) is { } enemyTarget)
        {
            if (actor.Ability == UnitAbility.SacrificePulse) BeginAreaAttackAnimation(actor);
            else BeginAttackAnimation(actor, enemyTarget, conversion: enemyTarget.Side == actor.Side);
        }
        if (actor is not null && action?.Type == BattleActionType.Heal && Find(action.TargetId) is { } healed)
            BeginAttackAnimation(actor, healed, healing: true);
        if (actor is not null && action is not null)
            _message = action.Type switch
            {
                BattleActionType.Attack => actor.Ability == UnitAbility.SacrificePulse
                    ? Name(actor) + ": УДАРНАЯ ВОЛНА ПО ПЛОЩАДИ."
                    : Name(actor) + ": АТАКА ПО " + Name(Find(action.TargetId)!),
                BattleActionType.Heal => Name(actor) + ": ЛЕЧЕНИЕ " + Name(Find(action.TargetId)!),
                BattleActionType.Move => Name(actor) + ": ПЕРЕМЕЩЕНИЕ.",
                _ => Name(actor) + ": ХОД ЗАВЕРШЁН."
            };
        _highlights.Refresh(_interaction);
    }

    private void SelectCell(HexCoord coordinate)
    {
        var active = Battle.ActiveUnit!;
        var target = Battle.Units.FirstOrDefault(unit => unit.IsAlive && unit.Position == coordinate);
        if (_healMode)
        {
            var before = target?.RemainingHitPoints ?? 0;
            if (target is not null && _interaction.TryHeal(target.Id))
            {
                BeginAttackAnimation(active, target, healing: true);
                _message = $"{Name(target)}: ВОССТАНОВЛЕНО {target.RemainingHitPoints - before} ОЗ.";
                _healMode = false;
            }
            else _message = "НУЖЕН ЖИВОЙ РАНЕНЫЙ СОЮЗНИК. СЕБЯ ЛЕЧИТЬ НЕЛЬЗЯ.";
        }
        else if (target is not null && target.Side != active.Side)
        {
            if (active.Ability == UnitAbility.SacrificePulse)
            {
                _message = "НАХЦЕРЕР БЬЁТ ПО ПЛОЩАДИ. НАЖМИТЕ A: УДАРНАЯ ВОЛНА БЕЗ ВЫБОРА ЦЕЛИ.";
                return;
            }
            var before = target.RemainingHitPoints;
            if (_interaction.TryAttack(target.Id))
            {
                BeginAttackAnimation(active, target, conversion: target.Side == active.Side);
                _message = $"{Name(active)}: УРОН {before - target.RemainingHitPoints}. " +
                    (target.Side == active.Side ? "ВРАГ НА НАШЕЙ СТОРОНЕ ДО КОНЦА БОЯ!" : $"В ЦЕЛИ ОСТАЛОСЬ {target.Count}.");
            }
            else _message = Battle.HasAttacked(active.Id) ? "ДЕЙСТВИЕ УЖЕ ИСПОЛЬЗОВАНО. ENTER: КОНЕЦ ХОДА."
                : "ЦЕЛЬ ВНЕ ДАЛЬНОСТИ ИЛИ ЛИНИЯ ВИДИМОСТИ ПЕРЕКРЫТА.";
        }
        else if (_interaction.SelectDestination(coordinate))
            _message = Name(active) + ": ПЕРЕМЕЩЕНИЕ ЗАВЕРШЕНО. МОЖНО АТАКОВАТЬ ИЛИ ПЕРЕДАТЬ ХОД.";
        else
            _message = Battle.ActiveRoots.Contains(active.Position) && Battle.HasMoved(active.Id)
                    ? "КОРНИ НЕ ДАЮТ ДВИГАТЬСЯ. МОЖНО АТАКОВАТЬ."
                    : Battle.HasMoved(active.Id) ? "ПЕРЕМЕЩЕНИЕ УЖЕ ИСПОЛЬЗОВАНО." :
                !_interaction.SelectedPath.IsReachable ? "ПУТЬ ПЕРЕКРЫТ ИЛИ КЛЕТКА ЗАНЯТА." :
                _interaction.SelectedPath.Cost > active.Movement ? "СЛИШКОМ ДАЛЕКО ДЛЯ ОДНОГО ХОДА." :
                $"ПУТЬ: {_interaction.SelectedPath.Cost} ИЗ {active.Movement}. ПОВТОРИТЕ ЛКМ ДЛЯ ХОДА.";
        _highlights.Refresh(_interaction);
    }


    private void BeginAttackAnimation(BattleUnit actor, BattleUnit target, bool healing = false,
        bool conversion = false)
    {
        _effect = healing ? "heal" : conversion ? "spell" :
            BattleRules.IsRangedAttack(actor, target.Position)
                ? (actor.UnitTypeId == "human.longbow" ? "arrow" : "spell") : "blade";
        _actionUnitId = actor.Id;
        _actionTargetId = target.Id;
        _actionSecondary = BattleAnimationSelector.UsesSecondaryClip(actor, target, healing, conversion);
        _actionSeconds = AttackAnimationTiming.Duration;
        _attackEffect = new BattleAttackEffect(actor, target,
            _field.Layout.Center(Battle.Map.GetTile(actor.Position)!),
            _field.Layout.Center(Battle.Map.GetTile(target.Position)!), healing);
    }

    private void BeginAreaAttackAnimation(BattleUnit actor)
    {
        _actionUnitId = actor.Id;
        _actionTargetId = null;
        _effect = "spell";
        _actionSecondary = false;
        _actionSeconds = AttackAnimationTiming.Duration;
        _attackEffect = new BattleAttackEffect(actor,
            _field.Layout.Center(Battle.Map.GetTile(actor.Position)!));
    }

    public void Draw()
    {
        _field.DrawTerrain(_showGrid, _nightBlend, _commanderSeconds);
        DrawTacticalOverlay();
        bool Visible(BattleUnit unit) => unit.IsAlive || _actionSeconds > 0f && unit.Id == _actionTargetId;
        _field.DrawProps(_nightBlend, p => Battle.Units.Any(u => u.Position == p && Visible(u)));
        _commanders.DrawLiaraRoots(Battle);
        _commanders.DrawBattleCommanders(_commanderSeconds, _morwenFlashSeconds);
        _commanders.DrawMorwenTargetPreview(Battle, _morwenTargeting);
        foreach (var unit in Battle.Units.Where(Visible)
                     .OrderBy(unit => unit.Position.R).ThenBy(unit => unit.Position.Q))
            DrawUnit(unit);
        _attackEffect?.Draw(_canvas);
        _commanders.DrawVolley(Battle, _commanderSeconds, _volleySeconds);
        DrawActionCursor();
        var hovered = _actionSeconds <= 0f && _hover is { } cell
            ? Battle.Units.FirstOrDefault(unit => unit.IsAlive && unit.Position == cell) : null;
        _hud.Draw(Battle, _actionSeconds > 0f ? "ДОЖДИТЕСЬ ЗАВЕРШЕНИЯ ДЕЙСТВИЯ."
            : Battle.IsFinished ? "БОЙ ЗАВЕРШЁН." : DescribeHover(hovered), hovered, _healMode, _showGrid,
            _campaignBattle, _morwenTargeting, actionInProgress: _actionSeconds > 0f, hoveredCell: _hover);

        if (Battle.IsFinished && !VolleyQueued && _actionSeconds <= 0f) _results.Draw(Battle, _campaignBattle, _resultError);
    }

    private void DrawTacticalOverlay()
    {
        if (CanIssueCommands && !_healMode)
        {
            // Moving and attacking are independent allowances: an attack does not consume movement.
            foreach (var coordinate in _highlights.Movement)
            {
                var corners = _field.Layout.Corners(Battle.Map.GetTile(coordinate)!, 5);
                _canvas.Polygon(corners, Green * 0.13f);
                _canvas.Outline(corners, Green * 0.74f, 2);
            }
            if (Battle.ActiveUnit is { } active && !Battle.HasAttacked(active.Id))
            {
                foreach (var coordinate in _highlights.Attack)
                {
                    var tile = Battle.Map.GetTile(coordinate)!;
                    var corners = _field.Layout.Corners(tile, 4);
                    if (!BattleRules.CanAttackTile(active, tile, Battle.Map))
                    {
                        if (_highlights.Movement.Contains(coordinate)) continue;
                        // Within distance, but the shot is blocked: no bright attack fill.
                        var center = _field.Layout.Center(tile);
                        var muted = new Color(143, 118, 77);
                        _canvas.Outline(corners, muted * 0.65f, 1);
                        _canvas.Line(center + new Vector2(-7, -6), center + new Vector2(7, 6), muted, 2);
                        _canvas.Line(center + new Vector2(7, -6), center + new Vector2(-7, 6), muted, 2);
                        continue;
                    }
                    if (active.Ability == UnitAbility.SacrificePulse)
                    {
                        _canvas.Polygon(corners, new Color(116, 61, 142) * 0.2f);
                        _canvas.Outline(corners, new Color(177, 115, 195) * 0.95f, 2);
                    }
                    else
                    {
                        _canvas.Polygon(corners, new Color(218, 150, 45) * 0.23f);
                        _canvas.Outline(corners, new Color(34, 27, 20) * 0.82f, 3);
                        _canvas.Outline(corners, new Color(255, 226, 142) * 0.96f, 1);
                    }
                }
            }
        }
        if (CanIssueCommands && !_healMode)
        {
            var path = _interaction.SelectedPath;
            var possible = Battle.ActiveUnit is { } active && !Battle.HasMoved(active.Id) && path.Cost <= active.Movement;
            for (var i = 1; i < path.Coordinates.Count; i++)
                _canvas.Line(_field.Layout.Center(Battle.Map.GetTile(path.Coordinates[i - 1])!),
                    _field.Layout.Center(Battle.Map.GetTile(path.Coordinates[i])!), possible ? Gold * 0.8f : Red * 0.6f, 2);
        }
        if (Battle.ActiveUnit is { } actor)
        {
            _canvas.Outline(_field.Layout.Corners(Battle.Map.GetTile(actor.Position)!, 6), Gold, 2);
            if (CanIssueCommands && !Battle.HasAttacked(actor.Id) &&
                actor.Ability != UnitAbility.SacrificePulse)
            foreach (var unit in Battle.Units.Where(unit => unit.IsAlive && unit.Id != actor.Id))
            {
                var healable = _healMode && unit.Side == actor.Side && unit.RemainingHitPoints < unit.MaximumHitPointsAtBattleStart;
                if (healable || !_healMode && BattleRules.CanAttack(actor, unit, Battle.Map))
                {
                    var corners = _field.Layout.Corners(Battle.Map.GetTile(unit.Position)!, 5);
                    _canvas.Polygon(corners, healable ? Blue * 0.23f : Red * 0.28f);
                    _canvas.Outline(corners, healable ? Blue : Red, 3);
                }
            }
        }
        if (_actionSeconds <= 0f && _hover is { } hover)
            _canvas.Outline(_field.Layout.Corners(Battle.Map.GetTile(hover)!, 2),
                CursorColor(GetCursorKind(hover)), 3);
    }

    private BattleCellAction GetCursorKind(HexCoord coordinate) => _interaction.GetCellAction(coordinate, _healMode);

    private static Color CursorColor(BattleCellAction kind) => kind switch
    {
        BattleCellAction.Move => Green,
        BattleCellAction.Attack or BattleCellAction.RangedAttack => Red,
        BattleCellAction.Heal => Blue,
        BattleCellAction.InRange => Gold,
        _ => new Color(120, 104, 91)
    };

    private void DrawActionCursor()
    {
        if (_hover is not { } coordinate || !CanIssueCommands) return;
        var kind = GetCursorKind(coordinate);
        var previewPoint = _field.Layout.Center(Battle.Map.GetTile(coordinate)!);
        var screenshotCursor = _currentMouse.X == 0 && _currentMouse.Y == 0;
        var mouseX = screenshotCursor ? (int)previewPoint.X + 8 : _currentMouse.X;
        var mouseY = screenshotCursor ? (int)previewPoint.Y - 24 : _currentMouse.Y;
        // Keep the action mark at the pointer hotspot. A displaced badge can sit over
        // a neighboring hex and show a different action than the cell the click uses.
        var x = Math.Clamp(mouseX + 2, 4, 1246);
        var y = Math.Clamp(mouseY + 2, 4, 570);
        var color = CursorColor(kind);
        _canvas.Rect(x, y, 26, 25, new Color(39, 32, 23) * 0.9f);
        _canvas.Frame(x, y, 26, 25, color, 2);
        var a = new Vector2(x + 6, y + 6);
        var b = new Vector2(x + 19, y + 18);
        if (kind == BattleCellAction.Move)
        {
            _canvas.Line(new Vector2(x + 6, y + 18), new Vector2(x + 19, y + 7), color, 3);
            _canvas.Line(new Vector2(x + 12, y + 7), new Vector2(x + 19, y + 7), color, 3);
            _canvas.Line(new Vector2(x + 19, y + 7), new Vector2(x + 19, y + 14), color, 3);
        }
        else if (kind == BattleCellAction.Heal)
        {
            _canvas.Rect(x + 11, y + 5, 4, 15, color);
            _canvas.Rect(x + 6, y + 10, 14, 4, color);
        }
        else if (kind == BattleCellAction.RangedAttack)
        {
            _canvas.Line(new Vector2(x + 5, y + 20), new Vector2(x + 20, y + 5), color, 3);
            _canvas.Line(new Vector2(x + 11, y + 5), new Vector2(x + 20, y + 5), color, 2);
            _canvas.Line(new Vector2(x + 20, y + 5), new Vector2(x + 20, y + 14), color, 2);
            _canvas.Line(new Vector2(x + 5, y + 13), new Vector2(x + 12, y + 20), Gold, 2);
        }
        else if (kind == BattleCellAction.Attack)
        {
            _canvas.Line(new Vector2(x + 5, y + 20), new Vector2(x + 20, y + 5), color, 3);
            _canvas.Line(new Vector2(x + 6, y + 12), new Vector2(x + 13, y + 19), Gold, 2);
            _canvas.Rect(x + 3, y + 18, 5, 4, Gold);
        }
        else if (kind == BattleCellAction.InRange)
        {
            _canvas.Frame(x + 8, y + 7, 10, 10, color, 2);
            _canvas.Line(new Vector2(x + 13, y + 4), new Vector2(x + 13, y + 20), color, 1);
            _canvas.Line(new Vector2(x + 5, y + 12), new Vector2(x + 21, y + 12), color, 1);
        }
        else
        {
            _canvas.Line(a, b, color, 2);
            _canvas.Line(new Vector2(x + 19, y + 6), new Vector2(x + 6, y + 18), color, 2);
        }
    }

    private void DrawConditions(BattleUnit unit, int x, int y)
    {
        if (unit.BurnTurns > 0)
        {
            for (int i = 0; i < 7; i++)
            {
                var phase = _commanderSeconds * 8 + i * 2.4f;
                int px = x - 21 + i * 7, py = y + 11 - Math.Abs(i - 3);
                int h = 16 + (int)(6 * MathF.Sin(phase));
                int lean = (int)(4 * MathF.Cos(phase));
                for (int k = 0; k < h; k += 2)
                {
                    int r = 1 + (h - k) * 5 / h;
                    int cx = px + k * lean / h;
                    _canvas.Rect(cx - r, py - k, r * 2, 2, k < h / 3 ? Color.LightYellow :
                        k < h * 2 / 3 ? Color.Orange : Color.OrangeRed);
                }
                int rise = (int)(_commanderSeconds * 34 + i * 13) % 32;
                _canvas.Rect(px + lean, py - h - rise, 3, 3, Color.Gold * (1 - rise / 32f));
            }
            _canvas.Rect(x - 34, y - 32, 18, 19, new Color(90, 22, 10));
            _font.Draw(unit.BurnTurns.ToString(), x - 31, y - 30, Color.Gold, 2);
        }
        if (!unit.Stunned) return;
        int top = Math.Max(135, y - 80);
        _canvas.Rect(x - 28, top - 12, 56, 20, new Color(50, 25, 68));
        _canvas.Frame(x - 28, top - 12, 56, 20, Color.Gold, 1);
        _font.Draw("СТАН", x - 23, top - 10, Color.Gold, 2);
        for (int i = 0; i < 3; i++)
        {
            float angle = _commanderSeconds * 4 + i * MathHelper.TwoPi / 3;
            int sx = x + (int)(24 * MathF.Cos(angle)), sy = top + 18 + (int)(5 * MathF.Sin(angle));
            _canvas.Rect(sx - 7, sy - 3, 15, 7, Color.Black);
            _canvas.Rect(sx - 3, sy - 7, 7, 15, Color.Black);
            _canvas.Rect(sx - 6, sy - 2, 13, 5, Color.Gold);
            _canvas.Rect(sx - 2, sy - 6, 5, 13, Color.Gold);
            _canvas.Rect(sx - 1, sy - 1, 3, 3, Color.White);
        }
    }

    private void DrawUnit(BattleUnit unit)
    {
        var point = _field.Layout.Center(Battle.Map.GetTile(unit.Position)!);
        var x = (int)point.X;
        var y = (int)point.Y;
        var ring = Enumerable.Range(0, 20).Select(i => new Vector2(x + MathF.Cos(i * MathHelper.TwoPi / 20) * 25,
            y + 16 + MathF.Sin(i * MathHelper.TwoPi / 20) * 7)).ToArray();
        var shadowKey = _catalog.Get(unit.UnitTypeId)!.ArtKey;
        ContactShadow.Draw(_canvas, _assets.GetCroppedDestination(shadowKey,
            BattleUnitSpriteLayout.Bounds(unit.UnitTypeId, new Point(x, y))));
        _canvas.Outline(ring, unit.Side == BattleSide.Player ? Green * 0.8f : Red * 0.8f, 1);
        using (_canvas.PushTint(BattleLighting.ForegroundTint(_nightBlend)))
        {
            var key = _catalog.Get(unit.UnitTypeId)!.ArtKey;
            var bounds = BattleUnitSpriteLayout.Bounds(unit.UnitTypeId, new Point(x, y));
            var actionFrame = _actionSeconds > 0f && _actionUnitId == unit.Id
                ? AttackAnimationTiming.FrameAt(_actionSeconds) : -1;
            var actionKey = BattleAnimationSelector.HumanPoseKey(key, _actionSecondary);
            var humanAction = actionFrame >= 1 && actionFrame <= 5 &&
                unit.UnitTypeId.StartsWith("human.", StringComparison.Ordinal) &&
                _assets.HasAsset(actionKey);
            if (actionFrame >= 0 && unit.UnitTypeId.StartsWith("human.", StringComparison.Ordinal))
            {
                var recoil = actionFrame switch { 0 or 7 => 0, 1 or 6 => 1, 2 or 5 => 2, _ => 3 };
                bounds.Offset(unit.Side == BattleSide.Enemy ? -recoil : recoil, 0);
            }
            // Flora's old action atlas uses smaller cells than the idle art.
            var flora = unit.UnitTypeId.StartsWith("flora.", StringComparison.Ordinal);
            if (flora && actionFrame >= 0)
            {
                var thrust = actionFrame switch { 1 => -2, 2 => -4, 3 => 4, 4 => 10, 5 => 6, 6 => 2, _ => 0 };
                var direction = unit.Side == BattleSide.Enemy ? -1 : 1;
                bounds.Offset(direction * thrust, -Math.Max(0, thrust / 3));
            }
            var animating = actionFrame >= 0 && !flora && !unit.UnitTypeId.StartsWith("human.", StringComparison.Ordinal) &&
                _assets.TryDrawAction(_canvas, "unit." + unit.UnitTypeId + ".actions",
                    _assets.GetCroppedDestination(key, bounds),
                    actionFrame, _actionSecondary,
                    unit.Side == BattleSide.Enemy);
            var drawKey = key;
            if (humanAction) drawKey = actionKey;
            if (humanAction && unit.UnitTypeId == "human.longbow" && actionFrame >= AttackAnimationTiming.ReleaseFrame &&
                _assets.HasAsset(key + ".released"))
                drawKey = key + ".released";
            var drawBounds = humanAction ? BattleUnitSpriteLayout.ActionBounds(unit.UnitTypeId, bounds) : bounds;
            if (!animating && !_assets.TryDrawCropped(_canvas, drawKey, drawBounds, unit.Side == BattleSide.Enemy) &&
                !_assets.TryDraw(_canvas, AssetCatalog.HumanGuard, new Rectangle(x - 24, y - 42, 48, 64)))
                FantasyArt.DrawGuard(_canvas, x, y);
            _field.DrawCover(unit.Position);
        }
        if (!unit.IsAlive) return; // Keep a defeated target visible until the projectile lands.
        var label = BattleUnitSpriteLayout.CountLabel(unit.UnitTypeId, unit.Count);
        DrawConditions(unit, x, y);
        if (unit.MomentumActive || unit.MomentumPending)
            _font.Draw("+3", x - 30, y - 45, Color.LightGreen, 1);
        var badge = BattleUnitSpriteLayout.CountBounds(label, new Point(x, y));
        _canvas.Rect(badge.X, badge.Y, badge.Width, badge.Height, new Color(35, 29, 23));
        _canvas.Frame(badge.X, badge.Y, badge.Width, badge.Height, unit.Side == BattleSide.Player ? Green : Red, 1);
        _font.Draw(label, badge.X + 4, badge.Y + 3, Color.White, 2);
    }

    private HexCoord? HitTestBattle(Point pointer)
    {
        // Commands are locked during action poses. Resting sprites are the selectable shapes.
        // The occupied ground cell wins over a neighboring oversized sprite, so the
        // Asura and Nachzehrer art cannot steal clicks from a nearby stack.
        var groundCell = _field.HitTest(pointer);
        if (groundCell is { } ground && Battle.Units.Any(unit => unit.IsAlive && unit.Position == ground))
            return ground;
        if (_actionSeconds <= 0)
        foreach (var unit in Battle.Units.Where(unit => unit.IsAlive)
                     .OrderByDescending(unit => unit.Position.R).ThenByDescending(unit => unit.Position.Q))
        {
            var center = _field.Layout.Center(Battle.Map.GetTile(unit.Position)!);
            var anchor = new Point((int)center.X, (int)center.Y);
            var bounds = BattleUnitSpriteLayout.Bounds(unit.UnitTypeId, anchor);
            var label = BattleUnitSpriteLayout.CountLabel(unit.UnitTypeId, unit.Count);
            if (BattleUnitSpriteLayout.CountBounds(label, anchor).Contains(pointer)) return unit.Position;
            var key = _catalog.Get(unit.UnitTypeId)!.ArtKey;
            if (_assets.IsCroppedPixelHit(key, bounds, pointer, unit.Side == BattleSide.Enemy))
                return unit.Position;
        }
        return groundCell;
    }

    private HexCoord? ResolveGroundPriority(HexCoord? spriteHit, HexCoord? groundHit)
    {
        var groundOccupied = groundHit is { } ground &&
            Battle.Units.Any(unit => unit.IsAlive && unit.Position == ground);
        return BattleCellClickResolution.Resolve(spriteHit, groundHit, _highlights.Movement, groundOccupied);
    }

    private void CaptureSpriteTarget()
    {
        var target = Battle.Units.First(unit => unit.IsAlive && unit.Position == _hover);
        var center = _field.Layout.Center(Battle.Map.GetTile(target.Position)!);
        var bounds = BattleUnitSpriteLayout.Bounds(target.UnitTypeId, new Point((int)center.X, (int)center.Y));
        var key = _catalog.Get(target.UnitTypeId)!.ArtKey;
        // Pick a genuinely visible pixel over another ground hex: the old input selected that hex.
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        foreach (var x in Enumerable.Range(bounds.Left, bounds.Width).OrderBy(x => Math.Abs(x - bounds.Center.X)))
        {
            var point = new Point(x, y);
            if (_field.HitTest(point) == target.Position ||
                !_assets.IsCroppedPixelHit(key, bounds, point, target.Side == BattleSide.Enemy) ||
                HitTestBattle(point) != target.Position) continue;
            _currentMouse = new MouseState(x, y, 0, ButtonState.Released, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released);
            _hover = HitTestBattle(point);
            _message = "НАВЕДЕНИЕ НА ВЕРХ МОДЕЛИ ВЫБИРАЕТ ЕЁ ОТРЯД, А НЕ СОСЕДНЮЮ КЛЕТКУ.";
            return;
        }
        throw new InvalidOperationException("No visible sprite pixel outside its ground hex in the capture fixture.");
    }

    private string DescribeHover(BattleUnit? unit)
    {
        if (!_interaction.IsPlayerTurn && _message == MovementHint) return "ПРОТИВНИК ВЫБИРАЕТ ДЕЙСТВИЕ.";
        if (Battle.IsFinished || !_interaction.IsPlayerTurn || _morwenTargeting) return _message;
        if (_healMode && Battle.ActiveUnit is { } healer)
        {
            if (unit is null) return "ЛЕЧЕНИЕ: ВЫБЕРИТЕ РАНЕНОГО СОЮЗНИКА.";
            if (unit.Id == healer.Id) return "СЕБЯ ЛЕЧИТЬ НЕЛЬЗЯ.";
            if (unit.Side != healer.Side) return "ВРАЖЕСКИЙ ОТРЯД НЕЛЬЗЯ ЛЕЧИТЬ.";
            return _interaction.GetCellAction(unit.Position, healing: true) == BattleCellAction.Heal
                ? "ЛКМ: ВОССТАНОВИТЬ 10 ОЗ В ПРЕДЕЛАХ НАЧАЛЬНОГО ЗДОРОВЬЯ."
                : "ОТРЯД НЕ НУЖДАЕТСЯ В ЛЕЧЕНИИ ИЛИ ДЕЙСТВИЕ УЖЕ ИСПОЛЬЗОВАНО.";
        }
        if (unit is not null && Battle.ActiveUnit is { } active && unit.Id != active.Id)
        {
            if (unit.Side != active.Side)
            {
                if (active.Ability == UnitAbility.SacrificePulse)
                    return Battle.HasAttacked(active.Id) ? "ДЕЙСТВИЕ УЖЕ ИСПОЛЬЗОВАНО."
                        : active.Position.DistanceTo(unit.Position) <= 4
                        ? "В РАДИУСЕ: НАЖМИТЕ A ДЛЯ УДАРНОЙ ВОЛНЫ ПО ПЛОЩАДИ."
                        : "ВРАГ ВНЕ РАДИУСА УДАРНОЙ ВОЛНЫ (4 КЛЕТКИ).";
                if (Battle.HasAttacked(active.Id)) return "ДЕЙСТВИЕ УЖЕ ИСПОЛЬЗОВАНО.";
                var reason = BattleRules.GetAttackFailureReason(active, unit, Battle.Map);
                if (reason == AttackFailureReason.None)
                {
                    var ranged = BattleRules.IsRangedAttack(active, unit.Position);
                    return (ranged ? "ЛКМ: ВЫСТРЕЛИТЬ. " : "ЛКМ: АТАКОВАТЬ. ") +
                           "УРОН " + Battle.GetPredictedAttackDamage(active, unit);
                }

                return reason switch
                {
                    AttackFailureReason.OutOfRange => $"ВНЕ ДАЛЬНОСТИ: {active.Position.DistanceTo(unit.Position)} КЛЕТОК. " +
                        $"РАДИУС {BattleRules.GetEffectiveRange(active, Battle.Map.GetTile(unit.Position)!)}.",
                    AttackFailureReason.InCover => "ЦЕЛЬ В КУСТАХ. ПОДОЙДИТЕ ВПЛОТНУЮ.",
                    AttackFailureReason.BlockedLineOfSight => "ВЫСТРЕЛ ПЕРЕКРЫТ: МЕЖДУ ОТРЯДАМИ ПРЕПЯТСТВИЕ ИЛИ ВЫСОТА.",
                    AttackFailureReason.FriendlyTarget => "НЕЛЬЗЯ АТАКОВАТЬ СОЮЗНИКА.",
                    _ => "ЦЕЛЬ НЕ МОЖЕТ БЫТЬ АТАКОВАНА."
                };
            }
        }
        if (_hover is { } coordinate && Battle.ActiveUnit is { } actor)
        {
            var tile = Battle.Map.GetTile(coordinate)!;
            var ranged = BattleRules.IsRangedAttack(actor, coordinate);
            if (ranged && !Battle.HasAttacked(actor.Id) &&
                BattleRules.IsRangedShotBlocked(actor, tile, Battle.Map))
                return "ДАЛЬНОСТЬ ДОСТАТОЧНА, НО ЛИНИЯ ВЫСТРЕЛА ПЕРЕКРЫТА.";
            var height = tile.Height;
            var delta = height - actor.Height;
            if (delta != 0 && unit is null)
            {
                var enemies = Battle.GetEnemies(actor.Side).Select(target => target.Height);
                var preview = ElevationChangePreview.Between(actor.Height, height, enemies);
                return $"ВЫСОТА {height} ({delta:+0;-0}). " + (!ranged ? "БОНУС ДАЛЬНОСТИ ТОЛЬКО У СТРЕЛКОВ." :
                    $"+2 ДАЛЬНОСТИ: ПОТЕРЯ У {preview.LostRangeBonusTargetCount}, ПОЛУЧЕНИЕ У {preview.GainedRangeBonusTargetCount} ЦЕЛЕЙ.");
            }
        }
        return _message;
    }

    private BattleUnit? Find(string? id) => Battle.Units.FirstOrDefault(unit => unit.Id == id);
    private string Name(BattleUnit unit) => _catalog.Get(unit.UnitTypeId)?.Name ?? unit.UnitTypeId;
}
