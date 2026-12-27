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
        var key = command.Id.ToString();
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

        var viewer = which == OneViewer ? Viewer(p) : null;
        var cooldowns = service.Cooldowns;
        if (which is Everyone or Everything) Apply(null);
        if (viewer is not null) Apply(viewer);
        if (which is AllViewers or Everything)
        {
            if (change == Set) cooldowns.RestartUsers(key, time);
            else if (change == Clear) cooldowns.ClearUsers(key);
            else if (change == Shorten) cooldowns.ShortenUsers(key, time);
            else cooldowns.ExtendUsers(key, time);
        }
        return Task.FromResult(SubActionResult.Next);

        void Apply(string? user)
        {
            if (change == Set) cooldowns.Restart(key, user, time);
            else if (change == Clear) cooldowns.Clear(key, user);
            else if (change == Shorten) cooldowns.Shorten(key, user, time);
            else cooldowns.Extend(key, user, time);
        }
    }

    /// <summary>The key the command keeps this viewer's cooldown under. An empty viewer is an error, never everyone.</summary>
    private string Viewer(ParameterValues p)
    {
        var platform = p["platform"].Trim();
        var user = p["user"].Trim().TrimStart('@');
        if (user.Length == 0 || Unresolved(user)) throw new InvalidOperationException("No viewer given.");
        if (platform.Length == 0 || Unresolved(platform)) throw new InvalidOperationException("No platform given for the viewer.");
        var id = users?.FindByName(platform, user)?.UserId;
        return CommandStore.UserKey(platform, id is { Length: > 0 } ? id : user, user);
    }

    private static bool Unresolved(string value) => value.Length > 1 && value[0] == '%' && value[^1] == '%';
}
