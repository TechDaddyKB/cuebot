using Cuebot.Core.Storage;

namespace Cuebot.App.ViewModels.Home;

/// <summary>dashboard.json, one for each profile: the setup checklist, the pinned actions and the checks before a stream.</summary>
public sealed class DashboardSettings
{
    public SetupSettings Setup { get; set; } = new();

    /// <summary>The pinned actions, by id, in the order the streamer put them.</summary>
    public List<Guid> Pins { get; set; } = [];

    /// <summary>Checks the streamer does not need (their ids); every other check is required.</summary>
    public List<string> IgnoredChecks { get; set; } = [];
}

public sealed class SetupSettings
{
    /// <summary>The checklist shows. Null: not decided yet (decided once, by whether the profile already works).</summary>
    public bool? Shown { get; set; }

    /// <summary>The platform picked in the first step ("" = Twitch, the first one).</summary>
    public string Platform { get; set; } = "";

    public bool SkipObs { get; set; }
    public bool SkipOverlay { get; set; }

    /// <summary>OBS was connected once, so its step is done also while OBS is closed.</summary>
    public bool ObsSeen { get; set; }

    /// <summary>An overlay's page was open once, so the last step is done also after a restart.</summary>
    public bool OverlaySeen { get; set; }
}

/// <summary>The profile's dashboard.json (in memory without one, for tests).</summary>
public sealed class DashboardMemory
{
    private readonly JsonFile<DashboardSettings>? _file;
    private readonly DashboardSettings _memory = new();

    public DashboardMemory(JsonFile<DashboardSettings>? file = null)
    {
        _file = file;
        // A file edited by hand.
        Settings.Setup ??= new SetupSettings();
        Settings.Pins ??= [];
        Settings.IgnoredChecks ??= [];
    }

    public DashboardSettings Settings => _file?.Value ?? _memory;

    public void Save() => _file?.ScheduleSave();
}
