using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AyaVoice;
using PcControl;

ScreenShot.UsePhysicalPixels();
var notchLink = new NotchLink();
var scriptRunner = new ScriptRunner(notchLink);

if (args.Length >= 1 && args[0] is "serve" or "run" or "http" or "agent") ScreenReaderFlag.TurnOnWhileRunning();

const int McpPort = 10171;
if (args.Length >= 1 && args[0] is "serve" or "agent" or "models" or "memory" or "forget" or "pick-folder")
{
    // Without this Windows reads the old console code page and garbles every accent and Bengali letter.
    Console.InputEncoding = new UTF8Encoding(false);
    Console.OutputEncoding = new UTF8Encoding(false);
}

McpServer NewServer(bool isAyasOwn) =>
    new(scriptRunner, new BrainTools(new Brain(), notchLink), new ConnectedClient(isAyasOwn));

if (args.Length >= 1 && args[0] == "serve")
{
    // Aya marks the AI she starts herself: an argument, or a variable where she cannot change the arguments.
    NewServer(args.Contains("--own") || Environment.GetEnvironmentVariable("AYA_OWN") == "1").Serve();
    return 0;
}

if (args.Length >= 1 && args[0] == "http")
{
    var port = args.Length > 1 ? int.Parse(args[1]) : McpPort;
    // Aya holds our input open; when she ends, so do we.
    new Thread(() =>
    {
        while (Console.In.ReadLine() != null) { }
        Environment.Exit(0);
    }) { IsBackground = true }.Start();
    new HttpMcpServer(port, () => NewServer(false)).Serve();
    return 0;
}

if (args.Length == 2 && args[0] == "agent")
{
    var account = AyaSettings.Api(args[1]) ?? throw new ArgumentException("This API is not in the settings.");
    new ApiAgent(account, NewServer(true)).Serve();
    return 0;
}

// The key is read from Windows Credential Manager by name, so it never appears in a command line.
if (args.Length == 3 && args[0] == "models")
{
    try
    {
        Console.WriteLine(JsonSerializer.Serialize(new { models = await ApiAgent.Models(args[1], Secrets.Read(args[2])) }));
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { error = error is HttpRequestException ? "No connection to this address." : error.Message }));
    }
    return 0;
}

if (args.Length == 1 && args[0] == "memory")
{
    Console.WriteLine(JsonSerializer.Serialize(new Brain().Recall("").Select(fact => new { topic = fact.Topic, text = fact.Text })));
    return 0;
}

if (args.Length == 2 && args[0] == "pick-folder")
{
    string? folder = null;
    var dialogThread = new Thread(() =>
    {
        using var dialog = new FolderBrowserDialog { InitialDirectory = args[1], Description = "Aya's work folder", UseDescriptionForTitle = true };
        using var onTop = new Form { TopMost = true };
        if (dialog.ShowDialog(onTop) == DialogResult.OK) folder = dialog.SelectedPath;
    });
    dialogThread.SetApartmentState(ApartmentState.STA);
    dialogThread.Start();
    dialogThread.Join();
    Console.WriteLine(JsonSerializer.Serialize(folder));
    return 0;
}

if (args.Length == 7 && args[0] == "highlight")
{
    var numbers = args[1..6].Select(int.Parse).ToArray();
    GuideOverlay.ShowUntilDone(new System.Drawing.Rectangle(numbers[0], numbers[1], numbers[2], numbers[3]), args[6], numbers[4]);
    return 0;
}

if (args.Length == 2 && args[0] == "forget")
{
    return new Brain().Forget(args[1]).Forgotten == null ? 2 : 0;
}

if (args.Length == 2 && args[0] == "run")
{
    var timer = Stopwatch.StartNew();
    try
    {
        Console.WriteLine(scriptRunner.Run(File.ReadAllText(args[1])));
        Console.Error.WriteLine($"[{timer.ElapsedMilliseconds} ms]");
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Error: {error.Message}");
        Console.Error.WriteLine(error.StackTrace);
        return 2;
    }
}

if (args.Length == 1 && args[0] == "windows")
{
    Console.WriteLine(scriptRunner.Api.Windows());
    return 0;
}

if (args.Length >= 1 && args[0] == "shot")
{
    try
    {
        var request = ShotRequest.Parse(args.Skip(1).ToArray());
        var result = scriptRunner.Api.ShotForCommandLine(request.WindowTitle, request.OutputPath, request.Options);
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Error: {error.Message}");
        return 2;
    }
}

Console.WriteLine("Usage: pc-control serve | http [port] | run <script.js> | windows | memory | forget <fact>");
Console.WriteLine("       pc-control shot (--window <title part> | --screen) [--out file] [--max 1600] [--format png|jpeg] [--quality 80] [--max-bytes 1000000]");
return 1;

record ShotRequest(string? WindowTitle, string? OutputPath, ShotOptions Options)
{
    public static ShotRequest Parse(string[] arguments)
    {
        string? windowTitle = null, outputPath = null;
        var screen = false;
        var options = new ShotOptions();
        for (var index = 0; index < arguments.Length; index++)
        {
            string Next() => index + 1 < arguments.Length ? arguments[++index] : throw new ArgumentException($"{arguments[index]} needs a value.");
            switch (arguments[index])
            {
                case "--window": windowTitle = Next(); break;
                case "--screen": screen = true; break;
                case "--out": outputPath = Next(); break;
                case "--max": options = options with { MaxSide = int.Parse(Next()) }; break;
                case "--format": options = options with { Format = Next() }; break;
                case "--quality": options = options with { JpegQuality = int.Parse(Next()) }; break;
                case "--max-bytes": options = options with { MaxBytes = int.Parse(Next()) }; break;
                default: throw new ArgumentException($"Unknown option {arguments[index]}.");
            }
        }
        if (screen == (windowTitle != null)) throw new ArgumentException("Give either --window <title part> or --screen.");
        return new ShotRequest(windowTitle, outputPath, options);
    }
}
