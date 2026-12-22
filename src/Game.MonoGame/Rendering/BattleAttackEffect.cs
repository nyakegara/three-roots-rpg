using Game.Core.Combat;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

/// <summary>Short pixel-art feedback for an attack already resolved by the battle rules.</summary>
internal sealed class BattleAttackEffect
{
    private const float Windup = AttackAnimationTiming.ReleaseSeconds;
    private const float Flight = 0.42f;
    private const float Duration = AttackAnimationTiming.Duration;
    private readonly Vector2 _from;
    private readonly Vector2 _to;
    private readonly Kind _kind;
    private float _elapsed;

    public bool IsFinished => _elapsed >= Duration;

    public BattleAttackEffect(BattleUnit attacker, BattleUnit target, Vector2 from, Vector2 to,
        bool healing = false)
    {
        _from = from + new Vector2(0, -20);
        _to = to + new Vector2(0, -20);
        var attackMode = BattleRules.GetEffectiveAttackMode(attacker, target.Position);
        _kind = healing ? Kind.HealingLeaf :
            attacker.Ability == UnitAbility.SacrificePulse ? Kind.RadialPulse :
            attackMode == AttackMode.HolyFire && attacker.Ability == UnitAbility.RadiantModes
            ? Kind.HolyFire
            : attacker.UnitTypeId switch
            {
                "undead.silat" => Kind.Bone,
                "human.longbow" => Kind.Arrow,
                "flora.sprout" => Kind.Vine,
                "flora.ember-bloom" => Kind.Ember,
                "flora.root-warden" => Kind.Spore,
                _ => attacker.IsRanged ? Kind.Arrow : Kind.Melee
            };
    }

