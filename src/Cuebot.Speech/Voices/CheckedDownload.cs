using System.Security.Cryptography;

namespace Cuebot.Speech;

/// <summary>Downloads a pinned file and refuses one whose size or SHA-256 differs from what Cuebot was built with.</summary>
internal static class CheckedDownload
{
    public static async Task GetAsync(HttpClient http, string url, string path, string sha256, long size, IProgress<double>? progress, CancellationToken ct)
    {
        var name = Path.GetFileName(path);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Cuebot");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Downloading {name} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0;
        var percent = -1;
        await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var file = File.Create(path))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                received += read;
                if (received > size) throw new InvalidDataException($"{name} is larger than expected; it was not installed.");
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                if ((int)(received * 100 / size) is var now && now != percent) progress?.Report((percent = now) / 100d);
            }
        }
        if (received != size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{name} does not match the expected checksum; it was not installed.");
    }
}
