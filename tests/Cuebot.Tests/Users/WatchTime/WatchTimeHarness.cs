using System.Globalization;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Users.WatchTime;

/// <summary>A computer whose wall clock and steady clock can go apart: sleep, and setting the clock.</summary>
internal sealed class ComputerClock : TimeProvider
{
    private long _steady;
    public DateTimeOffset Now { get; private set; } = new(2026, 3, 1, 18, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _steady;

    public void Run(TimeSpan time)
    {
        Now += time;
        _steady += time.Ticks;
    }

    /// <summary>The wall clock alone: set by hand, or a sleep the steady clock does not see (Linux).</summary>
    public void Shift(TimeSpan time) => Now += time;
}

internal sealed class FakePlatform(string platform) : IStreamLiveStatus, IViewerListSource
{
    public string Platform => platform;
    public bool? IsLive { get; set; } = true;
    public TimeSpan? Interval { get; set; }
    public int Limit { get; set; } = 10_000;
    public IReadOnlyCollection<string> OwnUserIds { get; set; } = [];
}

/// <summary>Watch time with Twitch, Kick and YouTube, driven second by second.</summary>
internal sealed class WatchTimeHarness : IDisposable
{
    private readonly bool _onDisk;

    public WatchTimeHarness(bool onDisk = false, Action<WatchTimeSettings>? settings = null)
    {
        _onDisk = onDisk;
        Groups = new GroupStore(null, Log, Bus);
        Links = new AccountLinks(null, Log, Clock);
        Users = new UserRegistry(null, Bus, Log, Clock);
        Regulars = new EventRecorder(Bus, WatchTimeEvents.BecameRegular);
        Watch = Create();
        Watch.UpdateSettings(settings ?? (s => s.Enabled = true));
        Watch.Tick();
    }

    public TempDir Folder { get; } = new();
    public ComputerClock Clock { get; } = new();
    public AppLog Log { get; } = new();
    public EventBus Bus => _bus ??= new EventBus(Log);
    private EventBus? _bus;
    public FakePlatform Twitch { get; } = new("Twitch");
    public FakePlatform Kick { get; } = new("Kick");
    public FakePlatform YouTube { get; } = new("YouTube");
    public GroupStore Groups { get; }
    public AccountLinks Links { get; }
    public UserRegistry Users { get; }
    public EventRecorder Regulars { get; }
    public WatchTimeService Watch { get; private set; }

    public string PathOf(string file) => Path.Combine(Folder.Path, file);

    public WatchTimeService Create()
    {
        FakePlatform[] platforms = [Twitch, Kick, YouTube];
        return new WatchTimeService(_onDisk ? new AppPaths(Folder.Path) : null, Bus, Log, Users, Links, Groups,
            new StreamLiveState(() => platforms), () => platforms, () => name => name.Equals("nightbot", StringComparison.OrdinalIgnoreCase), Clock);
    }

    public void Restart()
    {
        Watch.Dispose();
        Watch = Create();
        Watch.Tick();
    }

    /// <summary>What is on the disk now, as after a crash: the running one is left alone.</summary>
    public WatchTimeService AfterCrash()
    {
        var folder = Path.Combine(Folder.Path, "crash-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.GetFiles(Folder.Path)) File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        return new WatchTimeService(new AppPaths(folder), new EventBus(Log), Log, time: Clock);
    }

    public void Chat(string id, string? name = null, string platform = "Twitch", ChatRoles roles = ChatRoles.None, bool bot = false) =>
        Bus.Publish(Commands.Chat.Message("hi", name ?? "user" + id, id, platform, roles, bot ? new() { ["isBotAccount"] = true } : null));

    /// <summary>The platform says who is in chat.</summary>
    public void List(params string[] ids) => List("twitch", false, ids);

    public void List(string platform, bool isTest, params string[] ids) =>
        Bus.Publish(new BotEvent(platform + ".presentViewers", new Dictionary<string, object?>
        {
            ["users"] = ids.Select(id => new Dictionary<string, object?> { ["id"] = id, ["userName"] = "user" + id, ["display"] = "User" + id }).ToList(),
            ["isTest"] = isTest,
        }));

    /// <summary>Lets time pass, a tick each second. <paramref name="stay"/> keeps chatting.</summary>
    public void Minutes(double minutes, Action? stay = null)
    {
        for (var i = 0; i < Math.Round(minutes * 60); i++)
        {
            if (i % 60 == 0) stay?.Invoke();
            Clock.Run(TimeSpan.FromSeconds(1));
            Watch.Tick();
        }
    }

    public long Of(string id, string platform = "twitch") => Watch.Get(platform, id).Minutes;

    public static string Id(int n) => n.ToString(CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Watch.Dispose();
        Users.Dispose();
        Groups.Dispose();
        SecretStore.ResetCache(Folder.Path);
        Folder.Dispose();
    }
}
