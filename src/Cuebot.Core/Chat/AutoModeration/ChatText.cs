using System.Globalization;
using System.Text;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>Brings chat text into one plain form, so that styled, invisible and stacked characters hide nothing.</summary>
internal static class ChatText
{
    /// <summary>Only this much of a message is looked at. Every platform allows less.</summary>
    public const int MaxLength = 2000;

    /// <summary>
    /// Lower case; full-width and styled letters become plain ones; invisible characters and marks piled on a letter go.
    /// Accents stay: "año" and "ano" are different words.
    /// </summary>
    public static string Clean(string text)
    {
        if (text.Length > MaxLength) text = text[..MaxLength];
        var valid = new StringBuilder(text.Length);
        // Half a character becomes U+FFFD. Codes that are no character at all would make Normalize throw.
        foreach (var rune in text.EnumerateRunes())
            if ((rune.Value & 0xFFFE) != 0xFFFE && rune.Value is not (>= 0xFDD0 and <= 0xFDEF)) valid.Append(rune);
        var plain = valid.ToString().Normalize(NormalizationForm.FormKC);
        var result = new StringBuilder(plain.Length);
        foreach (var rune in plain.EnumerateRunes())
        {
            if (IsInvisible(rune) || IsLooseMark(rune)) continue;
            result.Append(Rune.ToLowerInvariant(Unboxed(rune)));
        }
        return result.ToString();
    }

    /// <summary>The words of a text cleaned with <see cref="Clean"/>: runs of letters, their marks and digits.</summary>
    public static List<string> Words(string clean)
    {
        var words = new List<string>();
        var start = -1;
        var i = 0;
        foreach (var rune in clean.EnumerateRunes())
        {
            if (IsWordRune(rune))
            {
                if (start < 0) start = i;
            }
            else if (start >= 0)
            {
                words.Add(clean[start..i]);
                start = -1;
            }
            i += rune.Utf16SequenceLength;
        }
        if (start >= 0) words.Add(clean[start..]);
        return words;
    }

    public static bool IsWordRune(Rune rune) => Rune.IsLetterOrDigit(rune) || IsMark(rune);

    /// <summary>A mark that belongs to a letter, as in Hindi, Thai or Arabic.</summary>
    public static bool IsMark(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// A mark for Latin, Greek or Cyrillic letters. After normalizing, the ones a real word needs are part of their letter;
    /// what is left was piled on.
    /// </summary>
    public static bool IsLooseMark(Rune rune) => rune.Value is >= 0x0300 and <= 0x036F or >= 0x0483 and <= 0x0489
        or >= 0x1AB0 and <= 0x1AFF or >= 0x1DC0 and <= 0x1DFF or >= 0x20D0 and <= 0x20FF or >= 0xFE20 and <= 0xFE2F;

    public static bool IsInvisible(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is >= 0xFE00 and <= 0xFE0F or 0x115F or 0x1160 or 0x180B or 0x180C or 0x180D or 0x2800 or 0x3164 or >= 0xE0100 and <= 0xE01EF;

    /// <summary>White letters in a black circle or box, which normalizing leaves alone.</summary>
    private static Rune Unboxed(Rune rune) => rune.Value switch
    {
        >= 0x1F150 and <= 0x1F169 => new Rune('a' + rune.Value - 0x1F150),
        >= 0x1F170 and <= 0x1F189 => new Rune('a' + rune.Value - 0x1F170),
        _ => rune,
    };

    /// <summary>Scripts written without spaces, where a word cannot be told from its neighbours.</summary>
    public static bool HasNoSpaces(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value is >= 0x0E00 and <= 0x0EFF or >= 0x1000 and <= 0x109F or >= 0x1780 and <= 0x17FF
                or >= 0x3040 and <= 0x30FF or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0x20000 and <= 0x3FFFF) return true;
        return false;
    }
}
