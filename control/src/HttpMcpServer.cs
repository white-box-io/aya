using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AyaVoice;

namespace PcControl;

// Aya's MCP address for VS Code and other AIs: http://127.0.0.1:10171/mcp (streamable HTTP, plain JSON
// answers). Only this PC can reach it, and only with the key from the Connect page.
public class HttpMcpServer
{
    public const string KeyName = "Aya/mcp";
    private const int LargestRequest = 1_000_000;

    private readonly Func<McpServer> newServer;
    private readonly Func<string?> readKey;
    private readonly HttpListener listener = new();
    private readonly ConcurrentDictionary<string, McpServer> sessions = new();

    public HttpMcpServer(int port, Func<McpServer> newServer, Func<string?>? readKey = null)
    {
        this.newServer = newServer;
        this.readKey = readKey ?? (() => Secrets.Read(KeyName));
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    public void Serve()
    {
        listener.Start();
        while (true)
        {
            var context = listener.GetContext();
            Task.Run(() => Answer(context));
        }
    }

    private void Answer(HttpListenerContext context)
    {
        try
        {
            var (status, body) = Handle(context.Request, context.Response);
            context.Response.StatusCode = status;
            if (body != null)
            {
                context.Response.ContentType = "application/json";
                context.Response.OutputStream.Write(Encoding.UTF8.GetBytes(body.ToJsonString()));
            }
            context.Response.Close();
        }
        catch (Exception)
        {
            context.Response.Abort();
        }
    }

    private (int Status, JsonObject? Body) Handle(HttpListenerRequest request, HttpListenerResponse response)
    {
        // Web pages send an Origin; none of them has any business here.
        if (request.Headers["Origin"] is { } origin && !origin.StartsWith("vscode-", StringComparison.Ordinal)) return (403, Problem("Web pages cannot use Aya."));
        if (request.Url?.AbsolutePath.TrimEnd('/') != "/mcp") return (404, Problem("The address ends in /mcp."));
        if (!HasKey(request)) return (401, Problem("The key is missing or wrong. Copy it from Aya's settings, Connect."));
        var sessionId = request.Headers["Mcp-Session-Id"];
        if (request.HttpMethod == "DELETE")
        {
            if (sessionId != null) sessions.TryRemove(sessionId, out _);
            return (204, null);
        }
        if (request.HttpMethod != "POST") return (405, null);
        if (request.ContentLength64 > LargestRequest) return (413, Problem("The request is too large."));

        JsonObject message;
        try
        {
            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
            message = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or NullReferenceException)
        {
            return (400, Problem("Send one JSON-RPC message."));
        }

        McpServer? server;
        if (message["method"]?.GetValue<string>() == "initialize")
        {
            sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            server = sessions[sessionId] = newServer();
            response.Headers["Mcp-Session-Id"] = sessionId;
        }
        else if (sessionId == null || !sessions.TryGetValue(sessionId, out server))
        {
            // 404 tells the client to connect again, for example after Aya was restarted.
            return (404, Problem("Unknown session."));
        }
        var answer = server.Handle(message);
        return answer == null ? (202, null) : (200, answer);
    }

    private bool HasKey(HttpListenerRequest request)
    {
        const string scheme = "Bearer ";
        var sent = request.Headers["Authorization"] ?? "";
        var key = readKey();
        return !string.IsNullOrEmpty(key) && sent.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent[scheme.Length..].Trim()), Encoding.UTF8.GetBytes(key));
    }

    private static JsonObject Problem(string text) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = null,
        ["error"] = new JsonObject { ["code"] = -32000, ["message"] = text }
    };
}
