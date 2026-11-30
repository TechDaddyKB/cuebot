using System.Net;
using System.Net.Http.Headers;
using Cuebot.App.Diagnostics;

namespace Cuebot.App.Updates;

/// <summary>An answer that does not follow the download rules (another host, too big, not HTTPS).</summary>
public sealed class UpdateDownloadException(string message) : Exception(message);

/// <summary>
/// HTTP for everything the updater fetches: HTTPS only, redirects only to GitHub's own hosts, and never more bytes than
/// allowed. The <see cref="HttpClient"/> must not follow redirects itself.
/// </summary>
public static class UpdateHttp
{
    private const int MaxRedirects = 5;

    /// <summary>Where Cuebot's update files live, and where GitHub sends release downloads.</summary>
    public static readonly IReadOnlySet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "techdaddykb.github.io", "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com",
    };

    public static HttpClient CreateClient(HttpMessageHandler? handler = null)
    {
#if CUEBOT_UPDATE_PROOF
        handler ??= UpdateProof.Handler();
#endif
        var http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15), PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan;   // a big download takes as long as it takes; stalls are timed out below
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Cuebot", SemVersion.Current.ToString()));
        return http;
    }

    public static bool IsAllowed(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 && AllowedHosts.Contains(uri.Host);

    /// <summary>Sends a GET, following allowed redirects. The caller disposes the response.</summary>
    public static async Task<HttpResponseMessage> GetAsync(HttpClient http, Uri uri, RangeHeaderValue? range, CancellationToken ct)
    {
        for (var hop = 0; ; hop++)
        {
            if (!IsAllowed(uri)) throw new UpdateDownloadException($"The download was sent to {uri.Host}, which Cuebot does not trust.");
            var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Range = range;
            request.Headers.AcceptEncoding.Clear();
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            // A client that followed a redirect by itself would skip the check above.
            if (response.RequestMessage?.RequestUri is { } final && !IsAllowed(final))
            {
                response.Dispose();
                throw new UpdateDownloadException($"The download was sent to {final.Host}, which Cuebot does not trust.");
            }
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var next = response.Headers.Location;
            response.Dispose();
            if (next is null || hop >= MaxRedirects) throw new UpdateDownloadException("The download was redirected too often.");
            uri = next.IsAbsoluteUri ? next : new Uri(uri, next);
        }
    }

    /// <summary>A small file, whole.</summary>
    public static async Task<byte[]> GetSmallAsync(HttpClient http, Uri uri, int maxBytes, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await GetAsync(http, uri, null, timeout.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{uri.Host} answered {(int)response.StatusCode}.", null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes) throw new UpdateDownloadException("The update information is too big.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}

/// <summary>
/// Reads the signed channel index and release manifests from Cuebot's site. Throws <see cref="HttpRequestException"/> (or a
/// cancellation) when they cannot be reached and <see cref="UpdateTrustException"/> when they cannot be trusted.
/// </summary>
public sealed class UpdateFeed(HttpClient http, IReadOnlyList<byte[]> keys, UpdaterMemoryStore memory, IndexFloors? floors = null)
{
    /// <summary>An index that has not changed for this long may be an old one that someone keeps serving.</summary>
    public static readonly TimeSpan OldAfter = TimeSpan.FromDays(120);

    private readonly IndexFloors _floors = floors ?? IndexFloors.BuiltIn;

    public const string BaseUrl = "https://techdaddykb.github.io/cuebot/updates/";
    private const int MaxInfoBytes = 256 * 1024;
    private const int MaxSignatureBytes = 1024;

    public static string NameOf(UpdateChannel channel) => channel == UpdateChannel.Prerelease ? UpdateChannelNames.Prerelease : UpdateChannelNames.Stable;

    public async Task<ChannelIndex> GetIndexAsync(UpdateChannel channel, CancellationToken ct)
    {
        var name = NameOf(channel);
        var uri = new Uri(BaseUrl + ChannelIndex.FileNameOf(name));
        var (content, signature) = await GetSignedAsync(uri, ct).ConfigureAwait(false);
        var index = ChannelIndex.Verify(keys, content, signature, name, Math.Max(memory.Value.Serials.GetValueOrDefault(name), _floors.SerialOf(name)), _floors.IssuedOf(name));
        if (index.Serial > memory.Value.Serials.GetValueOrDefault(name)) memory.Update(m => m.Serials[name] = index.Serial);
        return index;
    }

    /// <summary>A version's manifest: from Cuebot's site, or from the release itself when the site does not have it.</summary>
    public async Task<ReleaseManifest> GetManifestAsync(SemVersion version, CancellationToken ct)
    {
        (byte[] Content, string Signature) signed;
        try
        {
            signed = await GetSignedAsync(new Uri($"{BaseUrl}v{version}/{ReleaseManifest.FileName}"), ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            signed = await GetSignedAsync(AssetUri(version, ReleaseManifest.FileName), ct).ConfigureAwait(false);
        }
        return ReleaseManifest.Verify(keys, signed.Content, signed.Signature, version);
    }

    /// <summary>The address is made here, never read from a file that was downloaded.</summary>
    public static Uri AssetUri(SemVersion version, string name) =>
        new($"{SupportLinks.ReleasesUrl}/download/v{version}/{Uri.EscapeDataString(name)}");

    private async Task<(byte[] Content, string Signature)> GetSignedAsync(Uri uri, CancellationToken ct)
    {
        var content = await UpdateHttp.GetSmallAsync(http, uri, MaxInfoBytes, ct).ConfigureAwait(false);
        var signature = await UpdateHttp.GetSmallAsync(http, new Uri(uri.AbsoluteUri + ".sig"), MaxSignatureBytes, ct).ConfigureAwait(false);
        return (content, System.Text.Encoding.ASCII.GetString(signature));
    }
}
