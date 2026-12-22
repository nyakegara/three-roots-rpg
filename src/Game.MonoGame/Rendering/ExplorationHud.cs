using Game.Core.Characters;
using Game.Core.Content;
using Game.Core.World;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Rendering;

internal sealed class ExplorationHud(PixelCanvas canvas, AssetCatalog assets, UnitCatalog? units = null)
{
    public static readonly Rectangle MapButton = new(1088, 618, 161, 34);
    public static readonly Rectangle JournalButton = new(1088, 662, 161, 34);
    public static Rectangle Slot(int index) => new(412 + index * 77, 628, 71, 77);

    private readonly PixelFont _font = new(canvas);
    private readonly record struct Palette(Color Background, Color Edge, Color Accent);
    private static Palette ForHero(string id) => id switch
    {
        "edric" => new(new(24, 37, 61), new(166, 135, 85), new(159, 202, 241)),
        "morven" => new(new(43, 26, 56), new(162, 124, 92), new(218, 175, 244)),
        _ => new(new(20, 38, 34), new(149, 140, 88), new(157, 211, 165))
    };

    public void DrawPlaque(Hero hero, string name, bool night, int battles)
    {
        var theme = ForHero(hero.Id);
        canvas.Rect(18, 17, 348, 50, theme.Background * .9f);
        canvas.Rect(18, 17, 348, 2, theme.Edge);
        canvas.Rect(18, 65, 348, 2, theme.Background);
        _font.Draw(name, 31, 27, Color.Wheat, 2);
        _font.Draw($"{(night ? "НОЧЬ" : "ДЕНЬ")}   ЗАВЕРШЕНО БОЁВ: {battles}", 31, 49, theme.Accent, 1);
    }

    public void Draw(Hero hero, WorldPointOfInterest? hoveredPoint, string actionText)
    {
        var theme = ForHero(hero.Id);
        canvas.Rect(0, 596, 1280, 124, new Color(22, 18, 18));
        Panel(8, 378);
        Panel(392, 424);
        Panel(822, 450);

        var portrait = new Rectangle(26, 616, 68, 82);
        canvas.Frame(24, 614, 72, 86, theme.Edge, 2);
        if (!assets.TryDraw(canvas, AssetCatalog.PortraitKey(hero.Id), portrait))
            FantasyArt.DrawPortrait(canvas, portrait, true);
        _font.Draw(hero.Name, 109, 618, Color.Wheat, 2);
        _font.Draw($"УРОВЕНЬ {hero.Level}    ОПЫТ {hero.Experience}/{hero.ExperienceToNextLevel}", 109, 646, theme.Accent, 1);
        canvas.Rect(109, 661, 245, 4, theme.Edge * .5f);
        int progress = (int)(245L * hero.Experience / hero.ExperienceToNextLevel);
        if (progress > 0) canvas.Rect(109, 661, progress, 4, theme.Accent);
        _font.Draw($"{hero.Gold} ЗОЛ.", 109, 678, Color.Wheat, hero.Gold > 99999 ? 1 : 2);
        _font.Draw($"РЕП. {hero.Reputation}", 242, 678, Color.Wheat, 2);

        _font.Draw("АРМИЯ     SHIFT + ПЕРЕТАЩИТЬ — РАЗДЕЛИТЬ", 412, 612, theme.Accent, 1);
        for (int i = 0; i < 5; i++)
        {
            var r = Slot(i);
            var stack = hero.Army.Formation.Positions[i];
            canvas.Rect(r.X, r.Y, r.Width, r.Height, Color.Black * .32f);
            canvas.Frame(r.X, r.Y, r.Width, r.Height, stack == null ? theme.Edge * .45f : theme.Edge, 1);
            if (stack == null)
            {
                _font.Draw((i + 1).ToString(), r.Center.X - 3, r.Y + 34, theme.Edge, 1);
                continue;
            }
            if (units?.Get(stack.UnitTypeId) is { } unit)
                assets.TryDrawCropped(canvas, unit.ArtKey, new Rectangle(r.X + 6, r.Y + 3, 59, 49));
            var count = stack.Count.ToString();
            int size = count.Length > 5 ? 1 : 2;
            _font.Draw(count, r.Center.X - count.Length * 3 * size, r.Y + 56, Color.Wheat, size);
        }

        string place = hoveredPoint?.Name.ToUpperInvariant() ?? "ПУТЕШЕСТВИЕ";
        _font.Draw(Clip(place, 39), 842, 622, Color.Wheat, place.Length > 19 ? 1 : 2);
        if (actionText.Length <= 39) _font.Draw(actionText, 842, 650, theme.Accent, 1);
        else
        {
            _font.Draw(actionText[..39], 842, 650, theme.Accent, 1);
            _font.Draw(Clip(actionText[39..], 39), 842, 663, theme.Accent, 1);
        }
        _font.Draw("F1  СПРАВКА     F2  ОБУЧЕНИЕ", 842, 683, Color.Wheat, 1);
        Command(MapButton, "M", "КАРТА");
        Command(JournalButton, "J", "ЗАДАНИЯ");

        void Panel(int x, int width)
        {
            canvas.Rect(x, 600, width, 114, theme.Background);
            canvas.Frame(x, 600, width, 114, theme.Edge, 2);
            canvas.Frame(x + 5, 605, width - 10, 104, theme.Edge * .48f, 1);
        }

        void Command(Rectangle r, string key, string title)
        {
            canvas.Rect(r.X, r.Y, r.Width, r.Height, Color.Black * .17f);
            canvas.Frame(r.X, r.Y, r.Width, r.Height, theme.Edge, 1);
            _font.Draw(key, r.X + 10, r.Y + 9, theme.Accent, 2);
            _font.Draw(title, r.X + 40, r.Y + 9, Color.Wheat, 2);
        }
    }

    private static string Clip(string text, int limit) =>
        text.Length <= limit ? text : text[..(limit - 2)] + "..";
}
