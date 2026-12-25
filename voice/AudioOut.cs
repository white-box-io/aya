using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AyaVoice;

// One output that stays open, so chimes and speech start with no device delay.
public sealed class AudioOut : IDisposable
{
    public const int SampleRate = 24000;

    private readonly Dictionary<string, float[]> chimes;
    private readonly WaveFormat format;
    private readonly MixingSampleProvider mixer;
    private readonly BufferedWaveProvider speech;
    private readonly WaveOut output;

    public AudioOut()
    {
        chimes = Chimes.RenderAll(SampleRate);
        format = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 1);
        mixer = new MixingSampleProvider(format) { ReadFully = true };
        speech = new BufferedWaveProvider(format, TimeSpan.FromMinutes(3))
        {
            DiscardOnBufferOverflow = true,
            ReadFully = true
        };
        mixer.AddMixerInput(speech.ToSampleProvider());
        output = new WaveOut { BufferMilliseconds = 30, NumberOfBuffers = 3 };
        output.Init(mixer);
        output.Play();
    }

    public void AddSpeech(float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        speech.AddSamples(bytes, 0, bytes.Length);
    }

    public void ClearSpeech() => speech.ClearBuffer();

    public void WaitForSpeechToDrain(Func<bool> cancelled)
    {
        while (speech.BufferedBytes > 0 && !cancelled()) Thread.Sleep(30);
    }

    public void Chime(string name)
    {
        if (chimes.TryGetValue(name, out var samples)) mixer.AddMixerInput(new ArraySampleProvider(samples, format));
    }

    public void Dispose()
    {
        output.Stop();
        output.Dispose();
    }

    private sealed class ArraySampleProvider : ISampleProvider
    {
        private readonly float[] samples;
        private int position;

        public ArraySampleProvider(float[] samples, WaveFormat format)
        {
            this.samples = samples;
            WaveFormat = format;
        }

        public WaveFormat WaveFormat { get; }

        public int Read(Span<float> buffer)
        {
            var available = Math.Min(buffer.Length, samples.Length - position);
            samples.AsSpan(position, available).CopyTo(buffer);
            position += available;
            return available;
        }
    }
}
