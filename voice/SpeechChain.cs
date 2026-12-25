namespace AyaVoice;

// What to say, and with which voices. `Offline` is auto, one name (kokoro, windows) to hear only that one, or none.
public sealed record SpeechRequest(string Text, IReadOnlyList<VoiceAccount> Accounts, int KokoroVoice, string WindowsVoice, string Offline);

// Speaks with the first voice that works: the user's accounts from top to bottom, then Kokoro if it is
// installed, then the voice that comes with Windows.
public sealed class SpeechChain
{
    private readonly AudioOut audioOut;
    private readonly KokoroFiles kokoroFiles;
    private readonly VoiceUsage usage;
    private readonly Action<object> emit;
    private readonly object offlineLock = new();
    private KokoroVoice? kokoro;
    private CancellationTokenSource current = new();

    public SpeechChain(AudioOut audioOut, KokoroFiles kokoroFiles, VoiceUsage usage, Action<object> emit)
    {
        this.audioOut = audioOut;
        this.kokoroFiles = kokoroFiles;
        this.usage = usage;
        this.emit = emit;
    }

    public void Speak(SpeechRequest request)
    {
        Hush();
        if (string.IsNullOrWhiteSpace(request.Text)) return;
        var cancel = current.Token;
        Task.Run(async () =>
        {
            foreach (var account in request.Accounts)
            {
                if (account.Limit > 0 && usage.Used(account.Id) + request.Text.Length > account.Limit) continue;
                if (await TrySpeak(account, request.Text, cancel)) return;
                if (cancel.IsCancellationRequested) return;
            }
            SpeakOffline(request, cancel);
        });
    }

    // False only when nothing was heard, so the next voice can say the whole sentence.
    private async Task<bool> TrySpeak(VoiceAccount account, string text, CancellationToken cancel)
    {
        var heard = false;
        try
        {
            var cost = await CloudVoice.Speak(account, text, samples =>
            {
                if (cancel.IsCancellationRequested) return;
                if (!heard) emit(new { ev = "speaking", id = account.Id });
                heard = true;
                audioOut.AddSpeech(samples);
            }, cancel);
            usage.Add(account.Id, cost);
            emit(new { ev = "usage", id = account.Id, used = usage.Used(account.Id) });
        }
        catch (Exception error)
        {
            if (cancel.IsCancellationRequested) return true;
            emit(new { ev = "voiceFailed", id = account.Id, text = error is OperationCanceledException ? "The service took too long." : error.Message });
            if (!heard) return false;
        }
        if (!heard) return false;
        Finish(cancel);
        return true;
    }

    private void SpeakOffline(SpeechRequest request, CancellationToken cancel)
    {
        var mayUseKokoro = request.Offline is "auto" or "kokoro";
        var mayUseWindows = request.Offline is "auto" or "windows";
        bool isSpoken;
        lock (offlineLock)
        {
            isSpoken = mayUseKokoro && kokoroFiles.IsInstalled && TryOffline("kokoro", cancel, onSound =>
            {
                kokoro ??= new KokoroVoice(kokoroFiles.Folder);
                kokoro.Generate(request.Text, request.KokoroVoice, onSound);
            });
        }
        if (!isSpoken && mayUseWindows)
        {
            isSpoken = TryOffline("windows", cancel, onSound => WindowsVoice.Generate(request.Text, request.WindowsVoice, onSound));
        }
        if (isSpoken) Finish(cancel);
    }

    private bool TryOffline(string name, CancellationToken cancel, Action<Func<float[], bool>> generate)
    {
        if (cancel.IsCancellationRequested) return true;
        var heard = false;
        try
        {
            generate(samples =>
            {
                if (cancel.IsCancellationRequested) return false;
                if (!heard) emit(new { ev = "speaking", id = name });
                heard = true;
                audioOut.AddSpeech(samples);
                return true;
            });
        }
        catch (Exception error)
        {
            emit(new { ev = "voiceFailed", id = name, text = error.Message });
        }
        return heard || cancel.IsCancellationRequested;
    }

    private void Finish(CancellationToken cancel)
    {
        audioOut.WaitForSpeechToDrain(() => cancel.IsCancellationRequested);
        if (!cancel.IsCancellationRequested) emit(new { ev = "spoken" });
    }

    // Lets go of Kokoro's files first, so Windows can delete them.
    public void RemoveKokoro()
    {
        Hush();
        lock (offlineLock)
        {
            kokoro?.Dispose();
            kokoro = null;
            kokoroFiles.Remove();
        }
    }

    public void Hush()
    {
        current.Cancel();
        current = new CancellationTokenSource();
        audioOut.ClearSpeech();
    }
}
