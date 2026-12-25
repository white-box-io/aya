using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcControl;

// The parts of %APPDATA%\Aya\settings.json this program obeys. Read again on every use, so a switch
// in the settings window works at once.
public static class AyaSettings
{
    public static string Folder =>
        Environment.GetEnvironmentVariable("AYA_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aya");

    public static bool AsksBeforeEveryRun => Text(Load(), "access") == "ask";

    public static bool Learns => Load()["learn"]?.GetValue<bool>() ?? true;

    // What the user chose for this AI on the Connect page, or null when they never chose.
    public static bool? Allows(string client, string ability) => Load()["clients"]?[client]?[ability]?.GetValue<bool>();

    public static ApiAccount? Api(string id)
    {
        var found = Load()["apis"]?.AsArray().FirstOrDefault(api => Text(api, "id") == id);
        return found == null ? null : new ApiAccount(id, Text(found, "name"), Text(found, "url"), Text(found, "model"));
    }

    private static string Text(JsonNode? node, string name) => node?[name]?.GetValue<string>() ?? "";

    private static JsonNode Load()
    {
        var path = Path.Combine(Folder, "settings.json");
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) ?? new JsonObject() : new JsonObject();
        }
        catch (Exception error) when (error is IOException or JsonException)
        {
            // Unreadable settings must not open anything up: ask before every run.
            return new JsonObject { ["access"] = "ask" };
        }
    }
}

public record ApiAccount(string Id, string Name, string Url, string Model);
