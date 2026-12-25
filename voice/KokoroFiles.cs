using System.Security.Cryptography;

namespace AyaVoice;

// Kokoro is not in the installer. This downloads it (148 MB) into %APPDATA%\Aya\models and removes it again.
public sealed class KokoroFiles
{
    // One fixed version, so the files can never change under us.
    private const string Source = "https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_0/resolve/57adb37fc0e8d4bd430cfc1b8f8c2294945b9af2/";

    private static readonly (string Name, long Size, string Sha256)[] Files =
    [
        ("tokens.txt", 687, "6ebb6bb288f20f3ae8d004d3c2ca27697da27c037d75e81a60e2a6a663f95425"),
        ("lexicon-us-en.txt", 5956885, "7daaab53a181be9885b853a8582bf1838186317e5dadacbcef9c426d6fa0da14"),
        ("voices.bin", 28200960, "1c5a5b983d3d50d8586d437a51f3faa2da7919ce76a013c081e65671a3447c29"),
        ("model.int8.onnx", 114202993, "75635ea3b85a32d00094dcdd61a258aba87c160f7c264c304a7b3ae9d734195e"),
    ];

    private readonly HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Action<int> onPercent;

    public KokoroFiles(Action<int> onPercent) => this.onPercent = onPercent;

    public string Folder { get; } = Path.Combine(
        Environment.GetEnvironmentVariable("AYA_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aya"),
        "models", "kokoro");

    private string Unfinished => Folder + ".part";

    // The folder gets its real name only when every file is complete.
    public bool IsInstalled => Directory.Exists(Folder);

    public async Task Install(CancellationToken cancel)
    {
        if (IsInstalled) return;
        Directory.CreateDirectory(Unfinished);
        var total = Files.Sum(file => file.Size);
        long done = 0;
        var shown = -1;
        void Count(int bytes)
        {
            done += bytes;
            var percent = (int)(done * 100 / total);
            if (percent == shown) return;
            shown = percent;
            onPercent(percent);
        }

        try
        {
            foreach (var file in Files) await Download(file.Name, file.Sha256, Count, cancel);
            Directory.Move(Unfinished, Folder);
        }
        catch
        {
            Directory.Delete(Unfinished, true);
            throw;
        }
    }

    private async Task Download(string name, string sha256, Action<int> count, CancellationToken cancel)
    {
        using var answer = await http.GetAsync(Source + name, HttpCompletionOption.ResponseHeadersRead, cancel);
        answer.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await answer.Content.ReadAsStreamAsync(cancel))
        await using (var output = File.Create(Path.Combine(Unfinished, name)))
        {
            var piece = new byte[128 * 1024];
            while (true)
            {
                using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                silence.CancelAfter(TimeSpan.FromSeconds(30));
                var length = await input.ReadAsync(piece, silence.Token);
                if (length == 0) break;
                await output.WriteAsync(piece.AsMemory(0, length), cancel);
                hash.AppendData(piece, 0, length);
                count(length);
            }
        }
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != sha256) throw new InvalidDataException("The download was damaged. Please try again.");
    }

    public void Remove()
    {
        if (IsInstalled) Directory.Delete(Folder, true);
    }
}
