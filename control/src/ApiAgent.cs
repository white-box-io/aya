using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AyaVoice;

namespace PcControl;

// Drives Aya with any OpenAI-compatible API the user added: address, key and model.
// Reads {"system": "..."} once, then one {"prompt": "..."} per request from stdin, and writes the same
// events the app gets from the other AIs: {kind: "tool" | "result", ...}.
public class ApiAgent
{
    private const int MostToolRounds = 25;
    private const int LongestToolAnswer = 30_000;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    private readonly ApiAccount account;
    private readonly McpServer tools;
    private readonly JsonArray conversation = [];

    public ApiAgent(ApiAccount account, McpServer tools)
    {
        this.account = account;
        this.tools = tools;
    }

    public void Serve()
    {
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var message = JsonNode.Parse(line)!;
            if (message["system"] is { } system) conversation.Add(Message("system", system.GetValue<string>()));
            if (message["prompt"] is { } prompt) Answer(prompt.GetValue<string>());
        }
    }

    public static async Task<List<string>> Models(string address, string? key)
    {
        using var response = await Http.SendAsync(Request(HttpMethod.Get, address, "models", key));
        var answer = await ReadAnswer(response);
        return answer["data"]!.AsArray().Select(model => model!["id"]!.GetValue<string>()).Order().ToList();
    }

    private void Answer(string prompt)
    {
        var messagesBefore = conversation.Count;
        conversation.Add(Message("user", prompt));
        try
        {
            Emit(new { kind = "result", text = Converse().GetAwaiter().GetResult(), error = false });
        }
        catch (Exception error)
        {
            // A half-finished exchange would make the service refuse every later request.
            while (conversation.Count > messagesBefore) conversation.RemoveAt(conversation.Count - 1);
            var text = error is HttpRequestException ? $"No connection to {account.Name}." : error is TaskCanceledException ? $"{account.Name} took too long." : error.Message;
            Emit(new { kind = "result", text, error = true });
        }
    }

    private async Task<string> Converse()
    {
        for (var round = 0; round < MostToolRounds; round++)
        {
            using var request = Request(HttpMethod.Post, account.Url, "chat/completions", Secrets.Read("Aya/api/" + account.Id));
            request.Content = JsonContent.Create(new JsonObject
            {
                ["model"] = account.Model,
                ["messages"] = conversation.DeepClone(),
                ["tools"] = ToolList()
            });
            using var response = await Http.SendAsync(request);
            var answer = (await ReadAnswer(response))["choices"]![0]!["message"]!.AsObject();
            conversation.Add(answer.DeepClone());
            if (answer["tool_calls"] is not JsonArray { Count: > 0 } calls) return answer["content"]?.GetValue<string>().Trim() ?? "Done.";
            foreach (var call in calls) conversation.Add(UseTool(call!));
        }
        throw new InvalidOperationException("That took too many steps, so I stopped.");
    }

    private JsonObject UseTool(JsonNode call)
    {
        var name = call["function"]!["name"]!.GetValue<string>();
        Emit(new { kind = "tool", name });
        string text;
        try
        {
            var arguments = JsonNode.Parse(call["function"]!["arguments"]?.GetValue<string>() ?? "{}") as JsonObject ?? [];
            text = tools.CallTool(new JsonObject { ["name"] = name, ["arguments"] = arguments })["content"]![0]!["text"]!.GetValue<string>();
        }
        catch (JsonException)
        {
            text = "Error: the arguments are not valid JSON.";
        }
        if (text.Length > LongestToolAnswer) text = text[..LongestToolAnswer] + "\n(cut)";
        return new JsonObject { ["role"] = "tool", ["tool_call_id"] = call["id"]?.GetValue<string>(), ["content"] = text };
    }

    private static JsonArray ToolList()
    {
        var list = new JsonArray();
        foreach (var tool in McpServer.ToolsList()["tools"]!.AsArray())
        {
            list.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool!["name"]!.DeepClone(),
                    ["description"] = tool["description"]!.DeepClone(),
                    ["parameters"] = tool["inputSchema"]!.DeepClone()
                }
            });
        }
        return list;
    }

    // The key only travels encrypted, except to a model running on this PC.
    private static HttpRequestMessage Request(HttpMethod method, string address, string path, string? key)
    {
        if (!Uri.TryCreate(address.TrimEnd('/') + "/" + path, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException("The address must start with https:// (http:// only for this PC).");
        var request = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrEmpty(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    private static async Task<JsonNode> ReadAnswer(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException((int)response.StatusCode switch
            {
                401 or 403 => "The key was refused.",
                402 or 429 => "The usage limit is reached.",
                404 => "The address or model was not found.",
                var status => $"The service answered {status}."
            });
        }
        try
        {
            return JsonNode.Parse(body)!;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("This address does not look like an OpenAI-compatible API.");
        }
    }

    private static JsonObject Message(string role, string text) => new() { ["role"] = role, ["content"] = text };

    private static void Emit(object message) => Console.Out.WriteLine(JsonSerializer.Serialize(message));
}
