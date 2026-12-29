using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;
using Cuebot.Tests.Commands;
using Cuebot.Tests.Users.WatchTime;

namespace Cuebot.Tests.AutoModeration;

/// <summary>A platform that remembers what it was asked to do.</summary>
internal sealed class FakeModerator(string platform) : IChatModerator, IChatSender, IPlatformQuota
{
    private readonly List<ModerationRequest> _requests = [];
    private readonly List<string> _sent = [];

    public string Platform => platform;
    public ChatModerationActions Available { get; set; } = ChatModerationActions.DeleteMessage | ChatModerationActions.Timeout | ChatModerationActions.Ban;
    public int DeleteCost { get; init; }
    public int TimeoutCost { get; init; }
    public string? WhyTimeoutsStay { get; init; }
    public Func<ModerationRequest, CancellationToken, Task<ModerationOutcome>>? Answer { get; set; }
    public ModerationRequest[] Requests { get { lock (_requests) return [.. _requests]; } }
    public string[] Sent { get { lock (_sent) return [.. _sent]; } }

    /// <summary>"Delete m1", "Timeout 60", "Ban", in order.</summary>
    public string[] Did => Requests.Select(r => r.Action switch
    {
        ModerationAction.Delete => $"Delete {r.MessageId}",
        ModerationAction.Timeout => $"Timeout {r.Duration!.Value.TotalSeconds:0}",
        _ => r.Action.ToString(),
    }).ToArray();

