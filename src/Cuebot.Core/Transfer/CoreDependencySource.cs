using Cuebot.Core.Chat;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Core.Transfer;

/// <summary>Files on this computer, overlays, accounts and connections.</summary>
internal sealed class CoreDependencySource(Func<IEnumerable<ImportAccount>> accounts, Func<IEnumerable<IConnectionStatus>> connections,
    Func<OverlayStore?> overlays, Func<ElementStore?> elements) : IImportDependencySource
{
    internal const string AlertBox = "An alert box";

    public IReadOnlyCollection<DependencyKind> Kinds { get; } =
        [DependencyKind.File, DependencyKind.Folder, DependencyKind.Overlay, DependencyKind.Account, DependencyKind.Connection];

    public DependencyAnswer Check(DependencyQuery query) => query.Kind switch
    {
        DependencyKind.File => ImportFiles.Check(query.Value, folder: false),
        DependencyKind.Folder => ImportFiles.Check(query.Value, folder: true),
        DependencyKind.Overlay => Overlay(query.Value),
        DependencyKind.Account => query.Connection == DependencyKey.ChatScope ? Chat(query.Value) : Account(query.Value),
        _ => Connection(query.Value),
    };

    private DependencyAnswer Overlay(string value)
    {
        if (value.Contains('/') && Guid.TryParse(value.Split('/', 2)[0], out var id))
            return overlays()?.Get(id) is { } page && OverlayLive.Find(page, value) is not null
                ? new(DependencyState.Present, [])
                : new(DependencyState.Missing, [], "Choose the overlay layer here. Layers do not come with an action.");
        if (value == AlertBox)
            return elements()?.All().Any(BuiltInWidgets.IsAlertBox) == true
                ? new(DependencyState.Present, [])
                : new(DependencyState.Missing, [], "No overlay has an alert box yet. Add one on the Overlays page.");
        return overlays()?.All().Any(o => o.Id.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)) == true
            ? new(DependencyState.Present, [])
            : new(DependencyState.Missing, [], "The link is to an overlay of another Cuebot. Overlays do not come with an import.");
    }

    private DependencyAnswer Account(string name)
    {
        var known = accounts().ToList();
        var account = known.FirstOrDefault(a => Same(a.Name, name));
        if (account is null) return DependencyAnswer.Unknown("");
        if (account.SignedIn()) return new(DependencyState.Present, []);
        const string bot = " bot";
        // "Broadcaster" is offered only where the streamer's own account is there to send instead.
        var own = name.EndsWith(bot, StringComparison.OrdinalIgnoreCase) && known.Any(a => Same(a.Name, name[..^bot.Length]) && a.SignedIn());
        return new(DependencyState.Missing, own ? ["Broadcaster"] : [], "Sign in on its page under Platforms.");
    }

    private DependencyAnswer Chat(string platform)
    {
        if (Same(platform, ChatHub.AllPlatforms)) return new(DependencyState.Present, []);
        var known = accounts().Where(a => a.CanChat).ToList();
        IReadOnlyList<string> choices = [ChatHub.AllPlatforms, .. known.Where(a => a.SignedIn()).Select(a => a.Name)];
        return known.FirstOrDefault(a => Same(a.Name, platform)) is { } account && account.SignedIn()
            ? new(DependencyState.Present, choices)
            : new(DependencyState.Missing, choices, "Sign in on its page under Platforms, or send to another chat.");
    }

    private DependencyAnswer Connection(string name) =>
        connections().FirstOrDefault(c => Same(c.Name, name)) is { State: ConnectionState.Connected }
            ? new(DependencyState.Present, [])
            : DependencyAnswer.Unknown("It is not connected right now.");

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Whether a file or folder an import names is there, without ever reaching out to the network.</summary>
public static class ImportFiles
{
    public static DependencyAnswer Check(string path, bool folder)
    {
        path = path.Trim();
        // Looking at \\server\share would sign in to that server, and an import can name any server it likes.
        if (IsNetworkPath(path, OperatingSystem.IsWindows())) return DependencyAnswer.Unknown("It is on the network, so Cuebot does not look for it.");
        if (!OperatingSystem.IsWindows() && IsDrivePath(path)) return new(DependencyState.Missing, [], "This is a path on a Windows computer.");
        if (!Path.IsPathFullyQualified(path)) return DependencyAnswer.Unknown("It is not a full path, so Cuebot cannot tell which one it is.");
        if (OperatingSystem.IsWindows() && IsNetworkDrive(path)) return DependencyAnswer.Unknown("It is on a network drive, so Cuebot does not look for it.");
        return (folder ? Directory.Exists(path) : File.Exists(path)) ? new(DependencyState.Present, []) : new(DependencyState.Missing, []);
    }

    /// <summary>UNC and device paths, and folders that mount a server as soon as they are looked at.</summary>
    internal static bool IsNetworkPath(string path, bool windows)
    {
        // Windows also takes "\??\UNC\server\share".
        if (path.Length >= 2 && (windows ? path[0] is '\\' or '/' && path[1] is '\\' or '/' or '?' : path[0] == '\\' && path[1] == '\\')) return true;
        if (windows) return false;
        // "/x/../net/server" is the same place.
        var full = path.StartsWith('/') ? Path.GetFullPath(path.Replace("\0", "", StringComparison.Ordinal)) : path;
        return full.StartsWith("/net/", StringComparison.Ordinal) || full.StartsWith("/afs/", StringComparison.Ordinal)
            || full.StartsWith("/Network/", StringComparison.Ordinal) || full.Contains("/gvfs/", StringComparison.Ordinal);
    }

    private static bool IsDrivePath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    private static bool IsNetworkDrive(string path)
    {
        try
        {
            return new DriveInfo(path[..1]).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
