using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Cuebot.App.Updates;

/// <summary>
/// Downloads one release file into a folder, going on where an interrupted download stopped, never past the size in the
/// signed manifest, and only keeps it when its SHA-256 is right.
/// </summary>
public sealed class UpdateDownloader(HttpClient http)
{
    public const string DamagedMessage = "The download was damaged or changed; nothing was installed.";

    /// <summary>No bytes for this long is a stalled connection.</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    /// <returns>The verified file's path.</returns>
    /// <exception cref="UpdateTrustException">The file is not the one in the manifest; it has been deleted.</exception>
    public async Task<string> DownloadAsync(SemVersion version, ManifestAsset asset, string folder, Action<long, long>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var final = Path.Combine(folder, asset.Name);
        if (File.Exists(final))
        {
            if (await MatchesAsync(final, asset, ct).ConfigureAwait(false)) return final;
            File.Delete(final);
        }
        var part = final + ".part";
        var resumed = File.Exists(part) && new FileInfo(part).Length > 0;
        await FetchAsync(UpdateFeed.AssetUri(version, asset.Name), asset, part, progress, ct).ConfigureAwait(false);
        if (!await MatchesAsync(part, asset, ct).ConfigureAwait(false))
        {
            File.Delete(part);
            // The first half may have come from an earlier, different answer: once more from the start.
            if (!resumed) throw new UpdateTrustException(DamagedMessage);
            await FetchAsync(UpdateFeed.AssetUri(version, asset.Name), asset, part, progress, ct).ConfigureAwait(false);
            if (!await MatchesAsync(part, asset, ct).ConfigureAwait(false))
            {
                File.Delete(part);
                throw new UpdateTrustException(DamagedMessage);
            }
        }
        File.Move(part, final, overwrite: true);
        return final;
    }

    private async Task FetchAsync(Uri uri, ManifestAsset asset, string part, Action<long, long>? progress, CancellationToken ct)
    {
        var have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > asset.Size)
        {
            File.Delete(part);
            have = 0;
        }
        if (have == asset.Size) return;
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await UpdateHttp.GetAsync(http, uri, have > 0 ? new RangeHeaderValue(have, null) : null, stall.Token).ConfigureAwait(false);
            var append = response.StatusCode == HttpStatusCode.PartialContent
                         && response.Content.Headers.ContentRange is { From: { } from, Length: var length } && from == have && (length is null || length == asset.Size);
            if (!append)
            {
                if (response.StatusCode is HttpStatusCode.PartialContent or HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    File.Delete(part);
                    throw new UpdateDownloadException("The download could not be continued. Try again.");
                }
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"The download server answered {(int)response.StatusCode}.", null, response.StatusCode);
                have = 0;
            }
            if (response.Content.Headers.ContentLength is { } announced && have + announced != asset.Size)
            {
                if (have + announced > asset.Size) DeleteQuietly(part);
                throw new UpdateTrustException(DamagedMessage);
            }
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var target = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                stall.CancelAfter(StallTimeout);
                have += read;
                if (have > asset.Size)
                {
                    target.Close();
                    DeleteQuietly(part);
                    throw new UpdateTrustException(DamagedMessage);
                }
                await target.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                progress?.Invoke(have, asset.Size);
            }
            if (have < asset.Size) throw new HttpRequestException("The download stopped early. Try again and it goes on from there.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("The download stalled. Try again and it goes on from there.");
        }
    }

    private static async Task<bool> MatchesAsync(string file, ManifestAsset asset, CancellationToken ct)
    {
        if (new FileInfo(file).Length != asset.Size) return false;
        await using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false)) == asset.Sha256;
    }

    private static void DeleteQuietly(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