    public Task DeleteMessageAsync(string messageId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task TimeoutAsync(string userId, string userName, TimeSpan duration, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
    public Task BanAsync(string userId, string userName, string? reason, CancellationToken ct = default) => throw new NotSupportedException();

    public ModerationCapability Capability(ModerationAction action) => action switch
    {
        ModerationAction.Unban => ModerationCapability.Works(action) with { QuotaCost = TimeoutCost, WhyTimeoutsStay = WhyTimeoutsStay },
        ModerationAction.Warn => new(action, ModerationToolState.Closest) { QuotaCost = DeleteCost },
        ModerationAction.Delete => ModerationCapability.FromLegacy(action, Available) with { QuotaCost = DeleteCost },
        _ => ModerationCapability.FromLegacy(action, Available) with { QuotaCost = TimeoutCost },
    };

    public Task<ModerationOutcome> ExecuteAsync(ModerationRequest request, CancellationToken ct = default)
    {
        lock (_requests) _requests.Add(request);
        return Answer?.Invoke(request, ct) ?? Task.FromResult(ModerationOutcome.Done(request.Duration, "ref"));
    }

    public bool CanSend => true;

    public Task SendAsync(string text, CancellationToken ct = default)
    {
        lock (_sent) _sent.Add(text);
        return Task.CompletedTask;
    }

    public int Remaining => 5000;
    public int Reserve => 0;
    public DateTimeOffset ResetsAt { get; set; }
    public string? Refuse(int units) => null;
}

internal sealed class FakeAges : IAccountAgeSource, IViewerStatusSource
{
    public string Platform => "Twitch";
    public Dictionary<string, DateTimeOffset> Created { get; } = [];
    public HashSet<string> Followers { get; } = [];
    public bool Offline { get; set; }
    public int Asked { get; private set; }

    public Task<IReadOnlyDictionary<string, DateTimeOffset>> CreatedAsync(IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        Asked++;
        if (Offline) throw new HttpRequestException("offline");
        return Task.FromResult<IReadOnlyDictionary<string, DateTimeOffset>>(Created.Where(c => userIds.Contains(c.Key)).ToDictionary());
    }

    public Task<bool> IsFollowerAsync(string userId, CancellationToken ct) =>
        Offline ? throw new HttpRequestException("offline") : Task.FromResult(Followers.Contains(userId));

    public Task<int> SubTierAsync(string userId, CancellationToken ct) => Task.FromResult(1);
}

/// <summary>Auto-moderation with four fake platforms.</summary>
internal sealed class AutoModHarness : IDisposable, IProtectedAccounts
{
    private readonly bool _onDisk;
    private int _id;

    public AutoModHarness(Action<AutoModSettings>? settings = null, AutoModMode mode = AutoModMode.On, bool onDisk = false)
    {
        _onDisk = onDisk;
        Bus = new EventBus(Log);
        Groups = new GroupStore(null, Log, Bus);
        Links = new AccountLinks(null, Log, Clock);
        Users = new UserRegistry(null, Bus, Log, Clock);
        FakeModerator[] all = [Twitch, YouTube, Kick, Rumble];
        YouTube.ResetsAt = Clock.Now.AddHours(10);
        Hub = new ChatHub(Bus, Log, [], all);
        ModLog = new ModLog(Path.Combine(Folder.Path, "modlog.db"));
        Moderation = new ModerationService(new ChatModerationService(all, []), ModLog, null, [this], [YouTube], null, null, Log, Clock);
        Status = new ViewerStatusCache([Ages], null, Clock);
        Mod = Create();
        Everything = new EventRecorder(Bus);
        Mod.UpdateSettings(s =>
        {
            s.Words.Enabled = true;
            s.Words.Words = ["zorp"];
            foreach (var level in s.Strikes) (level.Action, level.Message) = (AutoModAction.HideOnly, "");
            settings?.Invoke(s);
        });
        if (mode != AutoModMode.Off) Mod.SetMode(AutoModMode.WatchOnly);
        Mod.SetMode(mode);
    }

    public TempDir Folder { get; } = new();
    public ComputerClock Clock { get; } = new();
    public AppLog Log { get; } = new();
    public EventBus Bus { get; }
    public GroupStore Groups { get; }
    public AccountLinks Links { get; }
    public UserRegistry Users { get; }
    public ChatHub Hub { get; }
    public ModLog ModLog { get; }
    public ModerationService Moderation { get; }
    public ViewerStatusCache Status { get; }
    public FakeAges Ages { get; } = new();
    public FakeModerator Twitch { get; } = new("Twitch");
    public FakeModerator YouTube { get; } = new("YouTube") { DeleteCost = 20, TimeoutCost = 200, WhyTimeoutsStay = "It ends by itself." };
    public FakeModerator Kick { get; } = new("Kick");
    public FakeModerator Rumble { get; } = new("Rumble") { Available = ChatModerationActions.None };
    public AutoModService Mod { get; private set; }
    public EventRecorder Everything { get; }
    public string ProtectedId { get; set; } = "";
    public Func<AutoModParts, AutoModParts> Parts { get; set; } = p => p;

    public IEnumerable<BotEvent> Blocked => Everything.OfType(AutoModEvents.MessageBlocked);

    public AutoModService Create() => new(_onDisk ? new AppPaths(Folder.Path) : null, Bus, Log, Parts(new AutoModParts
    {
        Groups = Groups, Links = Links, Users = Users, Status = Status, Ages = [Ages], Moderation = () => Moderation, Chat = () => Hub,
        Live = new StreamLiveState(() => [new FakePlatform("YouTube")]),
    }), Clock);

    public void Restart()
    {
        Mod.Dispose();
        Mod = Create();
    }

    string? IProtectedAccounts.WhyProtected(string platform, string userId, string userName) => userId == ProtectedId ? "This is your bot account" : null;

    public BotEvent Message(string text, string user = "1", string platform = "twitch", ChatRoles roles = ChatRoles.None, string? messageId = null,
        params (string, object?)[] extra)
    {
        var args = new Dictionary<string, object?>
        {
            ["user"] = "User" + user, ["userName"] = "user" + user, ["userId"] = user, ["message"] = text,
            ["messageId"] = messageId ?? "m" + ++_id,
            ["isBroadcaster"] = roles.HasFlag(ChatRoles.Broadcaster), ["isModerator"] = roles.HasFlag(ChatRoles.Moderator),
            ["isVip"] = roles.HasFlag(ChatRoles.Vip), ["isSubscriber"] = roles.HasFlag(ChatRoles.Subscriber),
        };
        foreach (var (key, value) in extra) args[key] = value;
        return new BotEvent(platform + ".chatMessage", args);
    }

    /// <summary>Whether the message got through.</summary>
    public bool Say(string text, string user = "1", string platform = "twitch", ChatRoles roles = ChatRoles.None, string? messageId = null,
        params (string, object?)[] extra) => Bus.TryPublish(Message(text, user, platform, roles, messageId, extra));

    public Task Idle() => Mod.WhenIdle().WaitAsync(TimeSpan.FromSeconds(20));

    public void Dispose()
    {
        Mod.Dispose();
        Moderation.Dispose();
        ModLog.Dispose();
        Hub.Dispose();
        Users.Dispose();
        Folder.Dispose();
    }
}
