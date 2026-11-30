using System.Globalization;
using System.Text.Json;

namespace Cuebot.Update.Release;

public sealed record WithdrawnRelease(SemVersion Version, string Reason, bool Critical);

/// <summary>
/// The version each package manager offers now, or null where Cuebot is not published. Cuebot only names a repository or a
/// package that really exists, and only offers what the package manager already has.
/// </summary>
public sealed record PackageVersions(SemVersion? Flatpak = null, SemVersion? Aur = null);

/// <summary>
/// A channel's index: the newest version, how much of the world gets it, the last version everyone gets, and the withdrawn
/// ones. Unlike a manifest it changes over time, so <see cref="Serial"/> only grows and an older index is refused.
/// </summary>
public sealed record ChannelIndex(
    long Serial,
    DateTimeOffset Issued,
    string Channel,
    SemVersion Latest,
    int Rollout,
    SemVersion? Previous,
    IReadOnlyList<WithdrawnRelease> Withdrawn)
{
    public PackageVersions Packages { get; init; } = new();

    public static string FileNameOf(string channel) => channel + ".json";

    public WithdrawnRelease? FindWithdrawn(SemVersion version) => Withdrawn.FirstOrDefault(w => w.Version.Equals(version));

    /// <exception cref="UpdateTrustException">The signature or the content is not right, or it is older than one already accepted.</exception>
    public static ChannelIndex Verify(IReadOnlyList<byte[]> publicKeys, byte[] content, string signature, string expectedChannel, long lastSerial,
        DateTimeOffset notBefore = default)
    {
        if (!UpdateSignature.Verify(publicKeys, UpdateSignature.IndexContext(expectedChannel), content, signature))
            throw new UpdateTrustException("The update information is not signed by Cuebot.");
        var index = Parse(content);
        if (index.Channel != expectedChannel) throw new UpdateTrustException("The update information is for another channel.");
        if (index.Serial < lastSerial || index.Issued < notBefore) throw new UpdateTrustException("The update information is older than what Cuebot has already seen.");
        return index;
    }

    public static ChannelIndex Parse(byte[] content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var schema = root.GetProperty("schema").GetInt32();
            if (schema != 1) throw new UpdateTrustException($"The update information needs a newer Cuebot (format {schema}).");
            var serial = root.GetProperty("serial").GetInt64();
            if (serial <= 0) throw new UpdateTrustException("The update information has no valid serial number.");
            var channel = root.GetProperty("channel").GetString() ?? "";
            if (!UpdateChannelNames.IsKnown(channel)) throw new UpdateTrustException("The update information has no known channel.");
            var latest = root.GetProperty("latest");
            var version = Version(latest);
            var rollout = latest.GetProperty("rollout").GetInt32();
            if (rollout is < 0 or > 100) throw new UpdateTrustException("The update information has no valid rollout.");
            SemVersion? previous = root.TryGetProperty("previous", out var p) && p.ValueKind == JsonValueKind.Object ? Version(p) : null;
            if (channel == UpdateChannelNames.Stable && (version.IsPrerelease || previous is { IsPrerelease: true }))
                throw new UpdateTrustException("The stable channel offers a test version.");
            var withdrawn = new List<WithdrawnRelease>();
            if (root.TryGetProperty("withdrawn", out var list))
                foreach (var w in list.EnumerateArray())
                    withdrawn.Add(new WithdrawnRelease(Version(w), w.GetProperty("reason").GetString() ?? "",
                        w.TryGetProperty("critical", out var c) && c.GetBoolean()));
            var issued = DateTimeOffset.Parse(root.GetProperty("issued").GetString() ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            var packages = new PackageVersions();
            if (root.TryGetProperty("packages", out var pk) && pk.ValueKind == JsonValueKind.Object) packages = new(Package(pk, "flatpak"), Package(pk, "aur"));
            return new ChannelIndex(serial, issued, channel, version, rollout, previous, withdrawn) { Packages = packages };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new UpdateTrustException($"The update information cannot be read ({ex.Message}).");
        }

        static SemVersion? Package(JsonElement e, string name) => !e.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null ? null
            : SemVersion.TryParse(v.GetString(), out var parsed) ? parsed : throw new UpdateTrustException("The update information has a version that is not valid.");

        static SemVersion Version(JsonElement e) => SemVersion.TryParse(e.GetProperty("version").GetString(), out var v)
            ? v : throw new UpdateTrustException("The update information has a version that is not valid.");
    }
}
