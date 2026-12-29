using System.Text;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>A message cut into words, with the other ways each word can be read.</summary>
internal sealed class MessageWords
{
    /// <summary>One way to read the word at <see cref="Index"/>. <see cref="Unmasked"/>: it mixed alphabets.</summary>
    internal readonly record struct Reading(string Text, int Index, bool Unmasked);

    private MessageWords(string text, List<string> words, List<Reading> readings)
    {
        (Text, Words, Readings) = (text, words, readings);
        var joined = new StringBuilder();
        foreach (var r in readings) joined.Append(r.Text).Append('\n');
        Joined = joined.ToString();
    }

    public string Text { get; }
    public List<string> Words { get; }
    public List<Reading> Readings { get; }

    /// <summary>Every reading in one string, to rule an entry out quickly.</summary>
    public string Joined { get; }

    private ILookup<int, string>? _at;

    /// <summary>The ways to read the word at a place.</summary>
    public IEnumerable<string> At(int index) => (_at ??= Readings.ToLookup(r => r.Index, r => r.Text))[index];

    /// <param name="tricks">Also read look-alike letters, digits as letters, stretched and spaced-out words.</param>
    public static MessageWords Of(string message, bool tricks)
    {
        var text = ChatText.Clean(message);
        var words = ChatText.Words(text);
        var readings = new List<Reading>(words.Count);
        for (var i = 0; i < words.Count; i++) readings.Add(new(words[i], i, false));
        if (!tricks) return new(text, words, readings);

        for (var i = 0; i < words.Count; i++)
        {
            Shortened(readings, words[i], i, false);
            if (LookAlikes.Unmask(words[i]) is { } plain) Add(readings, plain, i, true);
        }
        SpacedOut(readings, words);
        var index = 0;
        foreach (var piece in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var read in LookAlikes.ReadDigits(piece))
                foreach (var word in ChatText.Words(read)) Add(readings, word, Math.Min(index, words.Count - 1), false);
            index += ChatText.Words(piece).Count;
        }
        return new(text, words, readings);
    }

    private static void Add(List<Reading> readings, string word, int index, bool unmasked)
    {
        readings.Add(new(word, Math.Max(0, index), unmasked));
        Shortened(readings, word, index, unmasked);
    }

    /// <summary>"asssshoooole": each letter that comes three times or more is read once and twice.</summary>
    private static void Shortened(List<Reading> readings, string word, int index, bool unmasked)
    {
        var long_ = new List<(int Start, int Length)>();
        for (int i = 0, run; i < word.Length; i += run)
        {
            run = 1;
            while (i + run < word.Length && word[i + run] == word[i]) run++;
            if (run >= 3 && !char.IsDigit(word[i])) long_.Add((i, run));
        }
        if (long_.Count == 0) return;
        // With many stretched letters: all of them once, and all of them twice.
        var ways = long_.Count <= 3 ? Enumerable.Range(0, 1 << long_.Count) : [0, ~0];
        foreach (var way in ways)
        {
            var result = new StringBuilder(word.Length);
            var at = 0;
            for (var i = 0; i < long_.Count; i++)
            {
                result.Append(word, at, long_[i].Start - at).Append(word[long_[i].Start], (way >> Math.Min(i, 31) & 1) + 1);
                at = long_[i].Start + long_[i].Length;
            }
            readings.Add(new(result.Append(word, at, word.Length - at).ToString(), Math.Max(0, index), unmasked));
        }
    }

    /// <summary>"w o r d" and "w.o.r.d": three or more single letters in a row are one word.</summary>
    private static void SpacedOut(List<Reading> readings, List<string> words)
    {
        for (var i = 0; i < words.Count; i++)
        {
            var end = i;
            while (end < words.Count && words[end].Length == 1 && char.IsLetter(words[end][0])) end++;
            if (end - i >= 3)
            {
                var word = string.Concat(words.Skip(i).Take(end - i));
                Add(readings, word, i, false);
                if (LookAlikes.Unmask(word) is { } plain) Add(readings, plain, i, true);
            }
            i = Math.Max(i, end);
        }
    }
}

/// <summary>
/// The streamer's words and phrases, one per entry. An entry is a whole word ("ass" is not in "class"); <c>*</c> stands for
/// any letters ("*word*" is found inside others). In scripts without spaces an entry is always found inside. No regular
/// expressions, so the time it takes grows only with the list and the message.
/// </summary>
internal sealed class WordList
{
    public const int MaxEntries = 2000;
    public const int MaxEntryLength = 100;

    private sealed record Pattern(string Entry, string[][] Words, string[] Required);

