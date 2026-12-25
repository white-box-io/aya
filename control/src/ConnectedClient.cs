using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcControl;

// The AI at the other end of one MCP connection, and what the user lets it do.
// Aya's own AI may always control the PC; others follow the switches on the Connect page.
public class ConnectedClient
{
    private readonly bool isAyasOwn;

    public ConnectedClient(bool isAyasOwn)
    {
        this.isAyasOwn = isAyasOwn;
    }

    public string Name { get; private set; } = "unknown";

    public string DisplayName => isAyasOwn ? "Aya" : Name;

    public bool MayControl => isAyasOwn || (AyaSettings.Allows(Name, "control") ?? Name.StartsWith("claude", StringComparison.OrdinalIgnoreCase));

    public bool MayUseMemory => isAyasOwn || (AyaSettings.Allows(Name, "memory") ?? true);

    public void Introduce(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        Name = name.Length > 60 ? name[..60] : name;
        if (!isAyasOwn) RecordVisit();
    }

    // The Connect page lists every AI that has connected at least once.
    private void RecordVisit()
    {
        var path = Path.Combine(AyaSettings.Folder, "clients.json");
        try
        {
            Directory.CreateDirectory(AyaSettings.Folder);
            var known = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? [] : [];
            known[Name] = DateTime.UtcNow.ToString("o");
            var newFile = $"{path}.{Environment.ProcessId}";
            File.WriteAllText(newFile, known.ToJsonString());
            File.Move(newFile, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Only the list on the Connect page misses this visit.
        }
    }
}
