using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;
using Windows.Media.SpeechSynthesis;

namespace AyaVoice;

// The two voices that run on this PC. Each gives its sound in pieces and stops when a piece is refused.

// Comes with Windows, so it always works.
public static class WindowsVoice
{
    private static readonly string[] Preferred = ["Zira", "Jenny", "Aria"];

    public static string DefaultId => Find("")?.Id ?? "";

    public static IEnumerable<VoiceChoice> Voices() =>
        SpeechSynthesizer.AllVoices
            .Where(voice => voice.Language.StartsWith("en"))
            .OrderByDescending(voice => voice.Language == "en-US")
            .Select(voice => new VoiceChoice(voice.Id, voice.DisplayName.Replace("Microsoft ", "")));

    public static void Generate(string text, string voiceId, Func<float[], bool> onSound)
    {
        using var synthesizer = new SpeechSynthesizer();
        if (Find(voiceId) is { } voice) synthesizer.Voice = voice;
        using var stream = synthesizer.SynthesizeTextToStreamAsync(text).AsTask().GetAwaiter().GetResult();
        using var wave = new WaveFileReader(stream.AsStreamForRead());
        var sound = new WdlResamplingSampleProvider(wave.ToSampleProvider(), AudioOut.SampleRate);
        var piece = new float[AudioOut.SampleRate / 4];
        int count;
        while ((count = sound.Read(piece)) > 0 && onSound(piece[..count])) { }
    }

    private static VoiceInformation? Find(string voiceId)
    {
        var voices = SpeechSynthesizer.AllVoices;
        return voices.FirstOrDefault(voice => voice.Id == voiceId)
            ?? Preferred.Select(name => voices.FirstOrDefault(voice => voice.DisplayName.Contains(name))).FirstOrDefault(voice => voice != null)
            ?? voices.FirstOrDefault(voice => voice.Language.StartsWith("en"));
    }
}

// Sounds more natural. The user installs it from the settings.
public sealed class KokoroVoice : IDisposable
{
    private readonly OfflineTts tts;

    public KokoroVoice(string folder)
    {
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = Path.Combine(folder, "model.int8.onnx");
        config.Model.Kokoro.Voices = Path.Combine(folder, "voices.bin");
        config.Model.Kokoro.Tokens = Path.Combine(folder, "tokens.txt");
        config.Model.Kokoro.Lexicon = Path.Combine(folder, "lexicon-us-en.txt");
        config.Model.Kokoro.LengthScale = 1.0f;
        config.Model.NumThreads = 2;
        config.Model.Provider = "cpu";
        config.MaxNumSentences = 1;
        tts = new OfflineTts(config);
    }

    public void Generate(string text, int speaker, Func<float[], bool> onSound)
    {
        OfflineTtsCallback onAudio = (pointer, count) =>
        {
            var samples = new float[count];
            Marshal.Copy(pointer, samples, 0, count);
            return onSound(samples) ? 1 : 0;
        };
        tts.GenerateWithCallback(SayableText(text), 1.05f, speaker, onAudio).Dispose();
        GC.KeepAlive(onAudio);
    }

    // Kokoro skips words missing from its lexicon, so the app name is spelled the way it sounds.
    private static string SayableText(string text) => Regex.Replace(text, @"\bAya\b", "Eye ya", RegexOptions.IgnoreCase);

    public void Dispose() => tts.Dispose();
}
