using System.Security.Cryptography;
using System.Text;

namespace Cuebot.App.Updates;

/// <summary>An update that may be installed on this computer.</summary>
/// <param name="Asset">The file for this kind of install; null when a package manager updates it.</param>
public sealed record UpdateOffer(ReleaseManifest Manifest, ManifestAsset? Asset)
{
    public SemVersion Version => Manifest.Version;
}

/// <summary>Which version, if any, the index offers this install.</summary>
public static class UpdatePlanner
{
    /// <summary>
    /// This install's place (0 to 99) in the rollout of a version: the same every time, different for every version, worked
    /// out here so that nothing about the install is sent anywhere.
    /// </summary>
    public static int Bucket(string installId, SemVersion version)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{installId} {version}"));
        return (int)(BitConverter.ToUInt32(hash, 0) % 100);
    }

    /// <summary>
    /// The versions to try, best first. <paramref name="checkNow"/> (the streamer pressed the button) ignores the rollout, and
    /// so does running a withdrawn version: the fix for it reaches every install on it at once, not little by little.
    /// </summary>
    public static IEnumerable<SemVersion> Candidates(ChannelIndex index, SemVersion current, string installId, bool checkNow)
    {
        var skipRollout = checkNow || index.FindWithdrawn(current) is not null;
        if (Usable(index.Latest) && (skipRollout || Bucket(installId, index.Latest) < index.Rollout)) yield return index.Latest;
        if (index.Previous is { } previous && !previous.Equals(index.Latest) && Usable(previous)) yield return previous;

        bool Usable(SemVersion v) => v > current && index.FindWithdrawn(v) is null;
    }

    /// <summary>
    /// The first candidate this version can update to. A release that needs a stepping stone
    /// (<see cref="ReleaseManifest.MinUpdateFrom"/>) is replaced by that version.
    /// </summary>
    public static async Task<ReleaseManifest?> ResolveAsync(ChannelIndex index, SemVersion current, string installId, bool checkNow,
        Func<SemVersion, Task<ReleaseManifest>> getManifest)
    {
        foreach (var candidate in Candidates(index, current, installId, checkNow))
        {
            var version = candidate;
            for (var step = 0; step < 5; step++)
            {
                var manifest = await getManifest(version).ConfigureAwait(false);
                if (manifest.MinUpdateFrom is not { } minimum || current >= minimum) return manifest;
                if (minimum <= current || minimum >= version || index.FindWithdrawn(minimum) is not null
                    || (index.Channel == UpdateChannelNames.Stable && minimum.IsPrerelease)) break;
                version = minimum;
            }
        }
        return null;
    }
}
