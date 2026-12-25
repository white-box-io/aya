namespace AyaVoice;

// Aya's interface sounds: small, round, wooden "bloops" like a toy marimba under water. All notes
// come from one pentatonic scale, so any two sounds that overlap still agree.
public static class Chimes
{
    private const double C5 = 523.25, D5 = 587.33, E5 = 659.25, G5 = 783.99, A5 = 880.0, C6 = 1046.5, E6 = 1318.5;
    private const double G4 = 392.0, A4 = 440.0;
    private const double PeakVolume = 0.13;
    private const double EchoDelay = 0.095;

    private record Note(double Frequency, double Start, double Softness = 1.0, double Length = 0.16);

    private static readonly Dictionary<string, Note[]> Melodies = new()
    {
        ["start"] = [new(G5, 0), new(C6, 0.085)],
        ["rest"] = [new(E5, 0, 0.7), new(C5, 0.13, 0.55, 0.24)],
        ["send"] = [new(A5, 0, 0.6, 0.09)],
        ["done"] = [new(C5, 0, 0.8), new(G5, 0.08, 0.85), new(E6, 0.17, 0.7, 0.26)],
        ["approval"] = [new(D5, 0, 0.9), new(A5, 0.15, 1.0, 0.24)],
        ["stop"] = [new(G5, 0, 0.8), new(D5, 0.09, 0.7, 0.2)],
        ["error"] = [new(A4, 0, 0.9), new(G4, 0.15, 0.8, 0.26)],
    };

    public static Dictionary<string, float[]> RenderAll(int sampleRate) =>
        Melodies.ToDictionary(melody => melody.Key, melody => Render(melody.Value, sampleRate));

    private static float[] Render(Note[] notes, int sampleRate)
    {
        var seconds = notes.Max(note => note.Start + note.Length * 6) + EchoDelay * 2;
        var samples = new double[(int)(seconds * sampleRate)];
        foreach (var note in notes)
        {
            AddNote(samples, note, 0, 1.0, sampleRate);
            AddNote(samples, note, EchoDelay, 0.2, sampleRate);
            AddNote(samples, note, EchoDelay * 2, 0.06, sampleRate);
        }
        var peak = samples.Max(Math.Abs);
        var loudest = notes.Max(note => note.Softness);
        return samples.Select(sample => (float)(sample / peak * PeakVolume * loudest)).ToArray();
    }

    private static void AddNote(double[] samples, Note note, double delay, double volume, int sampleRate)
    {
        var first = (int)((note.Start + delay) * sampleRate);
        var phase = 0.0;
        for (var index = first; index < samples.Length; index++)
        {
            var time = (double)(index - first) / sampleRate;
            // The pitch slides up into the note in the first moments: that is the "bloop".
            var frequency = note.Frequency * (1 - 0.16 * Math.Exp(-time / 0.018));
            phase += 2 * Math.PI * frequency / sampleRate;
            var attack = 1 - Math.Exp(-time / 0.005);
            var body = Math.Sin(phase) * Math.Exp(-time / note.Length);
            var wood = 0.12 * Math.Sin(phase * 4) * Math.Exp(-time / 0.025);
            samples[index] += volume * note.Softness * attack * (body + wood);
        }
    }
}
