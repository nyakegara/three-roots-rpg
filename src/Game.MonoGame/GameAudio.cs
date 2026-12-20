using Microsoft.Xna.Framework.Audio;

namespace Game.MonoGame;

/// <summary>One looping score across screens. Fade the old voice only after its replacement starts.</summary>
internal sealed class GameAudio : IDisposable
{
    private readonly Dictionary<string, SoundEffect> _sounds = new();
    private SoundEffectInstance? _current, _previous;
    private string? _track;
    private bool _disabled;
    private const float Volume = .39f;

    private SoundEffect Load(string key)
    {
        if (_sounds.TryGetValue(key, out var sound)) return sound;
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "audio", key + ".wav"));
        return _sounds[key] = SoundEffect.FromStream(file);
    }

    public void Update(string track, string? effect, float elapsed)
    {
        if (_disabled) return;
        try
        {
            if (_track != track || _current?.State == SoundState.Stopped)
            {
                var next = Load(track).CreateInstance();
                next.IsLooped = true;
                next.Volume = _current is null ? Volume : .04f;
                next.Play();
                _previous?.Dispose();
                _previous = _current;
                _current = next;
                _track = track;
            }
            if (_current is not null)
                _current.Volume = Math.Min(Volume, _current.Volume + elapsed * .42f);
            if (_previous is not null)
            {
                _previous.Volume = Math.Max(0, _previous.Volume - elapsed * .38f);
                if (_previous.Volume == 0)
                {
                    _previous.Dispose();
                    _previous = null;
                }
            }
            if (effect is not null) Load(effect).Play(.58f, 0, 0);
        }
        catch (Exception ex) when (ex is NoAudioHardwareException or IOException or InvalidOperationException)
        {
            System.Diagnostics.Trace.TraceWarning("Audio unavailable: " + ex.Message);
            _disabled = true;
        }
    }

    public void Dispose()
    {
        _current?.Dispose();
        _previous?.Dispose();
        foreach (var sound in _sounds.Values) sound.Dispose();
        _sounds.Clear();
    }
}
