using Microsoft.Xna.Framework.Audio;

namespace Game.MonoGame;

/// <summary>One looping score across screens. Fade the old voice only after its replacement starts.</summary>
internal sealed class GameAudio : IDisposable
{
    private readonly Dictionary<string, SoundEffect> _sounds = new();
    private SoundEffectInstance? _current, _previous;
    private string? _track;
    private bool _disabled;
    private float _fade;

    private SoundEffect Load(string key)
    {
        if (_sounds.TryGetValue(key, out var sound)) return sound;
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "audio", key + ".wav"));
        return _sounds[key] = SoundEffect.FromStream(file);
    }

    public void Update(string track, string? effect, float elapsed, AudioSettings settings)
    {
        if (_disabled) return;
        try
        {
            SoundEffect.MasterVolume = settings.Gain;
            var volume = settings.Music / 100f;
            if (_track != track || _current?.State == SoundState.Stopped)
            {
                var next = Load(track).CreateInstance();
                next.IsLooped = true;
                _fade = _current is null ? 1f : .08f;
                next.Volume = volume * _fade;
                next.Play();
                _previous?.Dispose();
                _previous = _current;
                _current = next;
                _track = track;
            }
            _fade = Math.Min(1f, _fade + elapsed);
            if (_current is not null) _current.Volume = volume * _fade;
            if (_previous is not null)
            {
                _previous.Volume = volume * (1f - _fade);
                if (_previous.Volume == 0)
                {
                    _previous.Dispose();
                    _previous = null;
                }
            }
            if (effect is not null) Load(effect).Play(settings.Effects / 100f, 0, 0);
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
