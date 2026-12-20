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

    public void ClearDestination() => Destination = null;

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

    public void Hover(AdventureTravel travel, MapPosition? position)
    {
        HoverPosition = position;
        HoverPoint = position is { } hover
            ? points.NearestVisiblePoint(travel, hover, 16, hitSprites: true) : null;
    }

    public void SelectDestination(AdventureTravel travel, MapPosition target)
    {
        Destination = HoverPoint;
        if (Destination is null) travel.Select(target);
        else travel.SelectApproach(target);
    }
}
