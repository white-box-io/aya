using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcControl;

// Minimal MCP server for one connected AI: over stdio (one JSON-RPC message per line) or HttpMcpServer.
// Tools: run (execute a script), api (describe the script API) and Aya's memory (BrainTools).
public class McpServer
{
    private readonly ScriptRunner scriptRunner;
    private readonly BrainTools brainTools;
    private readonly ConnectedClient client;

    public McpServer(ScriptRunner scriptRunner, BrainTools brainTools, ConnectedClient client)
    {
        this.client = client;
        this.scriptRunner = scriptRunner;
        this.brainTools = brainTools;
    }

    public void Serve()
    {
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var request = JsonNode.Parse(line)!.AsObject();
            var response = Handle(request);
            if (response != null) Console.Out.WriteLine(response.ToJsonString());
        }
    }

    public JsonObject? Handle(JsonObject request)
    {
        var id = request["id"]?.DeepClone();
        if (id == null) return null;
        var method = request["method"]?.GetValue<string>();
        try
        {
            JsonNode result = method switch
            {
                "initialize" => InitializeResult(request),
                "tools/list" => ToolsList(),
                "tools/call" => CallTool(request["params"]!.AsObject()),
                "ping" => new JsonObject(),
                _ => throw new InvalidOperationException($"Unknown method {method}")
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }
        catch (Exception error)
        {
            var errorBody = new JsonObject { ["code"] = -32601, ["message"] = error.Message };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = errorBody };
        }
    }

    private JsonObject InitializeResult(JsonObject request)
    {
        client.Introduce(request["params"]?["clientInfo"]?["name"]?.GetValue<string>());
        var clientVersion = request["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18";
        return new JsonObject
        {
            ["protocolVersion"] = clientVersion,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = "pc-control", ["version"] = "0.3.0" },
            ["instructions"] = client.MayUseMemory ? brainTools.Instructions() : ""
        };
    }

    public static JsonObject ToolsList()
    {
        var runSchema = JsonNode.Parse("""
            {"type":"object","properties":{"script":{"type":"string","description":"JavaScript body using the pc API. Call the api tool first."}},"required":["script"]}
            """)!;
        var apiSchema = JsonNode.Parse("""{"type":"object","properties":{}}""")!;
        var tools = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "run",
                    // The full API is in the description so a model can write its first script without an extra api call.
                    ["description"] = "Run a JavaScript script that controls Windows apps through UI Automation, reading them as text (pc.screenshot only when text is not enough). Batch many steps in one call.\n" + ScriptRunner.ApiDoc,
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = false, ["destructiveHint"] = true, ["openWorldHint"] = true },
                    ["inputSchema"] = runSchema
                },
                new JsonObject
                {
                    ["name"] = "api",
                    ["description"] = "Describe the pc scripting API used by run.",
                    ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["openWorldHint"] = false },
                    ["inputSchema"] = apiSchema
                }
            };
        foreach (var tool in BrainTools.Describe()) tools.Add(tool);
        return new JsonObject { ["tools"] = tools };
    }

    public JsonObject CallTool(JsonObject parameters)
    {
        var toolName = parameters["name"]!.GetValue<string>();
        if (toolName == "api") return TextResult(ScriptRunner.ApiDoc, false);
        var arguments = parameters["arguments"] as JsonObject ?? new JsonObject();
        try
        {
            if (toolName == "run")
            {
                if (!client.MayControl) throw new InvalidOperationException($"The user has not allowed {client.DisplayName} to control this PC. They can turn it on in Aya's settings, Connect.");
                return TextResult(scriptRunner.Run(arguments["script"]!.GetValue<string>(), client.DisplayName), false);
            }
            if (!client.MayUseMemory) throw new InvalidOperationException($"The user has not shared Aya's memory with {client.DisplayName}.");
            var answer = brainTools.Call(toolName, arguments) ?? throw new InvalidOperationException($"Unknown tool {toolName}");
            return TextResult(answer, false);
        }
        catch (Exception error)
        {
            return TextResult($"Error: {error.Message}", true);
        }
    }

    private static JsonObject TextResult(string text, bool isError)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
            ["isError"] = isError
        };
    }
}
