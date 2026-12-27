using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Points;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>"Became a regular".</summary>
public sealed class WatchTimeTriggers(ChatHub hub) : ITriggerProvider
{
    public IEnumerable<ITriggerType> GetTriggers() =>
    [
        new EventTriggerType(WatchTimeEvents.BecameRegular, UserParameters.Users, "Became a regular", WatchTimeEvents.BecameRegular,
            [UserParameters.Platform(hub)], (e, s, _) => UserParameters.PlatformMatches(e.Args, s["platform"])),
    ];
}

public abstract class WatchTimeSubActionBase(WatchTimeService watch) : ISubActionHandler
{
    protected WatchTimeService Watch => watch;
    public abstract string TypeId { get; }
    public string Category => UserParameters.Users;
    public abstract string DisplayName { get; }
    public abstract IReadOnlyList<ParameterDescriptor> Parameters { get; }
    public abstract Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct);

    protected static ParameterDescriptor[] User(string name = "") => PointsParameters.User(name);

    protected static ParameterDescriptor Minutes(string help) =>
        new("minutes", "Minutes") { DefaultValue = "60", Help = help, Suggestions = () => ["%input0%", "%input1%", "60", "600"] };

    /// <summary>The viewer the step names; without a name or id, whoever started the action.</summary>
    protected (string Platform, string UserId, string UserName) Viewer(ActionRunContext context, ParameterValues p)
    {
        var args = (IReadOnlyDictionary<string, object?>)context.Args;
        var platform = ExtrasText.Clean(p["platform"]);
        var id = ExtrasText.Clean(p["userId"]);
        var name = ExtrasText.Clean(p["userName"]).TrimStart('@');
        if (platform.Length == 0) platform = UserVariables.PlatformFromArgs(args) ?? "";
        if (id.Length == 0 && name.Length == 0)
        {
            id = Commands.ChatArgs.GetString(args, "userId");
            name = Commands.ChatArgs.GetString(args, "userName") is { Length: > 0 } login ? login : Commands.ChatArgs.GetString(args, "user");
        }
        if (id.Length == 0 && name.Length > 0 && platform.Length > 0) id = watch.FindUserId(platform, name) ?? "";
        if (id.Length > 0 && platform.Length > 0) return (platform, id, name);
        throw new InvalidOperationException(name.Length > 0
            ? "No unique viewer found. Check their chat name or use their user ID."
            : "No user: set the platform and user name, or run from a trigger that provides platform and userId");
    }
}

/// <summary>A viewer's watch time in %watchTime%, %watchHours%, %watchMinutes%..., and their place in %watchPlace%.</summary>
public sealed class GetWatchTimeSubAction(WatchTimeService watch) : WatchTimeSubActionBase(watch)
{
    public override string TypeId => "users.getWatchTime";
    public override string DisplayName => "Get watch time";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = User("%input0%");

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var (platform, id, name) = Viewer(context, p);
        WatchTimeText.Store(context.Args, Watch.Get(platform, id, name));
        context.Args["watchPlace"] = Watch.Place(platform, id);
        return Task.FromResult(SubActionResult.Next);
    }
}

public sealed class AddWatchTimeSubAction(WatchTimeService watch) : WatchTimeSubActionBase(watch)
{
    public override string TypeId => "users.addWatchTime";
    public override string DisplayName => "Add watch time";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = [.. User(), Minutes("Whole minutes; a minus takes them away")];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var (platform, id, name) = Viewer(context, p);
        WatchTimeText.Store(context.Args, Watch.Add(platform, id, name, PointsParameters.ParseAmount(p["minutes"])));
        return Task.FromResult(SubActionResult.Next);
    }
}

public sealed class SetWatchTimeSubAction(WatchTimeService watch) : WatchTimeSubActionBase(watch)
{
    public override string TypeId => "users.setWatchTime";
    public override string DisplayName => "Set watch time";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = [.. User(), Minutes("The new total in whole minutes")];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var minutes = PointsParameters.ParseAmount(p["minutes"]);
        if (minutes < 0) throw new InvalidOperationException("Watch time cannot be below 0 minutes");
        var (platform, id, name) = Viewer(context, p);
        WatchTimeText.Store(context.Args, Watch.Set(platform, id, name, minutes));
        return Task.FromResult(SubActionResult.Next);
    }
}

/// <summary>Who watched longest, in the variables of "Get points leaderboard" with minutes in place of points.</summary>
public sealed class WatchTimeLeaderboardSubAction(WatchTimeService watch) : WatchTimeSubActionBase(watch)
{
    public override string TypeId => "users.watchTimeLeaderboard";
    public override string DisplayName => "Get watch time leaderboard";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("count", "How many", ParameterKind.Number) { DefaultValue = "5" },
        new("offset", "Skip the first (offset)", ParameterKind.Number) { DefaultValue = "0", Help = "0 starts at first place; 5 starts at sixth" },
        PointsParameters.Platform(),
    ];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var offset = Math.Clamp(p.GetInt("offset"), 0, 1_000_000);
        var count = Math.Clamp(p.GetInt("count", 5), 1, 1_000);
        var board = Watch.Leaderboard(offset + count, ExtrasText.Clean(p["platform"])).Skip(offset).ToArray();
        context.Args["leaderboard"] = string.Join(", ", board.Select(r => $"{r.Rank.ToString(CultureInfo.InvariantCulture)}. {r.UserName} ({WatchTimeText.Readable(r.Minutes)})"));
        context.Args["leaderboardCount"] = board.Length;
        for (var i = 0; i < board.Length; i++)
        {
            var key = "leaderboard" + (i + 1).ToString(CultureInfo.InvariantCulture);
            context.Args[key + "User"] = board[i].UserName;
            context.Args[key + "UserId"] = board[i].UserId;
            context.Args[key + "Platform"] = board[i].Platform;
            context.Args[key + "Minutes"] = board[i].Minutes;
            context.Args[key + "Time"] = WatchTimeText.Readable(board[i].Minutes);
            context.Args[key + "Rank"] = board[i].Rank;
        }
        return Task.FromResult(SubActionResult.Next);
    }
}

public sealed class ResetWatchTimeSubAction(WatchTimeService watch) : WatchTimeSubActionBase(watch)
{
    public override string TypeId => "users.resetWatchTime";
    public override string DisplayName => "Reset everyone's watch time";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = [PointsParameters.Platform()];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        context.Args["watchTimeReset"] = Watch.ResetAll(ExtrasText.Clean(p["platform"]));
        return Task.FromResult(SubActionResult.Next);
    }
}