    public BattleAttackEffect(BattleUnit attacker, Vector2 from)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        if (attacker.Ability != UnitAbility.SacrificePulse)
            throw new ArgumentException("Only the sacrifice pulse has a targetless area effect.", nameof(attacker));
        _from = from + new Vector2(0, -20);
        _to = _from;
        _kind = Kind.RadialPulse;
    }

    public void Advance(float seconds) => _elapsed = Math.Min(Duration, _elapsed + Math.Clamp(seconds, 0f, 0.1f));

    public void Draw(PixelCanvas canvas)
    {
        if (_elapsed < Windup || IsFinished) return;
        var travel = Math.Clamp((_elapsed - Windup) / Flight, 0f, 1f);
        if (_kind == Kind.RadialPulse) DrawPulse(canvas, travel);
        else if (_kind == Kind.Melee) DrawMelee(canvas);
        else if (travel < 1f) DrawProjectile(canvas, travel);
        else DrawImpact(canvas);
    }

    private void DrawPulse(PixelCanvas canvas, float travel)
    {
        var center = _from;
        for (var ring = 0; ring < 3; ring++)
        {
            var phase = Math.Clamp(travel * 1.24f - ring * 0.13f, 0f, 1f);
            // Four axial cells are roughly 4 * 86 px across the hex layout.
            var pulseRadius = 12f + phase * 344f;
            var tint = (ring == 1 ? new Color(92, 29, 68) : new Color(234, 91, 107)) *
                ((1f - phase) * (ring == 2 ? 0.6f : 0.95f));
            for (var i = 0; i < 16; i++)
            {
                var angle = i * MathHelper.TwoPi / 16;
                var next = (i + 1) * MathHelper.TwoPi / 16;
                canvas.Line(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * pulseRadius,
                    center + new Vector2(MathF.Cos(next), MathF.Sin(next)) * pulseRadius, tint, ring == 0 ? 3 : 2);
            }
        }
        canvas.Rect((int)center.X - 5, (int)center.Y - 5, 10, 10,
            new Color(205, 159, 222) * (1f - travel));
    }

    private void DrawMelee(PixelCanvas canvas)
    {
        // Contact feedback stays on the victim: no weapon-shaped object in flight.
        var contact = (_elapsed - Windup) / 0.24f;
        if (contact >= 1f) return;
        var center = GetMeleeSlashCenter(_from, _to);
        var contactFade = 1f - contact;
        var contactRadius = 5f + contact * 10f;
        for (var index = 0; index < 4; index++)
        {
            var angle = MathHelper.PiOver4 + index * MathHelper.PiOver2;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            canvas.Line(center + direction * (contactRadius * 0.45f), center + direction * contactRadius,
                new Color(245, 225, 174) * contactFade, 3);
        }
        canvas.Rect((int)center.X - 2, (int)center.Y - 2, 5, 5,
            new Color(255, 245, 207) * contactFade);
    }

    private void DrawProjectile(PixelCanvas canvas, float travel)
    {
        var point = Vector2.Lerp(_from, _to, travel);
        var direction = Vector2.Normalize(_to - _from);
        if (!float.IsFinite(direction.X)) direction = Vector2.UnitX;
        var across = new Vector2(-direction.Y, direction.X);
        var tail = point - direction * 28;
        var farTail = point - direction * 42;
        using (canvas.PushTint(Color.White))
        {
            switch (_kind)
            {
                case Kind.Bone:
                    canvas.Line(farTail, point, new Color(32, 117, 129), 5);
                    canvas.Line(tail, point, new Color(151, 247, 215), 2);
                    canvas.Polygon([point + direction * 10, point - direction * 9 + across * 6,
                        point - direction * 4, point - direction * 9 - across * 6], new Color(239, 228, 185));
                    break;
                case Kind.Arrow:
                    canvas.Line(tail, tail + direction * 9 + across * 5, new Color(177, 52, 40), 4);
                    canvas.Line(tail, point - direction * 6, new Color(41, 33, 24), 5);
                    canvas.Line(tail, point - direction * 6, new Color(179, 138, 82), 2);
                    canvas.Polygon([point + direction * 5, point - direction * 8 + across * 5,
                        point - direction * 8 - across * 5], new Color(54, 54, 47));
                    canvas.Polygon([point + direction * 3, point - direction * 6 + across * 3,
                        point - direction * 6 - across * 3], new Color(210, 205, 169));
                    canvas.Line(tail, tail - direction * 7 + across * 7, new Color(220, 204, 158), 2);
                    canvas.Line(tail, tail - direction * 7 - across * 7, new Color(220, 204, 158), 2);
                    break;
                case Kind.Vine:
                    canvas.Polygon([point + direction * 11, point + across * 7, tail, point - across * 7],
                        new Color(76, 146, 49));
                    canvas.Line(tail, point, new Color(31, 61, 30), 6);
                    canvas.Line(tail, point, new Color(126, 174, 78), 3);
                    canvas.Rect((int)point.X - 4, (int)point.Y - 4, 8, 8, new Color(155, 203, 99));
                    canvas.Rect((int)farTail.X - 2, (int)farTail.Y - 2, 5, 5, new Color(91, 139, 65));
                    break;
                case Kind.HealingLeaf:
                    canvas.Rect((int)point.X - 5, (int)point.Y - 3, 10, 6, new Color(41, 88, 43));
                    canvas.Rect((int)point.X - 3, (int)point.Y - 5, 7, 9, new Color(163, 202, 102));
                    canvas.Line(tail, point, new Color(113, 165, 87), 2);
                    break;
                case Kind.Ember:
                    for (int i = 1; i <= 5; i++)
                    {
                        var spark = point - direction * (7 * i) + across * (6 * MathF.Sin(travel * 20 + i * 2));
                        canvas.Rect((int)spark.X, (int)spark.Y, 7 - i, 7 - i, new Color(255, 156, 39));
                    }
                    canvas.Rect((int)farTail.X - 2, (int)farTail.Y - 2, 5, 5, new Color(156, 65, 34));
                    canvas.Rect((int)tail.X - 3, (int)tail.Y - 3, 7, 7, new Color(202, 83, 37));
                    canvas.Polygon([point + direction * 10, point + across * 7,
                        point - direction * 11 + across * 5, point - direction * 6,
                        point - direction * 11 - across * 5, point - across * 7], new Color(92, 41, 25));
                    canvas.Polygon([point + direction * 8, point + across * 5,
                        point - direction * 8 + across * 3, point - direction * 4,
                        point - direction * 8 - across * 3, point - across * 5], new Color(227, 103, 43));
                    canvas.Line(point - direction * 5, point + direction * 5, new Color(250, 200, 88), 4);
                    break;
                case Kind.Spore:
                    for (int i = 0; i < 3; i++)
                    {
                        var dust = point - direction * (8 + 6 * i) + across * (10 * MathF.Cos(travel * 14 + i * 2));
                        canvas.Rect((int)dust.X, (int)dust.Y, 5, 5, new Color(211, 159, 247));
                    }
                    canvas.Rect((int)point.X - 6, (int)point.Y - 6, 12, 12, new Color(70, 51, 99));
                    canvas.Rect((int)point.X - 4, (int)point.Y - 4, 8, 8, new Color(183, 151, 194));
                    canvas.Rect((int)tail.X - 2, (int)tail.Y - 2, 5, 5, new Color(130, 105, 158));
                    canvas.Rect((int)farTail.X, (int)farTail.Y, 3, 3, new Color(159, 131, 181));
                    break;
                case Kind.HolyFire:
                    canvas.Line(point - across * 12, point + across * 12, Color.Gold, 3);
                    canvas.Line(tail, point, new Color(153, 104, 47), 5);
                    canvas.Rect((int)point.X - 6, (int)point.Y - 6, 12, 12, new Color(194, 140, 62));
                    canvas.Rect((int)point.X - 4, (int)point.Y - 4, 8, 8, new Color(255, 227, 148));
                    canvas.Rect((int)farTail.X - 2, (int)farTail.Y - 2, 5, 5, new Color(219, 186, 119));
                    break;
            }
        }
    }

    private void DrawImpact(PixelCanvas canvas)
    {
        var impact = Math.Clamp((_elapsed - Windup - Flight) / (Duration - Windup - Flight), 0f, 1f);
        var x = (int)_to.X;
        var y = (int)_to.Y;
        var radius = 8 + (int)(impact * 19);
        var color = _kind switch
        {
            Kind.Vine => new Color(142, 189, 89),
            Kind.HealingLeaf => new Color(173, 211, 114),
            Kind.Ember => new Color(239, 135, 60),
            Kind.Spore => new Color(181, 146, 198),
            Kind.HolyFire => new Color(247, 214, 130),
            Kind.Bone => new Color(104, 239, 223),
            Kind.Arrow => new Color(223, 208, 162),
            _ => new Color(205, 191, 152)
        };
        var fade = 1f - impact;
        canvas.Rect(x - 7, y - 7, 14, 14, color * fade);
        for (var index = 0; index < (_kind == Kind.Arrow ? 5 : 8); index++)
        {
            var angle = index * MathHelper.TwoPi / (_kind == Kind.Arrow ? 5f : 8f);
            var dx = (int)(MathF.Cos(angle) * radius);
            var dy = (int)(MathF.Sin(angle) * radius);
            var size = _kind == Kind.Arrow ? 4 : 6;
            canvas.Line(new Vector2(x + dx / 2, y + dy / 2), new Vector2(x + dx, y + dy), color * fade, size);
        }
        if (_kind is Kind.Ember or Kind.HolyFire)
            canvas.Line(new Vector2(x, y + 2), new Vector2(x, y - radius - 8), color * fade, 3);
        if (_kind == Kind.Spore)
            canvas.Rect(x - radius - 6, y - radius / 2, 4, 4, color * fade);
    }

    internal static Vector2 GetMeleeSlashCenter(Vector2 from, Vector2 to) => to;

    private enum Kind { Melee, Bone, Arrow, Vine, HealingLeaf, Ember, Spore, HolyFire, RadialPulse }
}
