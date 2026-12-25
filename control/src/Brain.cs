using System.Text.RegularExpressions;

namespace PcControl;

// What Aya has learned about the user: short facts in plain text files the user can read and edit,
// in %APPDATA%\Aya\brain. Every AI that connects over MCP shares them.
public partial class Brain
{
    private const int LongestFact = 240;
    private const int ProfileLimit = 1600;

    // File name -> what belongs in it. The profile lists them in this order.
    public static readonly Dictionary<string, string> Topics = new()
    {
        ["about"] = "who the user is, their work and goals",
        ["preferences"] = "how the user likes things done",
        ["apps"] = "what the user calls their apps and how they use them",
        ["lessons"] = "mistakes to avoid next time",
    };

    private readonly string folder;

    public Brain(string? folder = null)
    {
        this.folder = folder
            ?? Environment.GetEnvironmentVariable("AYA_BRAIN")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aya", "brain");
    }

    // Returns the saved fact, or null when it was already known.
    public string? Remember(string topic, string fact)
    {
        if (!Topics.ContainsKey(topic)) throw new ArgumentException("topic must be one of: " + string.Join(", ", Topics.Keys));
        var text = Whitespace().Replace(fact, " ").Trim().TrimStart('-', '#', ' ');
        if (text.Length == 0) throw new ArgumentException("The fact is empty.");
        if (text.Length > LongestFact) throw new ArgumentException($"Keep a fact under {LongestFact} characters.");
        if (LooksSecret(text)) throw new ArgumentException("Not saved: passwords, keys and card numbers never go into Aya's memory.");
        return Locked(() =>
        {
            if (AllFacts().Any(known => Plain(known.Text) == Plain(text))) return null;
            Directory.CreateDirectory(folder);
            File.AppendAllText(FileOf(topic), $"- {text} ({DateTime.Now:yyyy-MM-dd}){Environment.NewLine}");
            return text;
        });
    }

    // The facts that share the most words with the question; all of them when it is empty.
    public List<Fact> Recall(string question)
    {
        var words = Words(question);
        var facts = Locked(AllFacts);
        if (words.Count == 0) return facts;
        return facts
            .Select(fact => (fact, matches: Words(fact.Topic + " " + fact.Text).Count(words.Contains)))
            .Where(scored => scored.matches > 0)
            .OrderByDescending(scored => scored.matches)
            .Select(scored => scored.fact)
            .Take(20)
            .ToList();
    }

    // Deletes a fact only when the text points at exactly one; otherwise returns the candidates.
    public (string? Forgotten, List<Fact> Candidates) Forget(string text)
    {
        return Locked(() =>
        {
            var wanted = Plain(text);
            if (wanted.Length == 0) throw new ArgumentException("Say which fact to forget.");
            var candidates = AllFacts().Where(fact => Plain(fact.Text).Contains(wanted)).ToList();
            var exact = candidates.Where(fact => Plain(fact.Text) == wanted).ToList();
            if (exact.Count == 1) candidates = exact;
            if (candidates.Count != 1) return ((string?)null, candidates);
            var fact = candidates[0];
            var lines = File.ReadAllLines(FileOf(fact.Topic)).ToList();
            lines.Remove(fact.Line);
            var newFile = FileOf(fact.Topic) + ".new";
            File.WriteAllLines(newFile, lines);
            File.Move(newFile, FileOf(fact.Topic), overwrite: true);
            return (fact.Text, candidates);
        });
    }

    // A short introduction for an AI that just connected. The newest facts win when space runs out.
    public string Profile()
    {
        var facts = Locked(AllFacts);
        var chosen = new HashSet<Fact>();
        var length = 0;
        foreach (var fact in Enumerable.Reverse(facts))
        {
            if (length + fact.Text.Length > ProfileLimit) break;
            length += fact.Text.Length + 3;
            chosen.Add(fact);
        }
        var sections = facts.Where(chosen.Contains)
            .GroupBy(fact => fact.Topic)
            .Select(group => $"{group.Key}:\n" + string.Join("\n", group.Select(fact => "- " + fact.Text)));
        return string.Join("\n", sections);
    }

    private List<Fact> AllFacts()
    {
        var facts = new List<Fact>();
        foreach (var topic in Topics.Keys)
        {
            if (!File.Exists(FileOf(topic))) continue;
            foreach (var line in File.ReadAllLines(FileOf(topic)))
            {
                if (!line.StartsWith("- ")) continue;
                facts.Add(new Fact(topic, SavedDate().Replace(line[2..], "").Trim(), line));
            }
        }
        return facts;
    }

    private string FileOf(string topic) => Path.Combine(folder, topic + ".md");

    // Several AIs can be connected at once, each with its own copy of this program.
    private static Result Locked<Result>(Func<Result> action)
    {
        using var mutex = new Mutex(false, "AyaBrain");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5))) throw new TimeoutException("Aya's memory is busy.");
        }
        catch (AbandonedMutexException)
        {
            // The previous owner crashed; the lock is ours now.
        }
        try
        {
            return action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static bool LooksSecret(string text) => SecretWord().IsMatch(text) || KeyShape().IsMatch(text) || CardNumber().IsMatch(text);

    private static string Plain(string text) => string.Join(' ', Words(text, keepSmall: true));

    private static readonly HashSet<string> SmallWords =
        ["the", "and", "for", "you", "are", "what", "how", "does", "user", "about", "with", "that", "this", "their", "they"];

    private static List<string> Words(string text, bool keepSmall = false) =>
        WordShape().Matches(text.ToLowerInvariant()).Select(match => match.Value)
            .Where(word => keepSmall || (word.Length > 2 && !SmallWords.Contains(word)))
            .ToList();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")]
    private static partial Regex WordShape();

    [GeneratedRegex(@" \(\d{4}-\d{2}-\d{2}\)\s*$")]
    private static partial Regex SavedDate();

    // "password is ...", "pin: ...", "api key = ..." but not "uses a password manager".
    [GeneratedRegex(@"\b(pass(word|code|phrase)?|pwd|pin|otp|cvv|secret|token|(api|access|private)[ _-]?key)\b\s*(is|are|:|=)", RegexOptions.IgnoreCase)]
    private static partial Regex SecretWord();

    [GeneratedRegex(@"\b(sk-|ghp_|gho_|github_pat_|figd_|xox[bp]-|AKIA|AIza|eyJ)[\w-]{8,}|-----BEGIN")]
    private static partial Regex KeyShape();

    [GeneratedRegex(@"\b(\d[ -]?){13,19}\b")]
    private static partial Regex CardNumber();
}

public record Fact(string Topic, string Text, string Line);
