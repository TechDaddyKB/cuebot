using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using UserParameters = Cuebot.Core.Users.UserParameters;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Chat.AutoModeration;

public static class AutoModEvents
{
    public const string Category = "Auto-moderation";
    public const string MessageBlocked = "automod.messageBlocked";
    public const string Strike = "automod.strike";
}

/// <summary>"Message blocked" and "Viewer got a strike". Neither runs while auto-moderation only watches.</summary>
public sealed class AutoModTriggers(ChatHub hub) : ITriggerProvider
{
    private const string Any = "Any";

    public IEnumerable<ITriggerType> GetTriggers() =>
    [
        new EventTriggerType(AutoModEvents.MessageBlocked, AutoModEvents.Category, "Message blocked", AutoModEvents.MessageBlocked,
            [UserParameters.Platform(hub), new("rule", "Rule", ParameterKind.Choice) { DefaultValue = Any, Choices = [Any, .. AutoModRuleIds.All] }],
            (e, s, _) => UserParameters.PlatformMatches(e.Args, s["platform"])
                && (s["rule"] is "" or Any || s["rule"].Equals(e.Args.GetString("rule"), StringComparison.OrdinalIgnoreCase))),
        new EventTriggerType(AutoModEvents.Strike, AutoModEvents.Category, "Viewer got a strike", AutoModEvents.Strike,
            [UserParameters.Platform(hub), new("level", "Strike", ParameterKind.Choice) { DefaultValue = Any, Choices = [Any, "1", "2", "3"] }],
            (e, s, _) => UserParameters.PlatformMatches(e.Args, s["platform"])
                && (s["level"] is "" or Any || s["level"] == e.Args.GetString("strikeLevel"))),
    ];
}

public abstract class AutoModSubActionBase(AutoModService mod) : ISubActionHandler
{
    protected AutoModService Mod => mod;
    public abstract string TypeId { get; }
    public string Category => AutoModEvents.Category;
    public abstract string DisplayName { get; }
    public abstract IReadOnlyList<ParameterDescriptor> Parameters { get; }

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        Run(context, p);
        return Task.FromResult(SubActionResult.Next);
    }

    protected abstract void Run(ActionRunContext context, ParameterValues p);
}

/// <summary>A step about one viewer.</summary>
public abstract class AutoModViewerSubActionBase(AutoModService mod) : AutoModSubActionBase(mod)
{
    protected static ParameterDescriptor[] User(string name = "") => PointsParameters.User(name);

    /// <summary>The viewer the step names; without a name or id, whoever started the action.</summary>
    /// <param name="nameWillDo">The name alone is enough, for somebody who has not chatted yet.</param>
    protected (string Platform, string UserId, string UserName) Viewer(ActionRunContext context, ParameterValues p, bool nameWillDo = false)
    {
        var args = (IReadOnlyDictionary<string, object?>)context.Args;
        var platform = ExtrasText.Clean(p["platform"]);
        var id = ExtrasText.Clean(p["userId"]);
        var name = ExtrasText.Clean(p["userName"]).TrimStart('@');
        var source = UserVariables.PlatformFromArgs(args) ?? "";
        if (platform.Length == 0) platform = source;
        if (id.Length == 0 && name.Length == 0)
        {
            if (!platform.Equals(source, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a viewer on that platform.");
            id = args.GetString("userId");
            name = args.GetString("userName") is { Length: > 0 } login ? login : args.GetString("user");
        }
        if (platform.Length > 0)
        {
            var who = Mod.Account(platform, id, name);
            // Rumble does not always give ids.
            if (who.UserId.Length > 0 || who.UserName.Length > 0 && (nameWillDo || who.Platform == "Rumble")) return (who.Platform, who.UserId, who.UserName);
        }
        throw new InvalidOperationException(name.Length > 0
            ? "No unique viewer found. Check their chat name or use their user ID."
            : "No user: set the platform and user name, or run from a trigger that provides platform and userId");
    }

    protected static int Whole(ParameterValues p, string name, int min, int max)
    {
        var number = PointsParameters.ParseAmount(p[name]);
        return number < min || number > max ? throw new InvalidOperationException($"{name}: use a whole number from {min} to {max}.") : (int)number;
    }
}

public sealed class AddStrikeSubAction(AutoModService mod) : AutoModViewerSubActionBase(mod)
{
    public override string TypeId => "automod.addStrike";
    public override string DisplayName => "Give a strike";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = [.. User(), new("reason", "Reason")];

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        var (platform, id, name) = Viewer(context, p);
        if (Mod.AddStrike(platform, id, name, ExtrasText.Clean(p["reason"]), out var strikes) is { } why) throw new InvalidOperationException(why);
        context.Args["strikes"] = strikes;
    }
}

public sealed class RemoveStrikeSubAction(AutoModService mod) : AutoModViewerSubActionBase(mod)
{
    public override string TypeId => "automod.removeStrike";
    public override string DisplayName => "Take strikes away";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = [.. User(), new("count", "How many") { DefaultValue = "1" }];

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        var (platform, id, name) = Viewer(context, p);
        context.Args["strikes"] = Mod.RemoveStrike(platform, id, name, Whole(p, "count", 1, 1_000_000));
    }
}

