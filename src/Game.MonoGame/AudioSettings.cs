using System.Text.Json;

namespace Game.MonoGame;

internal sealed record AudioSettings(int Master = 100, int Music = 39, int Effects = 58, bool Muted = false)
{
    internal float Gain => Muted ? 0f : Master / 100f;

    internal static AudioSettings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<AudioSettings>(File.ReadAllText(path)) is { } value)
                return new AudioSettings(Math.Clamp(value.Master, 0, 100), Math.Clamp(value.Music, 0, 100),
                    Math.Clamp(value.Effects, 0, 100), value.Muted);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning(ex.Message);
        }
        return new();
    }

    internal bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(ex.Message);
            return false;
        }
    }
}
