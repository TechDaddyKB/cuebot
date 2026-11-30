using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cuebot.Update.Release;

/// <summary>The names of the update channels as they appear in signed files and addresses.</summary>
public static class UpdateChannelNames
{
    public const string Stable = "stable";
    public const string Prerelease = "prerelease";

    public static bool IsKnown(string? channel) => channel is Stable or Prerelease;

    /// <summary>The channel a version is released on: a version with a hyphen is a pre-release.</summary>
    public static string Of(SemVersion version) => version.IsPrerelease ? Prerelease : Stable;
}

public sealed record ManifestAsset(string Name, long Size, string Sha256);

/// <summary>
/// <c>cuebot-release.json</c>: one release's files with their sizes and SHA-256 sums. <see cref="Verify"/> is the only way
/// to get one from downloaded bytes: it checks the signature first and then that the file is about the version asked for.
/// </summary>
public sealed partial record ReleaseManifest(
    SemVersion Version,
    string Channel,
    DateTimeOffset Published,
    SemVersion? MinUpdateFrom,
    IReadOnlyList<ManifestAsset> Assets)
{
    public const string FileName = "cuebot-release.json";
    public const string SignatureFileName = FileName + ".sig";
    public const string SumsFileName = "SHA256SUMS";
    public const string SumsSignatureFileName = SumsFileName + ".sig";

    /// <summary>No Cuebot package is near this; a bigger one is a mistake or an attack.</summary>
    public const long MaxAssetBytes = 1L << 30;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$")]
    private static partial Regex SafeName();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Hex();

    public static bool IsSafeName(string name) => SafeName().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal);

    public ManifestAsset? Find(string? name) => name is null ? null : Assets.FirstOrDefault(a => a.Name.Equals(name, StringComparison.Ordinal));

    /// <exception cref="UpdateTrustException">The signature or the content is not right.</exception>
    public static ReleaseManifest Verify(IReadOnlyList<byte[]> publicKeys, byte[] content, string signature, SemVersion expected)
    {
        var channel = UpdateChannelNames.Of(expected);
        if (!UpdateSignature.Verify(publicKeys, UpdateSignature.ReleaseContext(channel, expected.ToString()), content, signature))
            throw new UpdateTrustException("The release information is not signed by Cuebot.");
        var manifest = Parse(content);
        if (!manifest.Version.Equals(expected)) throw new UpdateTrustException($"The release information is for v{manifest.Version}, not v{expected}.");
        if (manifest.Channel != channel) throw new UpdateTrustException("The release information is for another channel.");
        return manifest;
    }

    /// <summary>Reads a manifest without checking a signature (the release tools).</summary>
    public static ReleaseManifest Parse(byte[] content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var schema = root.GetProperty("schema").GetInt32();
            if (schema != 1) throw new UpdateTrustException($"This release needs a newer Cuebot to install it (format {schema}).");
            var versionText = root.GetProperty("version").GetString();
            if (!SemVersion.TryParse(versionText, out var version) || version.ToString() != versionText)
                throw new UpdateTrustException("The release information has no valid version.");
            if (root.GetProperty("tag").GetString() != "v" + versionText) throw new UpdateTrustException("The release information's tag does not match its version.");
            var channel = root.GetProperty("channel").GetString() ?? "";
            if (!UpdateChannelNames.IsKnown(channel)) throw new UpdateTrustException("The release information has no known channel.");
            SemVersion? minimum = null;
            if (root.TryGetProperty("minUpdateFrom", out var min) && min.ValueKind != JsonValueKind.Null && !SemVersion.TryParse(min.GetString(), out minimum))
                throw new UpdateTrustException("The release information's oldest supported version is not valid.");
            var assets = new List<ManifestAsset>();
            foreach (var a in root.GetProperty("assets").EnumerateArray())
            {
                var asset = new ManifestAsset(a.GetProperty("name").GetString() ?? "", a.GetProperty("size").GetInt64(), a.GetProperty("sha256").GetString() ?? "");
                if (!IsSafeName(asset.Name)) throw new UpdateTrustException("The release information names a file that is not allowed.");
                if (asset.Size is <= 0 or > MaxAssetBytes) throw new UpdateTrustException($"{asset.Name} has a size that is not allowed.");
                if (!Sha256Hex().IsMatch(asset.Sha256)) throw new UpdateTrustException($"{asset.Name} has no valid checksum.");
                if (assets.Any(o => o.Name.Equals(asset.Name, StringComparison.OrdinalIgnoreCase))) throw new UpdateTrustException($"{asset.Name} is listed twice.");
                assets.Add(asset);
            }
            var published = DateTimeOffset.Parse(root.GetProperty("published").GetString() ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            return new ReleaseManifest(version, channel, published, minimum, assets);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new UpdateTrustException($"The release information cannot be read ({ex.Message}).");
        }
    }
}
