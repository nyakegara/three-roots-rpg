using Game.Core.Combat.Generation;
using Microsoft.Xna.Framework;
using static Game.Core.Combat.Generation.BattlefieldTerrain;

namespace Game.MonoGame.Rendering;

/// <summary>One horizon and ground palette per tactical landscape. Heights come from the battle map.</summary>
internal sealed class BattleLandscape(BattlefieldTerrain terrain)
{
    private readonly record struct Palette(Color Floor, Color Rim, Color Earth);

    private readonly Palette _colors = terrain switch
    {
        Crypt => new(new(75, 69, 84), new(185, 164, 151), new(27, 24, 35)),
        Cemetery => new(new(102, 91, 73), new(207, 183, 142), new(51, 37, 46)),
        Grove => new(new(82, 102, 69), new(196, 209, 120), new(58, 38, 45)),
        Flood or Bank => new(new(79, 91, 96), new(178, 191, 181), new(47, 42, 44)),
        Citadel or Dam => new(new(112, 102, 87), new(202, 183, 144), new(53, 42, 38)),
        Coast => new(new(179, 147, 98), new(246, 212, 151), new(86, 62, 53)),
        Mountain or Ridge => new(new(106, 104, 89), new(197, 197, 152), new(52, 45, 50)),
        Ash => new(new(99, 73, 55), new(194, 143, 92), new(42, 32, 34)),
        Pasture => new(new(136, 137, 65), new(222, 209, 111), new(78, 51, 33)),
        _ => new(new(86, 108, 48), new(192, 203, 96), new(76, 48, 33))
    };

    public Color Earth => _colors.Earth;
    public Color Rim => _colors.Rim;
    public Color Ground => _colors.Floor;
    public bool Masonry => terrain is Crypt or Citadel or Dam;

    private readonly string _key = "battlefield." + (terrain switch
    {
        Mountain => Ridge, Bank => Flood, Dam => Citadel, _ => terrain
    }).ToString().ToLowerInvariant();

    public void Draw(PixelCanvas canvas, AssetCatalog assets, float night, float time)
    {
        if (terrain == Forest || !assets.HasAsset(_key))
            BattlefieldBackdrop.Draw(canvas, assets, night);
        else
            using (canvas.PushTint(BattleLighting.AmbientTint(night)))
                assets.TryDraw(canvas, _key, new Rectangle(0, 0, 1280, 610));
        DrawWeather(canvas, time, night);
    }

    private void DrawWeather(PixelCanvas canvas, float time, float night)
    {
        if (terrain is Mountain or Ridge or Coast) return;
        var rain = terrain is Flood or Bank;
        var spark = terrain is Crypt or Citadel or Ash;
        var color = rain ? new Color(179, 210, 232) : spark ? new Color(255, 171, 82)
            : terrain is Grove or Cemetery ? new Color(255, 209, 224) : new Color(240, 233, 124);
        for (int i = 0; i < (rain ? 96 : 38); i++)
        {
            var y = (i * 193 + time * (rain ? 192 : 9 + i % 16)) % 536;
            var x = (int)((i * 373 + 100 + (rain ? -y / 6 : MathF.Sin(time + i) * 14)) % 1280);
            if (rain) canvas.Line(new(x, y), new(x - 2, y + 10), color * .28f, 1);
            else
            {
                var floated = spark || night > .5f && terrain == Forest;
                var top = (int)(floated ? 537 - y : y);
                var light = .44f + .3f * MathF.Sin(time * 2 + i);
                canvas.Rect(x, top, floated ? 2 : 4, 2, color * light);
                if (floated) canvas.Rect(x - 2, top - 2, 6, 6, color * (light * .18f));
            }
        }
    }
}
