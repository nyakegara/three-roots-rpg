namespace Game.MonoGame.Screens;

internal sealed class MapZoom(string mapId)
{
    private int? _lastWheel;
    private int _remainder;
    public int Percent { get; private set; } = mapId switch
    {
        "flora-01" => 90,
        "human-01" => 80,
        "undead-01" => 85,
        _ => 100
    };

    public bool Update(int wheel, bool enabled)
    {
        // MouseState reports cumulative wheel travel, including scrolling inside dialogs.
        var delta = wheel - (_lastWheel ?? wheel);
        _lastWheel = wheel;
        _remainder = enabled ? _remainder + delta : 0;
        var steps = _remainder / 120;
        _remainder %= 120;
        var next = Math.Clamp(Percent + 5 * steps, 65, 130);
        if (next == Percent) return false;
        Percent = next;
        return true;
    }
}
