using System.Text;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>A web address in a message.</summary>
/// <param name="Host">Without "www.".</param>
/// <param name="Path">From the first slash; empty when there is none.</param>
internal readonly record struct FoundLink(string Host, string Path)
{
    public override string ToString() => Host + Path;
}

/// <summary>
/// Finds web addresses, also without "https://". A dot alone is not enough: "file.txt", "1.5" and a forgotten space after a
/// full stop ("nice.it was") are no links.
/// </summary>
internal static class LinkFinder
{
    /// <summary>Endings that make a link of "name.ending" by themselves. Left out: endings that are words in chat (it, is, me, so, de, live...).</summary>
    private static readonly HashSet<string> SureEndings = new(StringComparer.Ordinal)
    {
        "com", "net", "org", "edu", "gov", "biz", "info", "xyz", "tv", "gg", "io", "ai", "ly", "gl", "ws", "cc", "su", "ru", "uk", "cn", "jp", "nl", "pw", "tk",
        "app", "dev", "site", "online", "store", "shop", "website", "link", "click", "club",
    };

    /// <summary>Longer endings that count when something follows the slash. So do all endings of two letters.</summary>
    private static readonly HashSet<string> EndingsWithPath = new(StringComparer.Ordinal)
    {
        "live", "fun", "top", "pro", "vip", "space", "world", "today", "life", "art", "page", "blog", "news", "zone", "video", "tube", "bet", "casino",
        "porn", "sex", "xxx", "cam", "cloud", "tech", "one", "host", "center", "social", "network", "media", "studio", "team", "gift", "win",
        "stream", "games", "chat", "lol", "wtf", "ninja",
    };

    /// <summary>Second parts of a country's ending: "example.com.br".</summary>
    private static readonly HashSet<string> SecondParts = new(StringComparer.Ordinal) { "com", "net", "org", "co", "gov", "edu" };

    private static readonly string[] WrittenDots = ["(dot)", "[dot]", "{dot}", "(.)", "[.]", "{.}"];

    public static IReadOnlyList<FoundLink> Find(string message) => FindIn(ChatText.Clean(message));

    /// <param name="clean">From <see cref="ChatText.Clean"/>.</param>
    public static IReadOnlyList<FoundLink> FindIn(string clean)
    {
        var text = clean.Replace('。', '.').Replace('\\', '/').Replace(',', ' ').Replace(';', ' ');
        foreach (var dot in WrittenDots) text = JoinAt(text, dot);
        List<FoundLink>? links = null;
        foreach (var piece in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (piece.Contains('.') || piece.Contains("://", StringComparison.Ordinal)) Look(piece, ref links);
        return links ?? (IReadOnlyList<FoundLink>)[];
    }

    /// <summary>"example (dot) com" → "example.com".</summary>
    private static string JoinAt(string text, string dot)
    {
        if (!text.Contains(dot, StringComparison.Ordinal)) return text;
        return string.Join('.', text.Split(dot).Select((part, i) => i == 0 ? part.TrimEnd() : part.Trim()));
    }

    private static void Look(string piece, ref List<FoundLink>? links)
    {
        var scheme = piece.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0 && char.IsAsciiLetterOrDigit(piece[scheme - 1]))
        {
            // What comes before an @ is a name for the site, not the site: "https://twitch.tv@example.com".
            var rest = piece[(scheme + 3)..];
            var end = rest.IndexOfAny(['/', '?', '#']);
            var site = end < 0 ? rest : rest[..end];
            site = site[(site.LastIndexOf('@') + 1)..].TrimEnd('.', ',', '!', ')', '"', '\'');
            if (site.Length > 0) (links ??= []).Add(Link(site, end < 0 ? "" : rest[end..]));
            return;
        }
        for (var i = 0; i < piece.Length;)
        {
            if (!IsHostChar(piece[i]))
            {
                i++;
                continue;
            }
            var start = i;
            while (i < piece.Length && IsHostChar(piece[i])) i++;
            var host = piece[start..i].Trim('.', '-');
            var after = i;
            if (after < piece.Length && piece[after] == ':')
            {
                after++;
                while (after < piece.Length && char.IsAsciiDigit(piece[after])) after++;
            }
            var path = after < piece.Length && piece[after] is '/' or '?' or '#' && after + 1 < piece.Length ? piece[after..] : "";
            if (i < piece.Length && piece[i] == '@') continue;
            if (start > 0 && piece[start - 1] == '@' && path.Length == 0) continue;   // an e-mail address or a @name
            if (!IsSite(host, path.Length > 0)) continue;
            (links ??= []).Add(Link(host, path));
            return;
        }
    }

    private static FoundLink Link(string host, string path) =>
        new(host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host, path);

    private static bool IsHostChar(char c) => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' || char.IsSurrogate(c);

    private static bool IsSite(string host, bool hasPath)
    {
        // "wait...what.com": only what is joined by single dots.
        if (host.LastIndexOf("..", StringComparison.Ordinal) is >= 0 and var gap) host = host[(gap + 2)..];
        var parts = host.Split('.');
        if (parts.Length < 2 || parts.Any(p => p.Length == 0)) return false;
        var ending = parts[^1];
        if (ending.Length < 2 || !ending.All(c => char.IsLetter(c) || c == '-' || char.IsDigit(c) && ending.StartsWith("xn--", StringComparison.Ordinal))) return false;
        if (parts[0] == "www" && parts.Length > 2) return true;
        if (SureEndings.Contains(ending) || ending.StartsWith("xn--", StringComparison.Ordinal) || ending is "рф" or "бг" or "укр" or "中国" or "中國") return true;
        if (parts.Length > 2 && ending.Length == 2 && SecondParts.Contains(parts[^2])) return true;
        return hasPath && (ending.Length == 2 && ending.All(char.IsAsciiLetter) || EndingsWithPath.Contains(ending))
            && parts[^2].Any(char.IsLetter);
    }
}

/// <summary>The sites the streamer allows: "youtube.com" with everything below it, or "twitch.tv/name" for one part of a site.</summary>
internal sealed class AllowedSites
{
    private readonly List<FoundLink> _sites = [];

    public AllowedSites(IEnumerable<string>? entries)
    {
        foreach (var entry in entries ?? [])
        {
            var text = ChatText.Clean(entry ?? "").Trim().Replace('\\', '/');
            if (text.IndexOf("://", StringComparison.Ordinal) is >= 0 and var scheme) text = text[(scheme + 3)..];
            if (text.StartsWith("www.", StringComparison.Ordinal)) text = text[4..];
            if (text.StartsWith("*.", StringComparison.Ordinal)) text = text[2..];
            var slash = text.IndexOf('/');
            var host = slash < 0 ? text : text[..slash];
            if (host.Trim('.').Length > 0) _sites.Add(new(host.Trim('.'), slash < 0 ? "" : text[slash..].TrimEnd('/')));
        }
    }

    public bool Contains(FoundLink link)
    {
        var host = link.Host.Split(':')[0];
        return _sites.Any(s => (host == s.Host || host.EndsWith("." + s.Host, StringComparison.Ordinal)) && PathFits(s.Path, link.Path));
    }

    private static bool PathFits(string allowed, string path) =>
        allowed.Length == 0
        || path.StartsWith(allowed, StringComparison.Ordinal) && !path.Contains("..", StringComparison.Ordinal) && !path.Contains('%')
        && (path.Length == allowed.Length || path[allowed.Length] is '/' or '?' or '#');
}
