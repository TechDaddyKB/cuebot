using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Cuebot.Speech;

/// <summary>
/// Downloads a pinned file and refuses one whose size or SHA-256 differs from what Cuebot was built with. A connection
/// that breaks or goes quiet half-way is picked up where it stopped, a few times.
/// </summary>
internal static class CheckedDownload
{
    private const int Attempts = 6;
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(60);

    public static async Task GetAsync(HttpClient http, string url, string path, string sha256, long size, IProgress<double>? progress, CancellationToken ct)
    {
        var name = Path.GetFileName(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received;
        await using (var file = File.Create(path))
        {
            var attempt = 1;
            while (true)
            {
                try
                {
                    await ReceiveAsync(http, url, name, file, hash, size, progress, ct).ConfigureAwait(false);
                    break;
                }
                catch (Exception ex) when (attempt < Attempts && file.Position > 0 && !ct.IsCancellationRequested && IsBrokenConnection(ex))
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt++), ct).ConfigureAwait(false);
                }
            }
            received = file.Position;
        }
        if (received != size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{name} does not match the expected checksum; it was not installed.");
    }

    /// <summary>Receives what <paramref name="file"/> does not have yet.</summary>
    private static async Task ReceiveAsync(HttpClient http, string url, string name, FileStream file, IncrementalHash hash, long size, IProgress<double>? progress, CancellationToken ct)
    {
        var received = file.Position;
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Cuebot");
        if (received > 0) request.Headers.Range = new RangeHeaderValue(received, null);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || (received > 0 && response.StatusCode != HttpStatusCode.PartialContent))
            throw new InvalidOperationException($"Downloading {name} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[81920];
        var percent = -1;
        while (true)
        {
            quiet.CancelAfter(Quiet);
            var read = await source.ReadAsync(buffer, quiet.Token).ConfigureAwait(false);
            if (read == 0) return;
            received += read;
            if (received > size) throw new InvalidDataException($"{name} is larger than expected; it was not installed.");
            await WriteAsync(file, buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            hash.AppendData(buffer, 0, read);
            var now = (int)(received * 100 / size);
            if (now == percent) continue;
            percent = now;
            progress?.Report(now / 100d);
        }
    }

    /// <summary>A full disk is no broken connection: trying again would not help, and the checksum would be wrong.</summary>
    private static async Task WriteAsync(FileStream file, ReadOnlyMemory<byte> bytes, CancellationToken ct)
    {
        try
        {
            await file.WriteAsync(bytes, ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException($"The download could not be saved: {ex.Message}", ex);
        }
    }

    private static bool IsBrokenConnection(Exception ex) => ex is HttpRequestException or HttpIOException or OperationCanceledException or IOException;
}
