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
        long received = 0;
        var percent = -1;
        await using (var file = File.Create(path))
        {
            var buffer = new byte[81920];
            for (var attempt = 1; ; attempt++)
            {
                using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.UserAgent.ParseAdd("Cuebot");
                    if (received > 0) request.Headers.Range = new RangeHeaderValue(received, null);
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode || (received > 0 && response.StatusCode != HttpStatusCode.PartialContent))
                        throw new InvalidOperationException($"Downloading {name} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
                    await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    while (received < size + 1)
                    {
                        quiet.CancelAfter(Quiet);
                        var read = await source.ReadAsync(buffer, quiet.Token).ConfigureAwait(false);
                        if (read == 0) break;
                        received += read;
                        if (received > size) throw new InvalidDataException($"{name} is larger than expected; it was not installed.");
                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        if ((int)(received * 100 / size) is var now && now != percent) progress?.Report((percent = now) / 100d);
                    }
                    break;
                }
                catch (Exception ex) when (received > 0 && attempt < Attempts && !ct.IsCancellationRequested
                    && ex is HttpRequestException or HttpIOException or OperationCanceledException or IOException and not FileNotFoundException
                    && file.Position == received)
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt), ct).ConfigureAwait(false);
                }
            }
        }
        if (received != size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{name} does not match the expected checksum; it was not installed.");
    }
}
