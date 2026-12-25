using System.Text.Json;

namespace AyaVoice;

public sealed class VoiceHost
{
    // Most accurate first: Nemotron 0.6B streaming, then the small fast-conformer as a fallback.
    private static readonly string[] AsrFolders =
    {
        "sherpa-onnx-nemotron-speech-streaming-en-0.6b-560ms-int8-2026-04-25",
        "sherpa-onnx-nemo-streaming-fast-conformer-transducer-en-480ms-int8"
    };

    private readonly string modelsRoot;
    private readonly object outputLock = new();
    private readonly AudioOut audioOut;
    private readonly Listener listener;
    private readonly KokoroFiles kokoroFiles;
    private CancellationTokenSource? kokoroDownload;
    private readonly VoiceUsage usage = new();
    private readonly SpeechChain speech;
    private bool sounds = true;

    public VoiceHost(string modelsRoot, TimeSpan freeModelAfter)
    {
        this.modelsRoot = modelsRoot;
        audioOut = new AudioOut();
        listener = new Listener(FirstExistingAsrFolder(), freeModelAfter, Emit);
        kokoroFiles = new KokoroFiles(percent => Emit(new { ev = "kokoro", state = "installing", percent }));
        speech = new SpeechChain(audioOut, kokoroFiles, usage, Emit);
    }

    public void Run()
    {
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                Handle(JsonDocument.Parse(line).RootElement);
            }
            catch (Exception error)
            {
                Emit(new { ev = "error", text = error.Message });
            }
        }
        listener.Cancel();
        audioOut.Dispose();
    }

    private string FirstExistingAsrFolder()
    {
        foreach (var folder in AsrFolders)
        {
            var path = Path.Combine(modelsRoot, folder);
            if (Directory.Exists(path)) return path;
        }
        throw new DirectoryNotFoundException("No speech model found in " + modelsRoot);
    }

    private void Handle(JsonElement command)
    {
        var name = command.GetProperty("cmd").GetString();
        switch (name)
        {
            case "listen":
                Hush();
                Chime("start");
                listener.Start(command.TryGetProperty("continuous", out var continuous) && continuous.GetBoolean());
                break;
            case "stop":
                listener.Finish();
                break;
            case "cancel":
                listener.Cancel();
                break;
            case "speak":
                speech.Speak(RequestIn(command));
                break;
            case "hush":
                Hush();
                break;
            case "chime":
                Chime(command.GetProperty("name").GetString() ?? "done");
                break;
            case "transcribe":
                var started = DateTime.UtcNow;
                var text = listener.TranscribeFile(command.GetProperty("path").GetString() ?? "");
                Emit(new { ev = "transcript", text, ms = (int)(DateTime.UtcNow - started).TotalMilliseconds });
                break;
            case "sounds":
                sounds = command.GetProperty("on").GetBoolean();
                break;
            case "voices":
                var account = AccountsIn(command)[0];
                Task.Run(() => ListVoices(account));
                break;
            case "usage":
                var accounts = AccountsIn(command);
                Task.Run(() => ReportUsage(accounts));
                break;
            case "offlineVoices":
                Emit(new
                {
                    ev = "offlineVoices",
                    kokoro = KokoroState,
                    windowsDefault = WindowsVoice.DefaultId,
                    windows = WindowsVoice.Voices().Select(voice => new { id = voice.Id, name = voice.Name })
                });
                break;
            case "kokoroInstall":
                if (kokoroDownload == null) Task.Run(InstallKokoro);
                break;
            case "kokoroCancel":
                kokoroDownload?.Cancel();
                break;
            case "kokoroRemove":
                speech.RemoveKokoro();
                Emit(new { ev = "kokoro", state = KokoroState });
                break;
            case "restAfter":
                listener.FreeModelAfter(TimeSpan.FromSeconds(command.GetProperty("seconds").GetInt32()));
                break;
            default:
                throw new InvalidOperationException($"Unknown command {name}");
        }
    }

    private string KokoroState => kokoroDownload != null ? "installing" : kokoroFiles.IsInstalled ? "ready" : "missing";

    private async Task InstallKokoro()
    {
        string? problem = null;
        try
        {
            kokoroDownload = new CancellationTokenSource();
            await kokoroFiles.Install(kokoroDownload.Token);
        }
        catch (Exception error)
        {
            var isCancelled = kokoroDownload?.IsCancellationRequested == true;
            problem = isCancelled ? null
                : error is HttpRequestException or OperationCanceledException ? "The download stopped. Check the connection and try again."
                : error.Message;
        }
        kokoroDownload = null;
        Emit(new { ev = "kokoro", state = KokoroState, error = problem });
    }

    private static SpeechRequest RequestIn(JsonElement command)
    {
        string Text(string name, string missing) => command.TryGetProperty(name, out var value) ? value.GetString() ?? missing : missing;
        var kokoroVoice = command.TryGetProperty("kokoroVoice", out var number) ? number.GetInt32() : 3;
        return new SpeechRequest(Text("text", ""), AccountsIn(command), kokoroVoice, Text("windowsVoice", ""), Text("offline", "auto"));
    }

    private static List<VoiceAccount> AccountsIn(JsonElement command) =>
        command.TryGetProperty("voices", out var voices)
            ? voices.Deserialize<List<VoiceAccount>>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []
            : [];

    private async Task ListVoices(VoiceAccount account)
    {
        try
        {
            Emit(new { ev = "voices", id = account.Id, voices = (await CloudVoice.Voices(account)).Select(voice => new { id = voice.Id, name = voice.Name }) });
        }
        catch (Exception error)
        {
            Emit(new { ev = "voices", id = account.Id, error = error is HttpRequestException ? "No connection to the service." : error.Message });
        }
    }

    private async Task ReportUsage(List<VoiceAccount> accounts)
    {
        foreach (var account in accounts)
        {
            long? limit = null;
            try
            {
                if (account.Service == "elevenlabs" && await CloudVoice.ElevenLabsUsage(account) is { } real)
                {
                    usage.Set(account.Id, Math.Max(real.Used, usage.Used(account.Id)));
                    limit = real.Limit;
                }
            }
            catch (Exception)
            {
                // Offline: Aya's own count is still shown.
            }
            Emit(new { ev = "usage", id = account.Id, used = usage.Used(account.Id), limit });
        }
    }

    private void Chime(string name)
    {
        if (sounds) audioOut.Chime(name);
    }

    private void Hush() => speech.Hush();

    private void Emit(object message)
    {
        var line = JsonSerializer.Serialize(message);
        lock (outputLock)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
    }
}
