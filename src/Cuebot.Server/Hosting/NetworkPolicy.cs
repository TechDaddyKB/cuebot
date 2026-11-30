using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace Cuebot.Server.Hosting;

/// <summary>Which browser origins the user lets in, besides loopback pages.</summary>
/// <param name="Allowed">Listed web origins; "*" allows every origin.</param>
/// <param name="AllowLocalFiles">Let pages opened from files in (see <see cref="ServerSettings.AllowLocalFiles"/>).</param>
public sealed record OriginRules(IReadOnlyCollection<string> Allowed, bool AllowLocalFiles = false)
{
    public static readonly OriginRules LocalOnly = new([]);

    internal bool AllowsEverything => Allowed.Any(a => a.Trim() == "*");
}

/// <summary>Who a request comes from, judged by its Origin header.</summary>
public enum OriginTrust
{
    /// <summary>A website nobody allowed, or a local file while those are not allowed.</summary>
    Refused,

    /// <summary>A page opened from a file. Any website can look like one, so it must know the password.</summary>
    LocalFile,

    /// <summary>A listed website, or a page Cuebot serves on a LAN address.</summary>
    Page,

    /// <summary>An app (no Origin) or a page on this computer's loopback address.</summary>
    Local,
}

/// <summary>Where servers may bind and which browser origins may talk to them.</summary>
internal static class NetworkPolicy
{
    /// <summary>
    /// The address to bind for a configured one: loopback stays as configured; anything else only when LAN access is
    /// allowed, otherwise 127.0.0.1 (and <paramref name="downgraded"/> is true). "localhost" means 127.0.0.1.
    /// </summary>
    public static IPAddress BindAddress(string? configured, bool allowLan, out bool downgraded)
    {
        downgraded = false;
        var text = (configured ?? "").Trim();
        IPAddress address;
        if (text.Length == 0 || string.Equals(text, "localhost", StringComparison.OrdinalIgnoreCase)) address = IPAddress.Loopback;
        else if (text is "*" or "+") address = IPAddress.Any;
        else if (!IPAddress.TryParse(text, out address!)) throw new FormatException($"'{text}' is not an IP address");

        if (IPAddress.IsLoopback(address) || allowLan) return address;
        downgraded = true;
        return IPAddress.Loopback;
    }

    /// <summary>
    /// Who a request with this Origin header comes from. This stops arbitrary websites from driving Cuebot through the
    /// browser: no Origin (native apps, curl, OBS plugins) and loopback pages are <see cref="OriginTrust.Local"/>; listed
    /// origins and pages Cuebot itself serves on the same IP are <see cref="OriginTrust.Page"/>; local files only count
    /// when the user allows them, because any website can send "null" from a sandboxed frame.
    /// </summary>
    public static OriginTrust Classify(string? origin, OriginRules rules, string? requestHost = null)
    {
        var text = (origin ?? "").Trim();
        if (text.Length == 0) return OriginTrust.Local;

        var parsed = Uri.TryCreate(text, UriKind.Absolute, out var uri);
        var localFile = IsLocalFile(text) || (parsed && uri!.IsFile);
        // "file://" counts as loopback for System.Uri, so local files are told apart first.
        if (!localFile && parsed && (uri!.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
            return OriginTrust.Local;
        if (rules.AllowsEverything) return OriginTrust.Page;
        if (parsed)
        {
            // Pages served by Cuebot itself (e.g. the HTTP server's docks on a LAN address) may use the other servers.
            if (requestHost is not null && Uri.TryCreate("http://" + requestHost, UriKind.Absolute, out var hostUri)
                && hostUri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6   // names could be DNS-rebound
                && string.Equals(uri!.Host, hostUri.Host, StringComparison.OrdinalIgnoreCase))
            {
                return OriginTrust.Page;
            }
            if (rules.Allowed.Any(a => Uri.TryCreate(a.Trim().TrimEnd('/'), UriKind.Absolute, out var allowedUri)
                                       && string.Equals(allowedUri.Scheme, uri!.Scheme, StringComparison.OrdinalIgnoreCase)
                                       && string.Equals(allowedUri.Authority, uri.Authority, StringComparison.OrdinalIgnoreCase)))
            {
                return OriginTrust.Page;
            }
        }
        return localFile && rules.AllowLocalFiles ? OriginTrust.LocalFile : OriginTrust.Refused;
    }

    /// <summary>Whether a request with this Origin header may use a server that has its own token, or none to protect.</summary>
    public static bool IsOriginAllowed(string? origin, OriginRules rules, string? requestHost = null) =>
        Classify(origin, rules, requestHost) != OriginTrust.Refused;

    /// <summary>
    /// A page opened from a file: "null" (Firefox, fetch from file:// pages; also sandboxed frames on any website),
    /// "file://" (Chromium's WebSockets) or "http://absolute" (OBS browser sources with "Local file" ticked).
    /// </summary>
    [SuppressMessage("Security", "S5332", Justification = "Compared with the Origin OBS sends; nothing is requested from it.")]
    internal static bool IsLocalFile(string origin) =>
        string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase)
        || origin.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        || string.Equals(origin.TrimEnd('/'), "http://absolute", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a GET without an Origin can be a page that rebound its own name to 127.0.0.1 (browsers send no Origin on
    /// same-origin GETs): it arrives over loopback for a public-looking name nobody allowed. Requests for an IP address,
    /// localhost, this computer's name, a name without a dot or a home-network name are fine.
    /// </summary>
    internal static bool LooksRebound(IPAddress? remote, string host, OriginRules rules)
    {
        if (remote is { IsIPv4MappedToIPv6: true }) remote = remote.MapToIPv4();
        if (remote is null || !IPAddress.IsLoopback(remote) || rules.AllowsEverything) return false;
        if (!Uri.TryCreate("http://" + host, UriKind.Absolute, out var uri)) return false;
        if (uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback) return false;
        var name = uri.Host.TrimEnd('.');
        if (!name.Contains('.') || name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return false;
        if (PrivateNames.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))) return false;
        return !rules.Allowed.Any(a => Uri.TryCreate(a.Trim(), UriKind.Absolute, out var allowed)
                                       && string.Equals(allowed.Host, name, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] PrivateNames = [".localhost", ".local", ".lan", ".home", ".internal", ".home.arpa"];

    /// <summary>
    /// Whether a POST says its body is JSON. Browsers may only send that cross-site after a CORS preflight, which
    /// untrusted origins fail; a text/plain (or untyped) body would need none.
    /// </summary>
    internal static bool IsJson(string? contentType) =>
        System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var type)
        && string.Equals(type.MediaType, "application/json", StringComparison.OrdinalIgnoreCase);

    /// <summary>"/" or "/path" without a trailing slash.</summary>
    public static string NormalizePath(string? path)
    {
        var p = "/" + (path ?? "").Trim().Trim('/');
        return p;
    }
}
