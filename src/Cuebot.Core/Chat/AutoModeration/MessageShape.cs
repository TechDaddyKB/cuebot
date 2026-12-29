using System.Globalization;
using System.Text;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>
/// What a message is made of, for the rules about capitals, symbols and emotes. Emotes, links and @names count neither as
/// letters nor as symbols.
/// </summary>
internal readonly record struct MessageShape(int Letters, int Capitals, int Characters, int Symbols, int Emotes)
{
    /// <summary>Only letters of alphabets with small and capital letters are in <see cref="Letters"/>.</summary>
    public int CapitalPercent => Letters == 0 ? 0 : Capitals * 100 / Letters;

    public int SymbolPercent => Characters == 0 ? 0 : Symbols * 100 / Characters;

    /// <param name="emotes">Where the platform's and 7TV, BTTV and FFZ emotes are.</param>
    public static MessageShape Of(string message, IReadOnlyList<(int Start, int Length)> emotes)
    {
        var text = message.Length > ChatText.MaxLength ? message[..ChatText.MaxLength] : message;
        var rest = new StringBuilder(text);
        foreach (var (start, length) in emotes)
            for (var i = Math.Max(0, start); i < start + length && i < rest.Length; i++) rest[i] = ' ';

        int letters = 0, capitals = 0, characters = 0, symbols = 0, count = emotes.Count;
        foreach (var piece in rest.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (piece.Length > 1 && piece[0] == '@' || LinkFinder.Find(piece).Count > 0) continue;
            var parts = StringInfo.GetTextElementEnumerator(piece);
            while (parts.MoveNext())
            {
                var element = parts.GetTextElement();
                if (IsEmoji(element))
                {
                    count++;
                    continue;
                }
                var marks = 0;
                foreach (var rune in element.EnumerateRunes())
                {
                    if (ChatText.IsInvisible(rune)) continue;
                    if (ChatText.IsLooseMark(rune))
                    {
                        if (++marks > 2) symbols++;   // piled up; Vietnamese needs two
                        continue;
                    }
                    if (ChatText.IsMark(rune)) continue;
                    characters++;
                    if (!Rune.IsLetterOrDigit(rune)) symbols++;
                    else if (Rune.IsUpper(rune)) (letters, capitals) = (letters + 1, capitals + 1);
                    else if (Rune.IsLower(rune)) letters++;
                }
                if (marks > 2) characters += marks - 2;
            }
        }
        return new(letters, capitals, characters, symbols, count);
    }

    /// <summary>Signs of the older blocks that are pictures by themselves. The others there ("★", "☆", "♪") are symbols.</summary>
    private const string OldPictures = "☔☕♈♉♊♋♌♍♎♏♐♑♒♓♿⚓⚡⚪⚫⚽⚾⛄⛅⛎⛔⛪⛲⛳⛵⛺⛽✅✊✋✨❌❎❓❔❕❗❤➕➖➗➰➿⬛⬜⭐⭕";

    /// <summary>A family, a flag or a hand with a skin tone is one emoji.</summary>
    private static bool IsEmoji(string element)
    {
        foreach (var rune in element.EnumerateRunes())
            if (rune.Value is >= 0x1F000 and <= 0x1FAFF or 0x20E3 or 0xFE0F
                || rune.IsBmp && OldPictures.Contains((char)rune.Value)) return true;
        return false;
    }
}
