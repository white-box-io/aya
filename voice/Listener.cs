using System.Collections.Concurrent;
using NAudio.Wave;
using SherpaOnnx;

namespace AyaVoice;

// Streams the microphone into a streaming recognizer and reports words as they form.
// The microphone thread only copies audio; a decoder thread does the model work, so no audio is
// dropped while the model is loading or busy.
// The model takes about 1 GB, so it loads on the first listen and is freed after a quiet while.
// Continuous mode keeps listening after each sentence: every pause sends a "final" and a fresh
// sentence starts, until stop or cancel.
public sealed class Listener
{
    private const int MicSampleRate = 16000;
    private static readonly TimeSpan LevelInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MaxSentenceTime = TimeSpan.FromSeconds(45);

    private readonly OnlineRecognizerConfig config;
    private readonly Action<object> emit;
    private TimeSpan freeModelAfter;
    private readonly Timer freeModelTimer;
    private readonly object modelGate = new();
    private readonly object gate = new();
    private OnlineRecognizer? loadedRecognizer;
    private int recognizerUsers;
    private WaveIn? microphone;
    private BlockingCollection<float[]>? audioQueue;
    private bool continuous;
    private DateTime lastLevelAt;
    private volatile bool sendFinalOnClose;

    public Listener(string modelFolder, TimeSpan freeModelAfter, Action<object> emit)
    {
        this.emit = emit;
        this.freeModelAfter = freeModelAfter;
        freeModelTimer = new Timer(_ => FreeModel());
        config = new OnlineRecognizerConfig();
        config.FeatConfig.SampleRate = MicSampleRate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = Path.Combine(modelFolder, "encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = Path.Combine(modelFolder, "decoder.int8.onnx");
        config.ModelConfig.Transducer.Joiner = Path.Combine(modelFolder, "joiner.int8.onnx");
        config.ModelConfig.Tokens = Path.Combine(modelFolder, "tokens.txt");
        config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        config.ModelConfig.Provider = "cpu";
        config.DecodingMethod = "greedy_search";
        config.EnableEndpoint = 1;
        config.Rule1MinTrailingSilence = 6.0f;
        config.Rule2MinTrailingSilence = 1.2f;
        config.Rule3MinUtteranceLength = 40f;
    }

    // Zero keeps the model loaded.
    public void FreeModelAfter(TimeSpan quietTime)
    {
        lock (modelGate)
        {
            freeModelAfter = quietTime == TimeSpan.Zero ? Timeout.InfiniteTimeSpan : quietTime;
            if (recognizerUsers == 0 && loadedRecognizer != null) freeModelTimer.Change(freeModelAfter, Timeout.InfiniteTimeSpan);
        }
    }

    private OnlineRecognizer BorrowRecognizer()
    {
        lock (modelGate)
        {
            if (loadedRecognizer == null)
            {
                var startedAt = DateTime.UtcNow;
                loadedRecognizer = new OnlineRecognizer(config);
                emit(new { ev = "ready", part = "listen", ms = (int)(DateTime.UtcNow - startedAt).TotalMilliseconds });
            }
            recognizerUsers++;
            freeModelTimer.Change(Timeout.Infinite, Timeout.Infinite);
            return loadedRecognizer;
        }
    }

    private void ReturnRecognizer()
    {
        lock (modelGate)
        {
            recognizerUsers--;
            if (recognizerUsers == 0) freeModelTimer.Change(freeModelAfter, Timeout.InfiniteTimeSpan);
        }
    }

    private void FreeModel()
    {
        lock (modelGate)
        {
            if (recognizerUsers > 0 || loadedRecognizer == null) return;
            loadedRecognizer.Dispose();
            loadedRecognizer = null;
        }
        GC.Collect();
        emit(new { ev = "resting" });
    }

    public void Start(bool keepListening)
    {
        lock (gate)
        {
            if (microphone != null) return;
            continuous = keepListening;
            audioQueue = new BlockingCollection<float[]>();
            var queue = audioQueue;
            new Thread(() => RunDecoder(queue)) { IsBackground = true, Name = "decoder" }.Start();
            microphone = new WaveIn { WaveFormat = new WaveFormat(MicSampleRate, 16, 1), BufferMilliseconds = 40, NumberOfBuffers = 6 };
            microphone.DataAvailable += OnAudio;
            microphone.StartRecording();
        }
        emit(new { ev = "listening", continuous = keepListening });
    }

    private void OnAudio(object? sender, WaveInEventArgs audio)
    {
        var samples = new float[audio.BytesRecorded / 2];
        double sumOfSquares = 0;
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = BitConverter.ToInt16(audio.Buffer, index * 2) / 32768f;
            samples[index] = sample;
            sumOfSquares += sample * sample;
        }
        try
        {
            audioQueue?.Add(samples);
        }
        catch (InvalidOperationException)
        {
        }
        EmitLevel(Math.Sqrt(sumOfSquares / Math.Max(1, samples.Length)));
    }

