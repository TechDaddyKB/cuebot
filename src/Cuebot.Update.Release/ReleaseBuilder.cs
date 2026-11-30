using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cuebot.Update.Release;

/// <summary>Makes the files Cuebot checks (release workflow and <c>tools/update-key</c>).</summary>
public static class ReleaseBuilder
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static byte[] Manifest(SemVersion version, DateTimeOffset published, SemVersion? minUpdateFrom, IEnumerable<string> files)
    {
        var assets = new JsonArray();
        foreach (var file in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
            assets.Add(new JsonObject { ["name"] = Path.GetFileName(file), ["size"] = new FileInfo(file).Length, ["sha256"] = Sha256(file) });
        var root = new JsonObject
        {
            ["schema"] = 1,
            ["version"] = version.ToString(),
            ["tag"] = "v" + version,
            ["channel"] = UpdateChannelNames.Of(version),
            ["published"] = Time(published),
            ["minUpdateFrom"] = minUpdateFrom?.ToString(),
            ["assets"] = assets,
        };
        var bytes = Bytes(root);
        ReleaseManifest.Parse(bytes);   // never publish one that Cuebot would refuse
        return bytes;
    }

    /// <summary>The <c>sha256sum</c> format.</summary>
    public static byte[] Sums(IEnumerable<string> files) => Encoding.UTF8.GetBytes(string.Concat(
        files.OrderBy(Path.GetFileName, StringComparer.Ordinal).Select(f => $"{Sha256(f)}  {Path.GetFileName(f)}\n")));

    public static byte[] Index(ChannelIndex index)
    {
        var root = new JsonObject
        {
            ["schema"] = 1,
            ["serial"] = index.Serial,
            ["issued"] = Time(index.Issued),
            ["channel"] = index.Channel,
            ["latest"] = new JsonObject { ["version"] = index.Latest.ToString(), ["rollout"] = index.Rollout },
            ["previous"] = index.Previous is { } p ? new JsonObject { ["version"] = p.ToString() } : null,
            ["withdrawn"] = new JsonArray([.. index.Withdrawn.Select(w => new JsonObject
                { ["version"] = w.Version.ToString(), ["reason"] = w.Reason, ["critical"] = w.Critical })]),
            ["packages"] = new JsonObject { ["flatpak"] = index.Packages.Flatpak?.ToString(), ["aur"] = index.Packages.Aur?.ToString() },
        };
        var bytes = Bytes(root);
        ChannelIndex.Parse(bytes);
        return bytes;
    }

    /// <summary>
    /// The index after releasing <paramref name="version"/>. The version everyone got until now becomes
    /// <see cref="ChannelIndex.Previous"/>, which installs outside the rollout are offered.
    /// </summary>
    public static ChannelIndex Release(ChannelIndex? old, string channel, SemVersion version, int rollout, DateTimeOffset now)
    {
        if (old is not null && version < old.Latest) throw new InvalidOperationException($"v{version} is older than the channel's v{old.Latest}.");
        if (old?.FindWithdrawn(version) is not null) throw new InvalidOperationException($"v{version} is withdrawn.");
        var previous = old is null ? null
            : old.Latest.Equals(version) ? old.Previous
            : old.Rollout == 100 && old.FindWithdrawn(old.Latest) is null ? old.Latest : old.Previous;
        // The same version again (a job that was run twice): what was rolled out meanwhile stays.
        if (old is not null && old.Latest.Equals(version)) rollout = old.Rollout;
        return new ChannelIndex((old?.Serial ?? 0) + 1, now, channel, version, rollout, previous, old?.Withdrawn ?? []) { Packages = old?.Packages ?? new() };
    }

    public static ChannelIndex SetRollout(ChannelIndex old, SemVersion version, int rollout, DateTimeOffset now)
    {
        if (!old.Latest.Equals(version)) throw new InvalidOperationException($"The channel's newest version is v{old.Latest}, not v{version}.");
        if (rollout is < 0 or > 100) throw new InvalidOperationException("The rollout is a percentage from 0 to 100.");
        return old with { Serial = old.Serial + 1, Issued = now, Rollout = rollout };
    }

    /// <summary>
    /// Withdraws a version. When it is the newest one, the channel goes back to the version everyone got before it
    /// (<see cref="ChannelIndex.Previous"/>, or <paramref name="fallback"/>).
    /// </summary>
    public static ChannelIndex Withdraw(ChannelIndex old, SemVersion version, string reason, bool critical, SemVersion? fallback, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Say why it is withdrawn: streamers read it.");
        var withdrawn = old.Withdrawn.Where(w => !w.Version.Equals(version)).Append(new WithdrawnRelease(version, reason.Trim(), critical)).ToArray();
        var next = old with { Serial = old.Serial + 1, Issued = now, Withdrawn = withdrawn };
        if (!old.Latest.Equals(version)) return next with { Previous = old.Previous?.Equals(version) == true ? null : old.Previous };
        // The first signed release has nothing before it: it stays named, withdrawn and offered to nobody.
        if ((fallback ?? old.Previous) is not { } good) return next with { Rollout = 0 };
        if (withdrawn.Any(w => w.Version.Equals(good))) throw new InvalidOperationException($"v{good} is withdrawn as well; name another version.");
        return next with { Latest = good, Rollout = 100, Previous = null };
    }

    public static ChannelIndex SetPackages(ChannelIndex old, PackageVersions packages, DateTimeOffset now) =>
        old with { Serial = old.Serial + 1, Issued = now, Packages = packages };

    /// <summary>The same index with a new serial, to be signed with another key (a rotation).</summary>
    public static ChannelIndex Renew(ChannelIndex old, DateTimeOffset now) => old with { Serial = old.Serial + 1, Issued = now };

    /// <summary>Takes a withdrawal back. The version is not the newest again by itself; release it with a rollout.</summary>
    public static ChannelIndex UndoWithdraw(ChannelIndex old, SemVersion version, DateTimeOffset now)
    {
        if (old.FindWithdrawn(version) is null) throw new InvalidOperationException($"v{version} is not withdrawn.");
        return old with { Serial = old.Serial + 1, Issued = now, Withdrawn = old.Withdrawn.Where(w => !w.Version.Equals(version)).ToArray() };
    }

    private static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static byte[] Bytes(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(Indented) + "\n");

    private static string Sha256(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
