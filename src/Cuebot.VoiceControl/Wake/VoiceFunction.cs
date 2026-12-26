using System.Text.RegularExpressions;
using Cuebot.VoiceControl.Matching;

namespace Cuebot.VoiceControl.Wake;

/// <summary>What happened with a request.</summary>
/// <param name="Text">What to say.</param>
/// <param name="IsAnswer">The streamer asked for this text (read out whenever answers are); otherwise it only reports something done.</param>
/// <param name="Understood">False: this was not something that could be done ("no scene called…"), so the AI may still know.</param>
public sealed record VoiceReply(string Text, bool IsAnswer = false, bool Understood = true);

/// <summary>Something Cuebot can do after the wake word without any set-up.</summary>
/// <param name="Id">Stable id stored in voicecontrol.json.</param>
/// <param name="Phrases">What to say. <c>{…}</c> at the end stands for the rest of the sentence.</param>
/// <param name="Run">Does it; the text is what was said in place of <c>{…}</c>. Throws with a readable message.</param>
public sealed record VoiceFunction(string Id, string Title, string Help, IReadOnlyList<string> Phrases,
    Func<string, CancellationToken, Task<VoiceReply>> Run)
{
    /// <summary>What is about to happen, asked before it does ("Start the stream"); empty = just do it.</summary>
    public string Confirm { get; init; } = "";
}

/// <summary>Finds the function a request is about. Pure.</summary>
internal static partial class VoiceFunctionMatcher
{
    /// <summary>Stricter than voice commands: these are always on, so a near miss must not run one.</summary>
    private const double MostTolerance = 0.15;

    /// <param name="phrases">The function's phrases in use (the streamer may have changed them).</param>
    /// <returns>The best match over all functions, so "stop streaming" is never taken for "start streaming".</returns>
    public static (VoiceFunction Function, string Said)? Match(string request, IEnumerable<(VoiceFunction Function, IReadOnlyList<string> Phrases)> functions,
        double tolerance)
    {
        tolerance = Math.Min(tolerance, MostTolerance);
        (VoiceFunction Function, string Said)? best = null;
        var bestScore = (Similarity: 0.0, Length: 0);
        foreach (var (function, phrases) in functions)
        {
            foreach (var phrase in phrases)
            {
                var slot = Slot().Match(phrase);
                var words = slot.Success ? phrase[..slot.Index] : phrase;
                var match = PhraseMatcher.Match(words, slot.Success ? CommandLocation.Start : CommandLocation.Exact, request, tolerance);
                if (match is null || (slot.Success && match.Remainder.Length == 0)) continue;
                // Longer phrases first: "switch to scene {scene}" says more than "switch to {scene}".
                var score = (Similarity: slot.Success ? Math.Min(match.Similarity, 0.99) : match.Similarity, PhraseText.Normalize(words).Length);
                if (score.CompareTo(bestScore) <= 0) continue;
                bestScore = score;
                best = (function, slot.Success ? match.Remainder : "");
            }
        }
        return best;
    }

    /// <summary>
    /// The name in <paramref name="names"/> that was said: the same words, else one within a third of its letters, else the
    /// only one that contains it. Null when none, or when several fit equally.
    /// </summary>
    public static string? FindName(string said, IEnumerable<string> names)
    {
        var wanted = PhraseText.Normalize(said);
        var bare = Bare(wanted);
        if (bare.Length == 0) return null;
        var list = names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => (Name: n, Words: PhraseText.Normalize(n))).Where(n => n.Words.Length > 0).ToArray();
        if (list.FirstOrDefault(n => n.Words == wanted).Name is { } exact) return exact;
        var scored = list.Select(n => (n.Name, Score: Math.Max(PhraseMatcher.Score(n.Words, wanted, 0.34) ?? 0, PhraseMatcher.Score(Bare(n.Words), bare, 0.34) ?? 0)))
            .Where(n => n.Score > 0).OrderByDescending(n => n.Score).ToArray();
        if (scored.Length > 0) return scored.Length == 1 || scored[0].Score > scored[1].Score + 1e-9 ? scored[0].Name : null;
        var containing = list.Where(n => $" {n.Words} ".Contains($" {bare} ", StringComparison.Ordinal)).ToArray();
        return containing.Length == 1 ? containing[0].Name : null;
    }

    /// <summary>"the gaming scene" → "gaming": words people add around a name.</summary>
    private static string Bare(string normalized)
    {
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && words[0] is "the" or "my" or "a") words.RemoveAt(0);
        while (words.Count > 1 && words[^1] is "scene" or "action" or "source") words.RemoveAt(words.Count - 1);
        return string.Join(' ', words);
    }

    [GeneratedRegex(@"\{[^}]*\}\s*$")]
    private static partial Regex Slot();
}