    private void RunDecoder(BlockingCollection<float[]> queue)
    {
        OnlineRecognizer recognizer;
        try
        {
            recognizer = BorrowRecognizer();
        }
        catch (Exception error)
        {
            StopMicrophone();
            emit(new { ev = "error", part = "listen", text = "Could not load the speech model: " + error.Message });
            emit(new { ev = "stopped" });
            return;
        }
        try
        {
            Decode(recognizer, queue);
        }
        finally
        {
            ReturnRecognizer();
        }
    }

    // Runs until the queue is closed. Closing it means "finish": the rest of the audio is decoded,
    // padded with a little silence so the last word comes out.
    private void Decode(OnlineRecognizer recognizer, BlockingCollection<float[]> queue)
    {
        using var stream = recognizer.CreateStream();
        var lastText = "";
        var sentenceStartedAt = DateTime.UtcNow;
        foreach (var samples in queue.GetConsumingEnumerable())
        {
            stream.AcceptWaveform(MicSampleRate, samples);
            while (recognizer.IsReady(stream)) recognizer.Decode(stream);
            var text = recognizer.GetResult(stream).Text.Trim();
            if (text != lastText)
            {
                lastText = text;
                emit(new { ev = "partial", text });
            }
            var paused = recognizer.IsEndpoint(stream);
            var tooLong = DateTime.UtcNow - sentenceStartedAt > MaxSentenceTime;
            if (!paused && !tooLong) continue;
            if (text.Length == 0)
            {
                recognizer.Reset(stream);
                sentenceStartedAt = DateTime.UtcNow;
                continue;
            }
            emit(new { ev = "final", text });
            if (!continuous)
            {
                StopMicrophone();
                return;
            }
            recognizer.Reset(stream);
            lastText = "";
            sentenceStartedAt = DateTime.UtcNow;
        }
        // The queue was closed by stop or cancel.
        if (sendFinalOnClose)
        {
            stream.AcceptWaveform(MicSampleRate, new float[MicSampleRate / 2]);
            stream.InputFinished();
            while (recognizer.IsReady(stream)) recognizer.Decode(stream);
            var rest = recognizer.GetResult(stream).Text.Trim();
            if (rest.Length > 0) emit(new { ev = "final", text = rest });
        }
        emit(new { ev = "stopped" });
    }

    private void EmitLevel(double rootMeanSquare)
    {
        var now = DateTime.UtcNow;
        if (now - lastLevelAt < LevelInterval) return;
        lastLevelAt = now;
        emit(new { ev = "level", value = Math.Round(Math.Min(1.0, rootMeanSquare * 8), 3) });
    }

    // Test helper: runs a wave file through the same streaming path, faster than real time.
    public string TranscribeFile(string path)
    {
        using var reader = new AudioFileReader(path);
        var samples = new float[reader.Length / sizeof(float)];
        var count = ((ISampleProvider)reader).Read(samples.AsSpan());
        var recognizer = BorrowRecognizer();
        try
        {
            using var fileStream = recognizer.CreateStream();
            fileStream.AcceptWaveform(reader.WaveFormat.SampleRate, samples[..count]);
            fileStream.AcceptWaveform(reader.WaveFormat.SampleRate, new float[reader.WaveFormat.SampleRate / 2]);
            fileStream.InputFinished();
            while (recognizer.IsReady(fileStream)) recognizer.Decode(fileStream);
            return recognizer.GetResult(fileStream).Text.Trim();
        }
        finally
        {
            ReturnRecognizer();
        }
    }

    // Stop listening; what was said since the last pause is still sent.
    public void Finish() => Close(sendFinal: true);

    // Stop listening and drop what was said since the last pause.
    public void Cancel() => Close(sendFinal: false);

    private void Close(bool sendFinal)
    {
        sendFinalOnClose = sendFinal;
        StopMicrophone();
    }

    private void StopMicrophone()
    {
        WaveIn? closingMicrophone;
        BlockingCollection<float[]>? closingQueue;
        lock (gate)
        {
            closingMicrophone = microphone;
            closingQueue = audioQueue;
            microphone = null;
            audioQueue = null;
        }
        if (closingMicrophone != null)
        {
            closingMicrophone.DataAvailable -= OnAudio;
            closingMicrophone.StopRecording();
            closingMicrophone.Dispose();
        }
        closingQueue?.CompleteAdding();
    }
}
