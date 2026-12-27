using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Users;

namespace Cuebot.Core.Commands;

/// <summary>
/// Sets, clears, shortens or lengthens the running cooldown of one command: the one shared by everyone, one viewer's,
/// or every viewer's own. Only the timers change; the command's saved cooldown settings stay as they are.
/// </summary>
public sealed class SetCommandCooldownSubAction(CommandStore store, CommandService service, UserRegistry? users = null)
    : CommandSubActionBase(store)
{
    public const string Set = "Set to";
    public const string Clear = "Clear";
    public const string Shorten = "Shorten by";
    public const string Lengthen = "Lengthen by";

    public const string Everyone = "The shared cooldown";
    public const string OneViewer = "One viewer's cooldown";
    public const string AllViewers = "Every viewer's cooldown";
    public const string Everything = "All of them";

    public override string TypeId => "commands.setCooldown";
    public override string DisplayName => "Set command cooldown";
    public override IReadOnlyList<ParameterDescriptor> Parameters => _parameters ??=
    [
        CommandParameter(),
        new("change", "Change", ParameterKind.Choice) { DefaultValue = Clear, Choices = [Set, Clear, Shorten, Lengthen] },
        new("seconds", "Seconds") { DefaultValue = "30" },
        new("which", "Which cooldown", ParameterKind.Choice) { DefaultValue = Everyone, Choices = [Everyone, OneViewer, AllViewers, Everything] },
        new("platform", "Viewer's platform") { DefaultValue = "%platform%" },
        new("user", "Viewer") { DefaultValue = "%userId%", Help = "A user id, or the name of a viewer Cuebot has seen" },
    ];
    private IReadOnlyList<ParameterDescriptor>? _parameters;

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var command = Require(p["command"]);
        var change = p["change"];
        if (change is not (Set or Clear or Shorten or Lengthen)) throw new ArgumentException($"Unknown change '{change}'");
        var which = p["which"];
        if (which is not (Everyone or OneViewer or AllViewers or Everything)) throw new ArgumentException($"Unknown cooldown '{which}'");

        var time = TimeSpan.Zero;
        if (change != Clear)
        {
            if (!double.TryParse(p["seconds"], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds is not (>= 0 and < 1e9))
                throw new ArgumentException($"'{p["seconds"]}' is not a number of seconds.");
            time = TimeSpan.FromSeconds(seconds);
        }

        var (viewer, person) = which == OneViewer ? Viewer(p) : (null, null);
        var cooldowns = service.Cooldowns;
        return Task.FromResult(cooldowns.Locked(() =>
        {
            var key = command.Id.ToString();
            if (which is Everyone or Everything) Apply(key, null);
            if (which != Everyone) Apply(key, viewer, allUsers: viewer is null);

            // A command can refer to the same group more than once. Change each slot just once.
            var seen = new HashSet<(string, bool)>();
            var rules = command.ExtraRules?.Requirements;
            for (var i = 0; i < rules?.Count; i++)
            {
                if (rules[i].Kind != RequirementKind.Cooldown) continue;
                var timer = CommandTimer.For(command.Id, i, rules[i], person ?? "");
                var personal = timer.Person is not null;
                if (!seen.Add((timer.Key, personal))) continue;
                if (personal && which != Everyone) Apply(timer.Key, person, allUsers: person is null);
                if (!personal && which is Everyone or Everything) Apply(timer.Key, null);
            }
            return SubActionResult.Next;
        }));

        void Apply(string key, string? user, bool allUsers = false)
        {
            if (allUsers)
            {
                if (change == Set) cooldowns.RestartUsers(key, time);
                else if (change == Clear) cooldowns.ClearUsers(key);
                else if (change == Shorten) cooldowns.ShortenUsers(key, time);
                else cooldowns.ExtendUsers(key, time);
                return;
            }
            if (change == Set) cooldowns.Restart(key, user, time);
            else if (change == Clear) cooldowns.Clear(key, user);
            else if (change == Shorten) cooldowns.Shorten(key, user, time);
            else cooldowns.Extend(key, user, time);
        }
    }

    /// <summary>The key the command keeps this viewer's cooldown under. An empty viewer is an error, never everyone.</summary>
    private (string Viewer, string Person) Viewer(ParameterValues p)
    {
        var platform = p["platform"].Trim();
        var user = p["user"].Trim().TrimStart('@');
        if (user.Length == 0 || Unresolved(user)) throw new InvalidOperationException("No viewer given.");
        if (platform.Length == 0 || Unresolved(platform)) throw new InvalidOperationException("No platform given for the viewer.");
        var id = users?.Get(platform, user)?.UserId ?? users?.FindByName(platform, user)?.UserId;
        if (string.IsNullOrEmpty(id)) id = user;
        return (CommandStore.UserKey(platform, id, user), service.Requirements.Person(platform, id));
    }

    private static bool Unresolved(string value) => value.Length > 1 && value[0] == '%' && value[^1] == '%';
}
