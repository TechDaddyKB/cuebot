using Cuebot.VoiceControl.Matching;

namespace Cuebot.VoiceControl.Wake;

/// <summary>Finds the wake word in what was said, and the request that follows it. Pure.</summary>
internal static class WakeWord
{
    /// <summary>How recognisers write "Cuebot", which is no dictionary word.</summary>
    private static readonly string[] SoundsLikeCuebot = ["qbot", "cubot", "kubot", "cube bot", "queue bot", "q bott", "cue bought"];

    private static readonly string[] SoundsLikeOk = ["okay"];

    /// <summary>
    /// The best match of any phrase anywhere in the sentence, or null. Its remainder is the request; words before the
    /// wake word are not part of it ("so anyway, hey Cuebot, what time is it").
    /// </summary>
    public static PhraseMatch? Match(IEnumerable<string> phrases, string spoken, double tolerance)
    {
        PhraseMatch? best = null;
        foreach (var phrase in phrases.SelectMany(Spellings).Distinct(StringComparer.Ordinal))
        {
            // One word ("computer") must be exact unless it is long, or everyday words ("commuter") set it off.
            var allowed = phrase.Contains(' ') ? tolerance : Math.Min(tolerance, 0.1);
            if (PhraseMatcher.Match(phrase, CommandLocation.Anywhere, spoken, allowed) is { } m && (best is null || m.Similarity > best.Similarity))
                best = m;
        }
        return best;
    }

    /// <summary>The phrase as written, plus how recognisers may write it.</summary>
    internal static IEnumerable<string> Spellings(string phrase)
    {
        var normalized = PhraseText.Normalize(phrase).Replace("cue bot", "cuebot", StringComparison.Ordinal);
        if (normalized.Length == 0) yield break;
        foreach (var start in Variants(normalized, "ok ", SoundsLikeOk.Select(s => s + " ")))
            foreach (var spelling in Variants(start, "cuebot", SoundsLikeCuebot))
                yield return spelling;
    }

    private static IEnumerable<string> Variants(string text, string word, IEnumerable<string> others)
    {
        yield return text;
        if (!text.Contains(word, StringComparison.Ordinal)) yield break;
        foreach (var other in others) yield return text.Replace(word, other, StringComparison.Ordinal);
    }

    private static readonly string[][] Before = [["please"], ["and"], ["um"], ["uh"], ["can", "you"], ["could", "you"], ["would", "you"], ["will", "you"]];
    private static readonly string[][] After = [["for", "me"], ["thank", "you"], ["right", "now"], ["please"], ["thanks"], ["now"]];

    /// <summary>"Can you please start recording for me?" → "start recording": what is asked, without the politeness.</summary>
    public static string WithoutPoliteness(string request)
    {
        var words = PhraseText.Tokenize(request);
        var first = 0;
        var last = words.Count;
        while (Before.FirstOrDefault(p => first + p.Length < last && IsAt(p, first)) is { } polite) first += polite.Length;
        while (After.FirstOrDefault(p => last - p.Length > first && IsAt(p, last - p.Length)) is { } polite) last -= polite.Length;
        return last <= first ? request.Trim() : request[words[first].Start..words[last - 1].End].Trim().TrimEnd('.', '?', '!', ',');

        bool IsAt(string[] phrase, int start) => phrase.Select((word, i) => words[start + i].Normalized == word).All(same => same);
    }

    private static readonly HashSet<string> Yes = ["yes", "yeah", "yep", "yup", "sure", "ok", "okay", "confirm", "please", "absolutely", "correct"];
    private static readonly HashSet<string> No = ["no", "nope", "nah", "cancel", "stop", "dont", "never", "not", "wait"];

    /// <summary>A short yes or no; null for anything else (a sentence to viewers is no answer, nor is "say yes or no").</summary>
    public static bool? YesOrNo(string spoken)
    {
        var words = PhraseText.Tokenize(spoken).Select(t => t.Normalized).ToArray();
        if (words.Length is 0 or > 4) return null;
        var no = words.Any(No.Contains);
        var text = string.Join(' ', words);
        var yes = words.Any(Yes.Contains) || text is "do it" or "go ahead" or "go for it" or "do that";
        // "Yes, stop it" is neither: ask for a clear answer rather than guess.
        return yes == no ? null : yes;
    }
}
