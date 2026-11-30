using Cuebot.Core.Chat;
using Cuebot.Core.Profiles;

namespace Cuebot.App.Updates;

public enum LiveState
{
    /// <summary>Nothing connected can tell: Cuebot then only updates when asked to with Update now.</summary>
    Unknown,
    NotLive,
    Live,
}

/// <param name="Where">Where the streamer is live, for the message ("Twitch", "OBS Studio").</param>
public sealed record LiveReading(LiveState State, string Where = "")
{
    public static readonly LiveReading Unknown = new(LiveState.Unknown);
    public static readonly LiveReading NotLive = new(LiveState.NotLive);

    public bool IsLive => State == LiveState.Live;

    /// <param name="livePlatforms">The platforms the app counts as live (the list profile switches use).</param>
    /// <param name="platforms">Every platform's own view; null when it does not know.</param>
    /// <param name="streamApps">The connected streaming programs and whether each one is streaming.</param>
    public static LiveReading From(IEnumerable<string> livePlatforms, IEnumerable<(string Name, bool? Live)> platforms,
        IEnumerable<(string Name, bool Streaming)> streamApps)
    {
        var known = platforms.ToArray();
        var apps = streamApps.ToArray();
        var live = livePlatforms.Concat(known.Where(p => p.Live == true).Select(p => p.Name)).Concat(apps.Where(a => a.Streaming).Select(a => a.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (live.Length > 0) return new LiveReading(LiveState.Live, string.Join(", ", live));
        return known.Any(p => p.Live is not null) || apps.Length > 0 ? NotLive : Unknown;
    }

    /// <summary>The reading of the running app.</summary>
    public static LiveReading Of(AppHost host)
    {
        try
        {
            var obs = host.Get<Cuebot.Obs.ObsService>().Connections.Where(c => c.IsConnected).Select(c => ("OBS", c.IsStreaming));
            var meld = host.Get<Cuebot.StreamApps.Meld.MeldStudioService>();
            IEnumerable<(string, bool)> apps = meld.IsConnected ? obs.Append(("Meld Studio", meld.IsStreaming)) : obs;
            return From(host.Get<ProfileSwitcher>().LivePlatforms, host.GetAll<IStreamLiveStatus>().Select(s => (s.Platform, s.IsLive)), apps);
        }
        catch (ObjectDisposedException)
        {
            return Unknown;   // quitting
        }
    }
}
