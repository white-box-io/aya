using System.Text.Json;

namespace AyaVoice;

// How much each voice account was used this month, in %APPDATA%\Aya\voice-usage.json.
public sealed class VoiceUsage
{
    private record Entry(string Month, long Used);

    private readonly string path;
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries;

    public VoiceUsage(string? path = null)
    {
        this.path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aya", "voice-usage.json");
        entries = Load();
    }

    private static string ThisMonth => DateTime.UtcNow.ToString("yyyy-MM");

    public long Used(string id)
    {
        lock (gate) return entries.TryGetValue(id, out var entry) && entry.Month == ThisMonth ? entry.Used : 0;
    }

    public void Add(string id, long amount) => Set(id, Used(id) + amount);

    public void Set(string id, long used)
    {
        lock (gate)
        {
            entries[id] = new Entry(ThisMonth, used);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(entries));
            File.Move(path + ".new", path, overwrite: true);
        }
    }

    private Dictionary<string, Entry> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