    private readonly Dictionary<string, string> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _unmasked = new(StringComparer.Ordinal);
    private readonly List<Pattern> _patterns = [];
    private readonly List<(string Entry, string Text)> _signs = [];

    public WordList(IEnumerable<string>? entries)
    {
        foreach (var entry in (entries ?? []).Select(e => e?.Trim() ?? "").Where(e => e.Length is > 0 and <= MaxEntryLength).Take(MaxEntries)) Add(entry);
    }

    public bool IsEmpty => _words.Count + _patterns.Count + _signs.Count == 0;

    private void Add(string entry)
    {
        var words = ChatText.Words(ChatText.Clean(entry.Replace(Star, ' ')).Replace('*', Star))
            .Select(w => ChatText.HasNoSpaces(w) ? Star + w.Trim(Star) + Star : w).ToArray();
        if (words.All(w => w.Trim(Star).Length == 0))
        {
            var sign = ChatText.Clean(entry).Replace("*", "").Trim();   // an emoji, or a sign by itself
            if (sign.Length > 0 && words.Length == 0) _signs.Add((entry, sign));
            return;
        }
        if (words is [var word] && !word.Contains(Star))
        {
            _words.TryAdd(word, entry);
            if (LookAlikes.UnmaskEntry(word) is { } plain) _unmasked.TryAdd(plain, entry);
            return;
        }
        var parts = words.Select(w => w.Split(Star)).ToArray();
        var required = parts.SelectMany(w => w).Where(w => w.Length > 0).Distinct(StringComparer.Ordinal).OrderByDescending(w => w.Length).ToArray();
        _patterns.Add(new(entry, parts, required));
    }

    /// <summary>Stands for "any letters". It counts as a letter, and cleaning turns a real one into "a", so no message has it.</summary>
    private const char Star = 'ª';

    /// <summary>The first entry found in the message, or null.</summary>
    /// <param name="allowed">Words that count as harmless (<see cref="Cover"/>).</param>
    public string? Find(MessageWords message, HashSet<int>? allowed = null)
    {
        foreach (var r in message.Readings)
        {
            if (allowed?.Contains(r.Index) == true) continue;
            if (_words.TryGetValue(r.Text, out var entry) || r.Unmasked && _unmasked.TryGetValue(r.Text, out entry)) return entry;
        }
        foreach (var pattern in _patterns)
            if (Places(pattern, message, allowed).Any()) return pattern.Entry;
        foreach (var (entry, sign) in _signs)
            if (message.Text.Contains(sign, StringComparison.Ordinal)) return entry;
        return null;
    }

    /// <summary>The words of the message that belong to an entry of this list.</summary>
    public HashSet<int>? Cover(MessageWords message)
    {
        if (IsEmpty) return null;
        var found = new HashSet<int>();
        for (var i = 0; i < message.Words.Count; i++)
            if (_words.ContainsKey(message.Words[i])) found.Add(i);
        foreach (var pattern in _patterns)
            foreach (var start in Places(pattern, message, null))
                for (var i = 0; i < pattern.Words.Length; i++) found.Add(start + i);
        return found;
    }

    private static IEnumerable<int> Places(Pattern pattern, MessageWords message, HashSet<int>? allowed)
    {
        foreach (var part in pattern.Required)
            if (!message.Joined.Contains(part, StringComparison.Ordinal)) yield break;
        if (pattern.Words is [var single])
        {
            foreach (var r in message.Readings)
                if (allowed?.Contains(r.Index) != true && Matches(single, r.Text)) yield return r.Index;
            yield break;
        }
        for (var start = 0; start + pattern.Words.Length <= message.Words.Count; start++)
        {
            var i = 0;
            while (i < pattern.Words.Length && allowed?.Contains(start + i) != true && message.At(start + i).Any(w => Matches(pattern.Words[i], w))) i++;
            if (i == pattern.Words.Length) yield return start;
        }
    }

    /// <summary>Compares a word with one that may have stars, going through it once.</summary>
    private static bool Matches(string[] parts, string word)
    {
        if (parts.Length == 1) return parts[0] == word;
        if (word.Length < parts[0].Length + parts[^1].Length
            || !word.StartsWith(parts[0], StringComparison.Ordinal) || !word.EndsWith(parts[^1], StringComparison.Ordinal)) return false;
        var at = parts[0].Length;
        var end = word.Length - parts[^1].Length;
        for (var i = 1; i < parts.Length - 1; i++)
        {
            var found = word.IndexOf(parts[i], at, StringComparison.Ordinal);
            if (found < 0 || found + parts[i].Length > end) return false;
            at = found + parts[i].Length;
        }
        return at <= end;
    }
}