public sealed class GetStrikesSubAction(AutoModService mod) : AutoModViewerSubActionBase(mod)
{
    public override string TypeId => "automod.getStrikes";
    public override string DisplayName => "Get strikes";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = User("%input0%");

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        var (platform, id, name) = Viewer(context, p);
        context.Args["strikes"] = Mod.GetStrikes(platform, id, name);
    }
}

public sealed class ResetStrikesSubAction(AutoModService mod) : AutoModViewerSubActionBase(mod)
{
    private const string One = "One viewer";
    private const string All = "Everyone";

    public override string TypeId => "automod.resetStrikes";
    public override string DisplayName => "Reset strikes";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
        [new("who", "Whose", ParameterKind.Choice) { DefaultValue = One, Choices = [One, All] }, .. User()];

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        if (p["who"] == All)
        {
            context.Args["strikesReset"] = Mod.ResetAllStrikes();
            return;
        }
        var (platform, id, name) = Viewer(context, p);
        context.Args["strikesReset"] = Mod.ResetStrikes(platform, id, name);
    }
}

public sealed class PermitLinksSubAction(AutoModService mod) : AutoModViewerSubActionBase(mod)
{
    public override string TypeId => "automod.permit";
    public override string DisplayName => "Allow a viewer to post links";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        .. User("%input0%"),
        new("seconds", "For how many seconds") { DefaultValue = "60" },
        new("links", "How many links") { DefaultValue = "1" },
    ];

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        var (platform, id, name) = Viewer(context, p, nameWillDo: true);
        Mod.Permit(platform, id, name, TimeSpan.FromSeconds(Whole(p, "seconds", 1, 86_400)), Whole(p, "links", 1, 100));
    }
}

public sealed class SetAutoModModeSubAction(AutoModService mod) : AutoModSubActionBase(mod)
{
    private const string Off = "Off";
    private const string Watch = "Only watch";
    private const string On = "On";

    public override string TypeId => "automod.setMode";
    public override string DisplayName => "Turn auto-moderation on or off";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
        [new("mode", "Set to", ParameterKind.Choice) { DefaultValue = On, Choices = [Off, Watch, On] }];

    protected override void Run(ActionRunContext context, ParameterValues p)
    {
        var wanted = p["mode"] switch
        {
            Off => AutoModMode.Off,
            Watch => AutoModMode.WatchOnly,
            On => AutoModMode.On,
            var other => throw new ArgumentException($"Unknown mode '{other}'"),
        };
        if (Mod.SetMode(wanted) != wanted)
            throw new InvalidOperationException("Auto-moderation has never run, so it only watches for now. Look at its log, then turn it on.");
    }
}
