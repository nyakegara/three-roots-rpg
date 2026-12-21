using Game.Core.Geometry;
using Game.Core.Navigation;
using Game.Core.World;

namespace Game.MonoGame.Screens;

/// <summary>Выбор маршрута, прибытие к объекту и интервал сохранения в пути.</summary>
internal sealed class AdventureTravelInput(AdventureMapPoints points)
{
    public WorldPointOfInterest? Destination { get; private set; }
    private float _seconds;
    public MapPosition? HoverPosition { get; private set; }
    public WorldPointOfInterest? HoverPoint { get; private set; }

    public AdventurePath? HoverRoute { get; private set; }
    private MapPosition? _lastTarget;
    private MapPosition _lastStart;
    private bool _approach;
    private float _cooldown;

    public void ClearDestination()
    {
        Destination = null;
        HoverRoute = null;
        _lastTarget = null;
        _cooldown = 0;
    }

    public bool Advance(AdventureTravel travel, float elapsed, out WorldPointOfInterest? arrivedAt)
    {
        arrivedAt = null;
        if (travel.Advance(Math.Clamp(elapsed, 0, 0.1f)))
        {
            arrivedAt = Destination;
            ClearDestination();
            return true;
        }
        if (!travel.IsMoving) return false;
        _seconds += elapsed;
        if (_seconds < 2) return false;
        _seconds = 0;
        return true;
    }

    public void Hover(AdventureTravel travel, MapPosition? position, float elapsed = 0)
    {
        HoverPosition = position;
        HoverPoint = position is { } hover
            ? points.NearestVisiblePoint(travel, hover, 16, hitSprites: true) : null;
        _cooldown -= elapsed;
        if (position is null || travel.IsMoving)
        {
            HoverRoute = null;
            _lastTarget = null;
            return;
        }

        var approach = HoverPoint is not null;
        var target = HoverPoint is null ? position.Value : points.InteractionPosition(HoverPoint);
        if (_lastTarget == target && _lastStart == travel.Position && _approach == approach) return;
        HoverRoute = null;
        _lastTarget = null;
        if (_cooldown > 0) return;
        _lastStart = travel.Position;
        _lastTarget = target;
        _approach = approach;
        _cooldown = 0.075f;
        HoverRoute = approach && travel.CanInteractWith(target)
            ? null : travel.PreviewRoute(target, approach);
    }

    public void SelectDestination(AdventureTravel travel, MapPosition target)
    {
        Destination = HoverPoint;
        if (Destination is null) travel.Select(target);
        else travel.SelectApproach(target);
    }
}
