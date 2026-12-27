using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>What a text is, which decides how strictly it is searched.</summary>
public enum SecretTextKind
{
    /// <summary>Chat text, names, request bodies: words around a "=" or ":" are read as name and value.</summary>
    Plain,

    /// <summary>A web address, also when it is written without its scheme.</summary>
    Address,

    /// <summary>HTML, CSS or script: only quoted values are read as values.</summary>
    Code,
}

/// <summary>
/// Finds what is likely a login, key or private link in text and puts <c>[[redacted:n]]</c> in its place. It searches for
/// the secrets it was given, the well-known forms of keys, web addresses with logins or random parts in them, and values
/// whose name says they are secret. It can miss a secret without any of these signs, so text it passed still needs the
/// streamer's eye before it is shared.
/// </summary>
public sealed partial class SecretScanner
{
    private const string Marker = "[[redacted:", OldMarker = "[[redacted-text:";
    private const int ShortSecret = 6, WordSecret = 12, RandomLength = 16;
    private const RegexOptions Options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

    // Linear-time expressions: the text can come from a hostile file.
    private static readonly Regex Shapes = new(
        @"https?://(?:[a-z]+\.)?discord(?:app)?\.com/api/(?:v[0-9]+/)?webhooks/[^\s""'<>]+"
        + @"|https?://hooks\.slack\.com/[^\s""'<>]+|https?://maker\.ifttt\.com/[^\s""'<>]+"
        + @"|https?://(?:www\.)?(?:streamlabs\.com/(?:alert-box|widgets|dashboard)|streamelements\.com/overlay)/[^\s""'<>]+"
        + @"|\beyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}(?:\.[A-Za-z0-9_\-]*)?"
        + @"|-----BEGIN [A-Z ]*PRIVATE KEY-----[A-Za-z0-9+/=\s\\]*(?:-----END [A-Z ]*PRIVATE KEY-----)?"
        + @"|\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|(?:AKIA|ASIA)[A-Z0-9]{16}\b|AIza[A-Za-z0-9_\-]{30,}|xox[a-z]-[A-Za-z0-9\-]{10,}"
        + @"|sk-[A-Za-z0-9_\-]{20,}|[srp]k_(?:live|test)_[A-Za-z0-9]{10,}|live_[0-9]{5,}_[A-Za-z0-9]{10,}|[MNO][A-Za-z0-9_\-]{23,27}\.[A-Za-z0-9_\-]{6}\.[A-Za-z0-9_\-]{27,})",
        Options);

    private static readonly Regex Schemed = new(@"\b(?:(?:bearer|basic|bot)[ \t]+|oauth:)[A-Za-z0-9_\-+/=.~]{16,}", Options | RegexOptions.IgnoreCase);

    private const string AddressEnd = " \t\r\n\"'<>`", ValueEnd = " \t\r\n\"'&,;<>", FolderEnd = "\\/:*?\"<>|\r\n";

    /// <summary>Hosts whose addresses have random-looking parts that are public.</summary>
    private static readonly string[] PublicHosts =
        ["discord.gg", "discord.com", "instagram.com", "x.com", "twitter.com", "bsky.app", "tiktok.com", "twitch.tv", "jtvnw.net", "youtube.com", "ytimg.com", "youtu.be", "ggpht.com", "googleusercontent.com", "discordapp.com", "discordapp.net", "jsdelivr.net", "cdnjs.cloudflare.com", "unpkg.com", "giphy.com", "imgur.com", "7tv.app", "betterttv.net", "fonts.gstatic.com"];

    private static readonly string[] PublicHeaders = ["Accept", "Accept-Language", "Accept-Encoding", "Content-Type", "User-Agent", "Cache-Control"];

    private readonly HashSet<string> _whole = new(StringComparer.Ordinal);
    private readonly List<(string Text, bool Word, SecretReason Reason)> _known = [];
    private readonly SearchValues<string>? _any;

