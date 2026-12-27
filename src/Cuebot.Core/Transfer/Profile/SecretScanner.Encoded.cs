using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile;

public sealed partial class SecretScanner
{
    // A JSON string may itself contain a serialized object, or a script may contain an encoded request.
    // Check one layer of each. Never recursively expand arbitrary data.
    private static readonly Regex Base64 = new(@"[A-Za-z0-9+/]{16,}={0,2}", Options);
    private static readonly Regex Escape = new("""\\(?:u[0-9a-fA-F]{4}|["\\/])""", Options);

    private void FindEncoded(string text, SecretTextKind kind, List<(int Start, int End, SecretReason Reason)> found)
    {
        if (text.Contains('\\') && (text.Contains("\\u", StringComparison.Ordinal) || text.Contains("\\\"", StringComparison.Ordinal) || text.Contains("\\/", StringComparison.Ordinal)))
        {
            var offsets = new List<(int Position, int Difference)>();
            var removed = 0;
            var decoded = Escape.Replace(text, match =>
            {
                offsets.Add((match.Index - removed, removed + match.Length - 1));
                removed += match.Length - 1;
                return match.Length == 2 ? match.Value[1..] : ((char)int.Parse(match.ValueSpan[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString();
            });
            var matches = new List<(int Start, int End, SecretReason Reason)>();
            FindKnown(decoded, matches);
            FindLikely(decoded, kind, matches);
            foreach (var match in matches)
                found.Add((Original(match.Start), Original(match.End), match.Reason));

            int Original(int position)
            {
                // Differences are positive, so this always finds an insertion point.
                var index = ~offsets.BinarySearch((position, 0));
                return position + (index == 0 ? 0 : offsets[index - 1].Difference);
            }
        }
        if (text.Length < 16) return;
        foreach (var match in Base64.EnumerateMatches(text.AsSpan()))
        {
            var block = text.AsSpan(match.Index, match.Length);
            if (block.Length % 4 != 0 || block.Length > 1_048_576) continue;
            var bytes = new byte[block.Length / 4 * 3];
            if (!Convert.TryFromBase64Chars(block, bytes, out var length)) continue;
            var data = bytes.AsSpan(0, length);
            if (data.IndexOfAny((byte)'{', (byte)'[', (byte)':') < 0) continue;
            var decoded = Encoding.UTF8.GetString(data);
            var matches = new List<(int, int, SecretReason)>();
            FindKnown(decoded, matches);
            FindLikely(decoded, SecretTextKind.Plain, matches);
            if (matches.Count > 0) found.Add((match.Index, match.Index + match.Length, matches[0].Item3));
        }
    }
}
