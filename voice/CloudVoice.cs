using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AyaVoice;

// One voice account from the settings. Limit is the number of characters (or credits) allowed this
// month; 0 means no limit.
public record VoiceAccount(string Id, string Service, string Voice, string Region = "", long Limit = 0);

public record VoiceChoice(string Id, string Name);

// The online voices: ElevenLabs, Google Cloud and Azure, each with the user's own key. All of them
// answer with 24 kHz 16-bit mono sound.
public static partial class CloudVoice
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    // Plays the text through onSamples and returns what it cost in the service's own units.
    public static async Task<long> Speak(VoiceAccount account, string text, Action<float[]> onSamples, CancellationToken cancel)
    {
        using var request = account.Service switch
        {
            "elevenlabs" => ElevenLabsSpeech(account, text),
            "google" => GoogleSpeech(account, text),
            "azure" => AzureSpeech(account, text),
            _ => throw new InvalidOperationException($"Unknown voice service {account.Service}")
        };
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        await ThrowIfFailed(response, cancel);
        if (account.Service == "google")
        {
            using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            var wave = Convert.FromBase64String(answer.RootElement.GetProperty("audioContent").GetString()!);
            const int waveHeader = 44;
            onSamples(ToSamples(wave.AsSpan(waveHeader)));
            return text.Length;
        }
        await PlayStream(await response.Content.ReadAsStreamAsync(cancel), onSamples, cancel);
        return response.Headers.TryGetValues("character-cost", out var costs) && long.TryParse(costs.First(), out var cost) ? cost : text.Length;
    }

    public static async Task<List<VoiceChoice>> Voices(VoiceAccount account)
    {
        using var request = account.Service switch
        {
            "elevenlabs" => WithHeader(HttpMethod.Get, "https://api.elevenlabs.io/v1/voices", "xi-api-key", KeyOf(account)),
            "google" => WithHeader(HttpMethod.Get, "https://texttospeech.googleapis.com/v1/voices?languageCode=en-US", "X-Goog-Api-Key", KeyOf(account)),
            "azure" => WithHeader(HttpMethod.Get, AzureAddress(account, "voices/list"), "Ocp-Apim-Subscription-Key", KeyOf(account)),
            _ => throw new InvalidOperationException($"Unknown voice service {account.Service}")
        };
        using var response = await Http.SendAsync(request);
        await ThrowIfFailed(response, default);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return account.Service switch
        {
            "elevenlabs" => ElevenLabsVoices(answer.RootElement),
            "google" => GoogleVoices(answer.RootElement),
            _ => AzureVoices(answer.RootElement)
        };
    }

    // ElevenLabs knows the real number, including use by other apps. Null when the key may not read it.
    public static async Task<(long Used, long Limit)?> ElevenLabsUsage(VoiceAccount account)
    {
        using var request = WithHeader(HttpMethod.Get, "https://api.elevenlabs.io/v1/user/subscription", "xi-api-key", KeyOf(account));
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode) return null;
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (answer.RootElement.GetProperty("character_count").GetInt64(), answer.RootElement.GetProperty("character_limit").GetInt64());
    }

    private static HttpRequestMessage ElevenLabsSpeech(VoiceAccount account, string text)
    {
        var address = $"https://api.elevenlabs.io/v1/text-to-speech/{Uri.EscapeDataString(account.Voice)}/stream?output_format=pcm_24000";
        var request = WithHeader(HttpMethod.Post, address, "xi-api-key", KeyOf(account));
        request.Content = JsonContent.Create(new { text, model_id = "eleven_flash_v2_5" });
        return request;
    }

    private static HttpRequestMessage GoogleSpeech(VoiceAccount account, string text)
    {
        var request = WithHeader(HttpMethod.Post, "https://texttospeech.googleapis.com/v1/text:synthesize", "X-Goog-Api-Key", KeyOf(account));
        request.Content = JsonContent.Create(new
        {
            input = new { text },
            voice = new { languageCode = LanguageOf(account.Voice), name = account.Voice },
            audioConfig = new { audioEncoding = "LINEAR16", sampleRateHertz = 24000 }
        });
        return request;
    }

    private static HttpRequestMessage AzureSpeech(VoiceAccount account, string text)
    {
        var request = WithHeader(HttpMethod.Post, AzureAddress(account, "v1"), "Ocp-Apim-Subscription-Key", KeyOf(account));
        request.Headers.Add("X-Microsoft-OutputFormat", "raw-24khz-16bit-mono-pcm");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Aya", "1"));
        var speech = $"<speak version='1.0' xml:lang='{LanguageOf(account.Voice)}'><voice name='{SecurityElement.Escape(account.Voice)}'>{SecurityElement.Escape(text)}</voice></speak>";
        request.Content = new StringContent(speech, Encoding.UTF8, "application/ssml+xml");
        return request;
    }

    // The region becomes part of the address the key is sent to, so only plain names are allowed.
    private static string AzureAddress(VoiceAccount account, string path)
    {
        if (!RegionName().IsMatch(account.Region)) throw new InvalidOperationException("The Azure region looks wrong. Example: centralindia.");
        return $"https://{account.Region}.tts.speech.microsoft.com/cognitiveservices/{path}";
    }

    private static string LanguageOf(string voice) => string.Join('-', voice.Split('-').Take(2));

    private static string KeyOf(VoiceAccount account) =>
        Secrets.Read("Aya/voice/" + account.Id) ?? throw new InvalidOperationException("The key for this voice is missing.");

    private static HttpRequestMessage WithHeader(HttpMethod method, string address, string header, string value)
    {
        var request = new HttpRequestMessage(method, address);
        request.Headers.TryAddWithoutValidation(header, value);
        return request;
    }

    private static async Task ThrowIfFailed(HttpResponseMessage response, CancellationToken cancel)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(cancel);
        var reason = (int)response.StatusCode switch
        {
            _ when body.Contains("quota_exceeded") => "The free limit is used up.",
            401 or 403 => "The key was refused.",
            429 => "The limit is reached for now.",
            _ => $"The service answered {(int)response.StatusCode}."
        };
        throw new InvalidOperationException(reason);
    }

    private static async Task PlayStream(Stream sound, Action<float[]> onSamples, CancellationToken cancel)
    {
        var buffer = new byte[9600];
        var kept = 0;
        int count;
        while ((count = await sound.ReadAsync(buffer.AsMemory(kept), cancel)) > 0)
        {
            var available = kept + count;
            var whole = available - available % 2;
            onSamples(ToSamples(buffer.AsSpan(0, whole)));
            kept = available - whole;
            if (kept > 0) buffer[0] = buffer[whole];
        }
    }

    private static float[] ToSamples(ReadOnlySpan<byte> sound)
    {
        var samples = new float[sound.Length / 2];
        for (var index = 0; index < samples.Length; index++) samples[index] = BitConverter.ToInt16(sound.Slice(index * 2, 2)) / 32768f;
        return samples;
    }

    // "Jessica - Playful, Bright, Warm" becomes "Jessica". American voices come first.
    private static List<VoiceChoice> ElevenLabsVoices(JsonElement answer) =>
        answer.GetProperty("voices").EnumerateArray()
            .OrderByDescending(voice => voice.TryGetProperty("labels", out var labels) && labels.TryGetProperty("accent", out var accent) && accent.GetString() == "american")
            .Select(voice => new VoiceChoice(voice.GetProperty("voice_id").GetString()!, voice.GetProperty("name").GetString()!.Split(" - ")[0]))
            .ToList();

    private static List<VoiceChoice> GoogleVoices(JsonElement answer) =>
        answer.GetProperty("voices").EnumerateArray()
            .Select(voice => voice.GetProperty("name").GetString()!)
            .Where(name => name.Contains("Chirp3-HD"))
            .Select(name => new VoiceChoice(name, name.Split('-').Last()))
            .OrderBy(voice => voice.Name)
            .ToList();

    private static List<VoiceChoice> AzureVoices(JsonElement answer) =>
        answer.EnumerateArray()
            .Where(voice => voice.GetProperty("Locale").GetString() == "en-US")
            .Select(voice => new VoiceChoice(voice.GetProperty("ShortName").GetString()!, voice.GetProperty("DisplayName").GetString()!))
            .OrderBy(voice => voice.Name)
            .ToList();

    [GeneratedRegex("^[a-z0-9]{3,30}$")]
    private static partial Regex RegionName();
}