    /// <param name="known">Secrets of the same source. They are only kept to search for them.</param>
    /// <param name="links">Ids that make a private link when they are part of an address.</param>
    public SecretScanner(IEnumerable<string>? known = null, IEnumerable<string>? links = null)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in known ?? [])
        {
            var secret = raw.Trim();
            if (secret.Length == 0 || !seen.Add(secret)) continue;
            _whole.Add(secret);
            if (secret.Length < ShortSecret) continue;   // too short to look for inside other text
            foreach (var form in Forms(secret)) _known.Add((form, form.Length < WordSecret, SecretReason.KnownSecret));
        }
        foreach (var link in links ?? [])
            if (seen.Add(link)) _known.Add((link, false, SecretReason.WebhookLink));
        _known.Sort((a, b) => b.Text.Length.CompareTo(a.Text.Length));
        if (_known.Count > 0) _any = SearchValues.Create([.. _known.Select(k => k.Text).Distinct(StringComparer.OrdinalIgnoreCase)], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="text"/> with likely secrets replaced; the same object when there are none.
    /// <paramref name="number"/> is called for each and gives the number of its marker.
    /// </summary>
    public string Clean(string text, SecretTextKind kind, Func<SecretReason, int> number)
    {
        if (text.Length == 0) return text;
        if (_whole.Contains(text.Trim())) return Mark(number(SecretReason.KnownSecret));
        var found = new List<(int Start, int End, SecretReason Reason)>();
        FindKnown(text, found);
        FindEncoded(text, kind, found);
        if (text.Length >= 5) FindLikely(text, kind, found);
        FindUserFolders(text, found);
        return Replace(text, found, number);
    }

    /// <summary>The value of a header, variable or similar called <paramref name="name"/>.</summary>
    public string CleanNamed(string name, string value, bool isHeader, Func<SecretReason, int> number)
    {
        var secret = isHeader ? !PublicHeaders.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase) : SecretNames.SoundsSecret(name);
        if (secret && value.Trim().Length > 0 && !IsVariable(AfterScheme(value))) return Mark(number(isHeader ? SecretReason.Header : SecretReason.FieldName));
        return Clean(value, SecretTextKind.Plain, number);
    }

    /// <summary>For names of viewers: short secrets count only when they match the whole name.</summary>
    internal bool HasKnown(string text) =>
        _whole.Contains(text) || text.Length >= ShortSecret && _any is not null && text.AsSpan().ContainsAny(_any)
        && _known.Exists(k => text.Contains(k.Text, StringComparison.OrdinalIgnoreCase));

    internal static string Mark(int number) => string.Create(CultureInfo.InvariantCulture, $"{Marker}{number}]]");

    /// <summary>At least 16 letters and digits that change between kinds as no words do.</summary>
    internal static bool LooksRandom(ReadOnlySpan<char> text)
    {
        if (text.Length < RandomLength || Guid.TryParse(text, out _)) return false;
        int runs = 0, letters = 0, digits = 0, last = 0;
        foreach (var c in text)
        {
            var kind = char.IsAsciiLetterLower(c) ? 1 : char.IsAsciiLetterUpper(c) ? 2 : char.IsAsciiDigit(c) ? 3 : c is '-' or '_' or '.' or '~' or '+' or '=' or '%' ? 0 : -1;
            if (kind < 0) return false;
            if (kind == 3) digits++;
            else if (kind != 0) letters++;
            // A capital before small letters starts a word with them.
            if (kind != 0 && kind != last && !(kind == 1 && last == 2)) runs++;
            last = kind;
        }
        return letters > 0 && letters + digits >= RandomLength && (digits >= 2 || runs >= 6) && (letters + digits) < 3.3 * runs;
    }

    public override string ToString() => nameof(SecretScanner);

    private static IEnumerable<string> Forms(string secret) => new[]
    {
        secret, Uri.EscapeDataString(secret), Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)).TrimEnd('='),
        System.Text.Json.JsonEncodedText.Encode(secret).ToString(), System.Net.WebUtility.HtmlEncode(secret),
    }.Distinct(StringComparer.Ordinal);

    private void FindKnown(string text, List<(int, int, SecretReason)> found)
    {
        if (_any is null || !text.AsSpan().ContainsAny(_any)) return;
        foreach (var (secret, word, reason) in _known)
        {
            for (var at = 0; (at = text.IndexOf(secret, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += secret.Length)
                if (!word || (!Joined(text, at - 1, at) && !Joined(text, at + secret.Length - 1, at + secret.Length))) found.Add((at, at + secret.Length, reason));
        }
    }

    /// <summary>Both places are letters or digits: the secret is only a part of a longer word.</summary>
    private static bool Joined(string text, int left, int right) =>
        left >= 0 && right < text.Length && char.IsLetterOrDigit(text[left]) && char.IsLetterOrDigit(text[right]);

    private static void FindLikely(string text, SecretTextKind kind, List<(int, int, SecretReason)> found)
    {
        foreach (Match m in Shapes.Matches(text)) found.Add((m.Index, m.Index + m.Length, SecretReason.Pattern));
        foreach (Match m in Schemed.Matches(text))
        {
            var value = m.Index + m.ValueSpan.IndexOfAny(" \t:") + 1;
            while (text[value] is ' ' or '\t') value++;
            if (LooksRandom(text.AsSpan(value, m.Index + m.Length - value))) found.Add((value, m.Index + m.Length, SecretReason.Pattern));
        }
        if (!FindAddresses(text, found) && kind == SecretTextKind.Address) FindInAddress(text, 0, text.Length, found);
        FindNamed(text, kind, found);
    }

    private static bool FindAddresses(string text, List<(int, int, SecretReason)> found)
    {
        var done = 0;
        for (int at; done < text.Length && (at = text.IndexOf("://", done, StringComparison.Ordinal)) >= 0;)
        {
            var start = at;
            while (start > done && (char.IsAsciiLetterOrDigit(text[start - 1]) || text[start - 1] is '+' or '-' or '.')) start--;
            var end = IndexOfAny(text, AddressEnd, at + 3, text.Length);
            if (start < at) FindInAddress(text, start, end, found);
            done = end;
        }
        return done > 0;
    }

    /// <summary>Values next to a name that sounds secret: <c>name = "value"</c>, <c>"name": "value"</c>, <c>name=value</c>, <c>("name", "value")</c>.</summary>
    private static void FindNamed(string text, SecretTextKind kind, List<(int, int, SecretReason)> found)
    {
        for (var at = 0; (at = IndexOfAny(text, "=:,", at, text.Length)) < text.Length;)
        {
            var sign = text[at];
            var name = at;
            if (at + 1 < text.Length && text[at + 1] is '=' or '>') at++;
            var value = ++at;
            while (name > 0 && text[name - 1] is ' ' or '\t') name--;
            if (name > 0 && text[name - 1] is '"' or '\'') name--;
            if (name > 0 && text[name - 1] == '\\') name--;
            var nameEnd = name;
            while (name > 0 && nameEnd - name <= 200 && (char.IsAsciiLetterOrDigit(text[name - 1]) || text[name - 1] is '_' or '-' or '.')) name--;
            if (!SecretNames.SoundsSecret(text[name..nameEnd])) continue;

            while (value < text.Length && text[value] is ' ' or '\t') value++;
            if (value < text.Length && text[value] == '\\') value++;
            int end;
            if (value < text.Length && text[value] is '"' or '\'')
            {
                var escaped = value > 0 && text[value - 1] == '\\';
                var quote = text[value++];
                end = IndexOfAny(text, quote == '"' ? "\"\\\r\n" : "'\\\r\n", value, text.Length);
                while (!escaped && end + 1 < text.Length && text[end] == '\\')
                    end = IndexOfAny(text, quote == '"' ? "\"\\\r\n" : "'\\\r\n", end + 2, text.Length);
                if (end == value) continue;
            }
            else
            {
                if (kind == SecretTextKind.Code || sign == ',') continue;
                end = IndexOfAny(text, ValueEnd, value, text.Length);
                // Without quotes "password: please" is a sentence.
                if (end == value || (sign == ':' && !text.AsSpan(value, end - value).ContainsAnyInRange('0', '9'))) continue;
            }
            if (!IsVariable(AfterScheme(text[value..end]))) found.Add((value, end, SecretReason.FieldName));
            at = end;
        }
    }

    private static void FindInAddress(string text, int start, int end, List<(int, int, SecretReason)> found)
    {
        var scheme = text.IndexOf("://", start, end - start, StringComparison.Ordinal);
        var host = scheme < 0 ? start : scheme + 3;
        var path = IndexOfAny(text, "/?#", host, end);
        var login = text.LastIndexOf('@', path - 1 < host ? host : path - 1, path - 1 < host ? 0 : path - host);
        if (login > host)
        {
            if (!IsVariable(text[host..login])) found.Add((host, login, SecretReason.Login));
            host = login + 1;
        }
        var port = text.IndexOf(':', host, path - host);
        var name = text[host..(port < 0 ? path : port)];
        var isPublic = Array.Exists(PublicHosts, h => name.EndsWith(h, StringComparison.OrdinalIgnoreCase) && (name.Length == h.Length || name[^(h.Length + 1)] == '.'));

        for (var at = path; at < end;)
        {
            var next = IndexOfAny(text, "/?#&;", at + 1, end);
            var part = at + 1;
            var equals = text.IndexOf('=', part, next - part);
            var value = equals < 0 ? part : equals + 1;
            if (next > value && !IsVariable(text[value..next]))
            {
                if (equals > 0 && PrivateParameter(text[part..equals])) found.Add((value, next, SecretReason.FieldName));
                else if (!isPublic && LooksRandom(text.AsSpan(value, next - value)) && !IsFileName(text.AsSpan(value, next - value))) found.Add((value, next, SecretReason.Address));
            }
            at = next;
        }
    }

    private static bool PrivateParameter(string name)
    {
        name = Uri.UnescapeDataString(name);
        return SecretNames.SoundsSecret(name) || name.Equals("code", StringComparison.OrdinalIgnoreCase) || name.Equals("pass", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsFileName(ReadOnlySpan<char> part)
    {
        var dot = part.LastIndexOf('.');
        return dot > 0 && part.Length - dot is >= 3 and <= 6 && !part[(dot + 1)..].ContainsAnyExceptInRange('a', 'z');
    }

    private static int IndexOfAny(string text, string chars, int from, int end)
    {
        var at = from >= end ? -1 : text.AsSpan(from, end - from).IndexOfAny(chars);
        return at < 0 ? end : from + at;
    }

    /// <summary>A text code of the other bot, filled in when it runs, or a marker: nothing secret in the text itself.</summary>
    internal static bool IsPlaceholder(string text) => IsVariable(AfterScheme(text));

    private static bool IsVariable(string value) =>
        value.StartsWith(Marker, StringComparison.Ordinal) || (value.Length > 1 && value[0] == '$' && value.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c == '_'));

    private static string AfterScheme(string value)
    {
        value = value.Trim();
        var space = value.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 && value[..space].All(char.IsAsciiLetter) ? value[(space + 1)..].Trim() : value;
    }

    /// <summary>The Windows account name in a path is private too. The path keeps its meaning on the same PC.</summary>
    private static void FindUserFolders(string text, List<(int, int, SecretReason)> found)
    {
        for (var at = 0; (at = text.IndexOf("Users", at, StringComparison.OrdinalIgnoreCase)) >= 0;)
        {
            var start = at;
            at += "Users".Length;
            while (start > 0 && text[start - 1] is '\\' or '/') start--;
            if (start == at - "Users".Length || start < 2 || text[start - 1] != ':' || !char.IsAsciiLetter(text[start - 2])) continue;
            var name = at;
            while (name < text.Length && text[name] is '\\' or '/') name++;
            var end = IndexOfAny(text, FolderEnd, name, text.Length);
            if (name > at && end > name && text[name..end] is not ("Public" or "Default")) found.Add((start - 2, end, UserFolderReason));
            at = name;
        }
    }

    private const SecretReason UserFolderReason = (SecretReason)(-1);

    private static string Replace(string text, List<(int Start, int End, SecretReason Reason)> found, Func<SecretReason, int> number)
    {
        if (found.Count == 0) return Neutral(text);
        found.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        var result = new StringBuilder(text.Length);
        var done = 0;
        for (var i = 0; i < found.Count;)
        {
            var (start, end, reason) = found[i];
            for (i++; i < found.Count && found[i].Start < end; i++)
            {
                end = Math.Max(end, found[i].End);
                if (reason == UserFolderReason) reason = found[i].Reason;
            }
            result.Append(Neutral(text[done..start])).Append(reason == UserFolderReason ? "%USERPROFILE%" : Mark(number(reason)));
            done = end;
        }
        return result.Append(Neutral(text[done..])).ToString();
    }

    /// <summary>Text that already looks like a marker must not pass for one.</summary>
    private static string Neutral(string text) => text.Contains(Marker, StringComparison.Ordinal) ? text.Replace(Marker, OldMarker, StringComparison.Ordinal) : text;
}
