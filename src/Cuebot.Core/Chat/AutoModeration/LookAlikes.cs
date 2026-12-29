using System.Text;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>Letters and signs people use in place of a Latin letter.</summary>
internal static class LookAlikes
{
    // Pairs: the character, then the letter it looks like. All lower case, as after ChatText.Clean.
    private const string OtherScripts = "аaеeоoрpсcуyхxіiјjѕsһhԁdԛqԝwкkмmтtвbнhгrпnґr" + "αaοoρpνvτtυuιiκkεeχxηnβbγyωwσo";
    private const string OddLatin = "ɑaɡgıiʟlɪiɴnʀrʏyʙbʜhᴀaᴄcᴅdᴇeꜰfɢgᴊjᴋkᴍmᴏoᴘpꜱsᴛtᴜuᴠvᴡwᴢz";

    private static readonly Dictionary<char, char> Scripts = Pairs(OtherScripts);
    private static readonly Dictionary<char, char> Latin = Pairs(OddLatin);

    private static Dictionary<char, char> Pairs(string text)
    {
        var result = new Dictionary<char, char>();
        for (var i = 0; i + 1 < text.Length; i += 2) result[text[i]] = text[i + 1];
        return result;
    }

    /// <summary>
    /// The word in Latin letters, or null when it is an honest word. Cyrillic and Greek letters count only in a word that
    /// also has Latin ones, so Russian and Greek are left alone.
    /// </summary>
    public static string? Unmask(string word)
    {
        var latin = word.Any(c => c is >= 'a' and <= 'z');
        return Map(word, c => Latin.TryGetValue(c, out var odd) ? odd : latin && Scripts.TryGetValue(c, out var other) ? other : c);
    }

    /// <summary>An entry of the list as <see cref="Unmask"/> would write it, or null when that is the same.</summary>
    public static string? UnmaskEntry(string entry) =>
        Map(entry, c => Latin.TryGetValue(c, out var odd) ? odd : Scripts.GetValueOrDefault(c, c));

    private static string? Map(string word, Func<char, char> map)
    {
        var result = string.Create(word.Length, (word, map), static (span, s) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = s.map(s.word[i]);
        });
        return result == word ? null : result;
    }

    /// <summary>
    /// A piece of text between spaces with digits and signs read as letters ("sh1t", "a$$"), in the ways it can be read.
    /// Empty when it is more likely a number, a model name or somebody's @name.
    /// </summary>
    public static IEnumerable<string> ReadDigits(string piece)
    {
        var at = piece.Length > 0 && piece[0] == '@' ? 1 : 0;
        if (at == 1 && piece.Length > 3) piece = piece[1..];   // a name: only what comes after the @ counts
        piece = piece.TrimStart('!', '(', '"', '\'');
        var end = piece.Length;
        while (end > 0 && !(char.IsLetterOrDigit(piece[end - 1]) || piece[end - 1] == '$')) end--;
        piece = piece[..end];
        int letters = 0, digits = 0, signs = 0;
        foreach (var c in piece)
        {
            if (c is '$' or '@' or '!' or '€') signs++;
            else if (char.IsDigit(c)) digits++;
            else if (char.IsLetter(c)) letters++;
        }
        if (letters == 0 || digits + signs == 0 || digits >= letters) yield break;
        yield return Read(piece, 'i');
        if (piece.Contains('1')) yield return Read(piece, 'l');
    }

    private static string Read(string piece, char one)
    {
        var result = new StringBuilder(piece.Length);
        foreach (var c in piece)
            result.Append(c switch
            {
                '0' => 'o', '1' => one, '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '8' => 'b',
                '$' => 's', '@' => 'a', '!' => 'i', '€' => 'e', _ => c,
            });
        return result.ToString();
    }
}
