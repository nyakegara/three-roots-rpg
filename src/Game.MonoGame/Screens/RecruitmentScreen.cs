using Game.Core.Characters;
using Game.Core.Combat;
using Game.Core.Content;
using Game.Core.Economy;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

/// <summary>Selection and purchases at a local or remote recruitment site.</summary>
internal sealed partial class RecruitmentScreen : IGameScreen
{
    private readonly PixelCanvas _canvas;
    private readonly PixelFont _font;
    private readonly AssetCatalog _assets;
    private readonly Hero _hero;
    private readonly RecruitmentSite _site;
    private readonly UnitCatalog _units;
    private readonly EconomyRules _economy = new();
    private readonly Action _close;
    private readonly Action _onChange;
    private readonly string _siteName;
    private bool _dragging;
    internal Action? NextSite { get; init; }
    internal string? DeliveryLabel { get; init; }
    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private int _selectedOffer;
    internal string? SelectedUnit => _selectedOffer >= 0 && _selectedOffer < _site.Offers.Count
        ? _site.Offers[_selectedOffer].UnitTypeId : null;
    private int _quantity = 1;
    private string _message = "";

    public RecruitmentScreen(PixelCanvas canvas, Hero hero, RecruitmentSite site,
        UnitCatalog units, AssetCatalog assets, string siteName, Action close, Action? onChange = null,
        MouseState initialMouse = default, KeyboardState initialKeyboard = default)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentException.ThrowIfNullOrWhiteSpace(siteName);
        ArgumentNullException.ThrowIfNull(close);
        _canvas = canvas;
        _font = new PixelFont(canvas);
        _assets = assets;
        _hero = hero;
        _site = site;
        _units = units;
        _siteName = siteName;
        _close = close;
        _onChange = onChange ?? (() => { });
        _previousMouse = initialMouse;
        _previousKeyboard = initialKeyboard;
        _selectedOffer = site.Offers.Count == 0 ? -1 : 0;
        SelectOffer(_selectedOffer);
    }

    public void Update(MouseState mouse, KeyboardState keyboard, float elapsedSeconds)
    {
        bool Key(Keys key) => Pressed(keyboard, _previousKeyboard, key);
        var clicked = mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Released;
        bool Hit(Rectangle bounds) => clicked && bounds.Contains(mouse.Position);
        if (Key(Keys.Escape) || Key(Keys.Back) || Hit(RecruitmentLayout.Back))
            _close();
        else if (NextSite is not null && (Key(Keys.Tab) || Hit(RecruitmentLayout.Delivery)))
            NextSite();
        else if (_selectedOffer >= 0)
        {
            if (Key(Keys.Up)) SelectOffer(_selectedOffer - 1);
            if (Key(Keys.Down)) SelectOffer(_selectedOffer + 1);
            for (int i = 0; i < _site.Offers.Count; i++)
                if (Hit(RecruitmentLayout.Offer(i))) SelectOffer(i);

            if (Hit(RecruitmentLayout.Slider)) _dragging = true;
            if (mouse.LeftButton == ButtonState.Released) _dragging = false;
            if (_dragging) SetQuantity(RecruitmentLayout.QuantityAt(mouse.X, Limit()));
            else if (Key(Keys.End) || Hit(RecruitmentLayout.Maximum)) SetQuantity(Limit());
            else if (Key(Keys.Enter) || Hit(RecruitmentLayout.Purchase)) Buy();
            else
            {
                int delta = clicked ? RecruitmentLayout.QuantityDeltaAt(mouse.X, mouse.Y) : 0;
                if (Key(Keys.Left)) delta = -1;
                if (Key(Keys.Right)) delta = 1;
                if (delta != 0) SetQuantity(_quantity + delta);
            }
        }
        _previousMouse = mouse;
        _previousKeyboard = keyboard;
    }

    private void SetQuantity(int value)
    {
        int limit = Limit();
        _quantity = limit == 0 ? 0 : Math.Clamp(value, 1, limit);
        _message = "";
    }

    internal void CapturePurchasePreview()
    {
        if (_site.Offers.Count == 0) return;
        if (Environment.GetEnvironmentVariable("THREEROOTS_HIRE") == "preview")
        {
            SelectOffer(_site.Offers.Count - 1);
            SetQuantity(3);
        }
        else
        {
            _economy.TryRecruit(_hero, _site, _site.Offers[0].UnitTypeId, 1);
            SelectOffer(0);
        }
    }

    private void SelectOffer(int index)
    {
        if (_site.Offers.Count == 0) return;
        _selectedOffer = Math.Clamp(index, 0, _site.Offers.Count - 1);
        _quantity = Math.Min(1, Limit());
        _message = "";
    }

    private int Limit()
    {
        var offer = _site.Offers[_selectedOffer];
        if (_hero.Army.Formation.Full &&
            !_hero.Army.Stacks.Any(stack => stack.UnitTypeId == offer.UnitTypeId)) return 0;
        return _economy.GetAdjustedUnitCost(_hero, _site, offer) is int price
            ? Math.Min(offer.RemainingStock, _hero.Gold / price) : 0;
    }

    private void Buy()
    {
        if (_selectedOffer < 0 || _selectedOffer >= _site.Offers.Count) return;
        var offer = _site.Offers[_selectedOffer];
        if (_quantity <= 0)
        {
            _message = offer.RemainingStock == 0 ? "ЭТО ПРЕДЛОЖЕНИЕ ЗАКОНЧИЛОСЬ" :
                _hero.Gold < _economy.GetAdjustedUnitCost(_hero, _site, offer)
                    ? "НЕ ХВАТАЕТ ЗОЛОТА" : "В АРМИИ НЕТ МЕСТА";
            return;
        }
        var result = _economy.TryRecruit(_hero, _site, offer.UnitTypeId, _quantity);
        _message = result.Success
            ? $"НАБРАНО: {_units.Get(offer.UnitTypeId)?.Name ?? offer.UnitTypeId} X {_quantity}"
            : result.Message.ToUpperInvariant();
        if (result.Success)
        {
            _quantity = Math.Min(1, Limit());
            _onChange();
        }
    }

    private static bool Pressed(KeyboardState current, KeyboardState previous, Keys key) =>
        current.IsKeyDown(key) && !previous.IsKeyDown(key);

}
