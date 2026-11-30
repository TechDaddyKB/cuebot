namespace Cuebot.App.Shell;

/// <summary>
/// Command-line switches. Switches start with <c>--</c> (or <c>/</c>, Streamer.bot style, on any platform) and
/// are case-insensitive; values follow as <c>--data=path</c> or <c>--data path</c>. Unknown arguments are kept in
/// <see cref="Unknown"/> and otherwise ignored, so the display backend switch and Avalonia's own arguments pass through.
/// </summary>
public sealed record StartupOptions
{
    /// <summary>No window: start every service, log to the console and the log file, stop on Ctrl+C / SIGTERM.</summary>
    public bool Headless { get; init; }

    /// <summary>Start hidden in the tray (or minimized when there is no tray).</summary>
    public bool Minimized { get; init; }

    /// <summary>Forget the saved window size and position.</summary>
    public bool ResetWindow { get; init; }

    /// <summary>Data folder; overrides <c>CUEBOT_DATA</c>.</summary>
    public string? DataFolder { get; init; }

    /// <summary>The streamer profile to open (by name or id); a running Cuebot switches to it.</summary>
    public string? Profile { get; init; }

    /// <summary><c>--backend=wayland|x11</c> (Linux only; parsed by <see cref="Platform.LinuxBackend"/>).</summary>
    public string? Backend { get; init; }

    /// <summary>Ask the instance running on this data folder to quit, then exit (Streamer.bot <c>/shutdown</c>).</summary>
    public bool Shutdown { get; init; }

    /// <summary>The update helper started this new version; the version it replaced.</summary>
    public string? AfterUpdate { get; init; }

    /// <summary>The update helper put this version back; the version it undid.</summary>
    public string? RolledBackFrom { get; init; }

    public bool ShowHelp { get; init; }

    public IReadOnlyList<string> Unknown { get; init; } = [];

    public IReadOnlyList<string> Errors { get; init; } = [];

    public const string HelpText =
        """
        Usage: cuebot [options]

          --headless           Run without a window: all services start, logs go to the console and the
                               log file; Ctrl+C or SIGTERM shuts down cleanly.
          --minimized          Start hidden in the tray (minimized when no tray is available).
          --data <folder>      Use this data folder (overrides CUEBOT_DATA).
          --profile <name>     Open this streamer profile. If Cuebot is already running, it
                               switches to it.
          --reset-window       Forget the saved window size and position.
          --backend=<name>     Linux display backend: wayland or x11 (default: Wayland when available).
          --mcp-stdio          Run as an MCP stdio server for a running Cuebot (for AI apps).
          --shutdown           Ask the Cuebot running on this data folder (window or headless) to quit.
          --help               Show this help.
        """;

    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var options = new StartupOptions();
        var unknown = new List<string>();
        var errors = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!TrySplit(arg, out var name, out var value))
            {
                unknown.Add(arg);
                continue;
            }

            switch (name)
            {
                case "headless": options = options with { Headless = true }; break;
                case "minimized" or "minimised" or "tray": options = options with { Minimized = true }; break;
                case "reset-window" or "resetwindow": options = options with { ResetWindow = true }; break;
                case "help" or "h" or "?": options = options with { ShowHelp = true }; break;
                case "shutdown": options = options with { Shutdown = true }; break;
                case "backend": options = options with { Backend = value ?? Next(args, ref i) }; break;
                case Updates.UpdateHelper.AfterUpdateSwitch: options = options with { AfterUpdate = value ?? Next(args, ref i) }; break;
                case Updates.UpdateHelper.RolledBackSwitch: options = options with { RolledBackFrom = value ?? Next(args, ref i) }; break;
                case "profile":
                    var profile = value ?? Next(args, ref i);
                    if (string.IsNullOrWhiteSpace(profile)) errors.Add("--profile needs a profile name");
                    else options = options with { Profile = profile.Trim() };
                    break;
                case "data":
                    var folder = value ?? Next(args, ref i);
                    if (string.IsNullOrWhiteSpace(folder)) errors.Add("--data needs a folder");
                    else options = options with { DataFolder = Path.GetFullPath(folder) };
                    break;
                default: unknown.Add(arg); break;
            }
        }
        return options with { Unknown = unknown, Errors = errors };
    }

    /// <summary>The data folder to use: <c>--data</c>, then <c>CUEBOT_DATA</c>, then the platform default (null).</summary>
    public string? ResolveDataFolder(Func<string, string?> env) =>
        DataFolder ?? (string.IsNullOrWhiteSpace(env("CUEBOT_DATA")) ? null : Path.GetFullPath(env("CUEBOT_DATA")!));

    /// <summary>
    /// <paramref name="args"/> without <c>--profile</c> and its value, for a restart that switches profile (the
    /// switch is in <c>profiles.json</c> already).
    /// </summary>
    public static string[] WithoutProfile(IReadOnlyList<string> args) => WithoutValues(args, ["profile"]);

    /// <summary><paramref name="args"/> without the named switches and their values.</summary>
    public static string[] WithoutValues(IReadOnlyList<string> args, IReadOnlyCollection<string> names)
    {
        var kept = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            if (TrySplit(args[i], out var name, out var value) && names.Contains(name))
            {
                if (value is null) Next(args, ref i);
                continue;
            }
            kept.Add(args[i]);
        }
        return [.. kept];
    }

    private static string? Next(IReadOnlyList<string> args, ref int i)
    {
        if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal)) return null;
        return args[++i];
    }
    private static bool TrySplit(string arg, out string name, out string? value)
    {
        name = "";
        value = null;
        string body;
        if (arg.StartsWith("--", StringComparison.Ordinal)) body = arg[2..];
        else if (arg.Length > 1 && arg[0] == '/' && !arg[1..].Contains('/')) body = arg[1..];   // "/headless", not "/home/x"
        else if (arg is "-h" or "-?") body = "help";
        else return false;

        var eq = body.IndexOf('=');
        if (eq >= 0)
        {
            value = body[(eq + 1)..];
            body = body[..eq];
        }
        name = body.ToLowerInvariant();
        return name.Length > 0;
    }
}
