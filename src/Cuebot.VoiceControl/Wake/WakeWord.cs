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

    /// <summary>"Can you please start recording for me?" → "start recording": what is asked, without the politeness.</summary>
    public static string WithoutPoliteness(string request)
    {
        var words = PhraseText.Tokenize(request);
        var first = 0;
        var last = words.Count;
        bool Starts(params string[] w) => first + w.Length < last && w.Select((x, i) => words[first + i].Normalized == x).All(x => x);
        bool Ends(params string[] w) => last - w.Length > first && w.Select((x, i) => words[last - w.Length + i].Normalized == x).All(x => x);
        while (true)
        {
            if (Starts("please") || Starts("and") || Starts("um") || Starts("uh")) first++;
            else if (Starts("can", "you") || Starts("could", "you") || Starts("would", "you") || Starts("will", "you")) first += 2;
            else break;
        }
        while (true)
        {
            if (Ends("for", "me") || Ends("thank", "you") || Ends("right", "now")) last -= 2;
            else if (Ends("please") || Ends("thanks") || Ends("now")) last--;
            else break;
        }
        return last <= first ? request.Trim() : request[words[first].Start..words[last - 1].End].Trim().TrimEnd('.', '?', '!', ',');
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
