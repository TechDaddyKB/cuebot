using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Chat.Moderation;

/// <summary>
/// Times out, bans, unbans, deletes a message or clears chat on whichever platform the event came from, through
/// <see cref="ModerationService"/>: the same safety rules (the broadcaster, moderators and VIPs are left alone), quota
/// check and mod log as the Chat page. A platform that cannot do it fails the step with the reason.
/// </summary>
public sealed class ModerateSubAction(Func<ModerationService> moderation, Func<UserRegistry?> users) : ISubActionHandler
{
    public const string Id = "chat.moderate";
    public const string Timeout = "Time out";
    public const string Ban = "Ban";
    public const string Unban = "Unban";
    public const string Delete = "Delete message";
    public const string Clear = "Clear chat";

    public string TypeId => Id;
    public string Category => "Chat (all platforms)";
    public string DisplayName => "Moderate (any platform)";

    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("action", "Do", ParameterKind.Choice) { DefaultValue = Timeout, Choices = [Timeout, Ban, Unban, Delete, Clear] },
        new("platform", "Platform") { DefaultValue = "%platform%" },
        new("user", "Viewer") { DefaultValue = "%user%" },
        new("duration", "Time out for (seconds)", ParameterKind.Number) { DefaultValue = "600" },
        new("reason", "Reason"),
        new("messageId", "Message to delete") { DefaultValue = "%messageId%" },
    ];

    public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var action = p["action"] switch
        {
            Timeout => ModerationAction.Timeout,
            Ban => ModerationAction.Ban,
            Unban => ModerationAction.Unban,
            Delete => ModerationAction.Delete,
            Clear => ModerationAction.Clear,
            var other => throw new ArgumentException($"Unknown moderation '{other}'"),
        };
        var platform = Given(p["platform"]) ?? UserVariables.PlatformFromArgs(context.Args)
            ?? throw new InvalidOperationException("No platform to moderate on: start this from a chat event, or pick a platform.");
        var service = moderation();
        var command = new ModerationCommand(platform, action) { Reason = p["reason"] };

        if (ModerationCapability.TargetsUser(action)) command = Target(context, command, p["user"]);
        if (action == ModerationAction.Delete)
        {
            var message = Given(p["messageId"]) ?? Arg(context, "msgId")
                ?? throw new InvalidOperationException("No message to delete: this event did not come with a message.");
            var own = message == Arg(context, "messageId") || message == Arg(context, "msgId");
            command = command with
            {
                MessageId = message,
                MessageText = own ? Arg(context, "message") ?? "" : "",
                TargetUserId = own ? Arg(context, "userId") ?? "" : "",
                TargetName = own ? Arg(context, "user") ?? "" : "",
                TargetRoles = own ? RolesOf(context) : ChatRoles.None,
            };
        }
        if (action == ModerationAction.Timeout)
        {
            if (!double.TryParse(p["duration"], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds is not (> 0 and < 1e9))
                throw new ArgumentException($"'{p["duration"]}' is not a number of seconds.");
            command = command with { Duration = TimeSpan.FromSeconds(seconds) };
        }

        var result = await service.ExecuteAsync(command, ModActor.Automation(context.Action.Name), ct).ConfigureAwait(false);
        context.Args["moderationSuccess"] = result.Ok;
        context.Args["moderationMessage"] = result.Message;
        if (!result.Ok) throw new InvalidOperationException(result.Message);
        return SubActionResult.Next;
    }

    /// <summary>
    /// The viewer the event came from, or another one by name. An empty name is an error, never the caller: a mod typing
    /// the command without a name must not be the one who is timed out.
    /// </summary>
    private ModerationCommand Target(ActionRunContext context, ModerationCommand command, string value)
    {
        var name = Given(value)?.TrimStart('@') ?? "";
        if (name.Length == 0) throw new InvalidOperationException("No viewer given.");
        bool Same(string key) => Arg(context, key)?.Equals(name, StringComparison.OrdinalIgnoreCase) == true;
        var samePlatform = UserVariables.PlatformFromArgs(context.Args) is not { } origin
                           || origin.Equals(command.Platform, StringComparison.OrdinalIgnoreCase);
        if (samePlatform && Arg(context, "userId") is { } callerId && (Same("user") || Same("userName")))
            return command with
            {
                TargetUserId = callerId,
                TargetName = Arg(context, "user") ?? name,
                TargetLogin = Arg(context, "userName") ?? "",
                TargetRoles = RolesOf(context),
            };
        if (users()?.FindByName(command.Platform, name) is { } known)
            return command with
            {
                TargetUserId = known.UserId,
                TargetName = known.DisplayName.Length > 0 ? known.DisplayName : known.UserName,
                TargetLogin = known.UserName,
                TargetRoles = known.Roles,
            };
        // Twitch moderates by id only; the others also accept a name.
        if (command.Platform.Equals("Twitch", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Cuebot has not seen a Twitch viewer named '{name}', so it cannot moderate them.");
        return command with { TargetName = name, TargetLogin = name };
    }

    private static ChatRoles RolesOf(ActionRunContext context)
    {
        var roles = ChatRoles.None;
        bool Is(string key) => string.Equals(VariableResolver.Format(context.Args.GetValueOrDefault(key)), "true", StringComparison.OrdinalIgnoreCase);
        if (Is("isBroadcaster")) roles |= ChatRoles.Broadcaster;
        if (Is("isModerator")) roles |= ChatRoles.Moderator;
        if (Is("isVip")) roles |= ChatRoles.Vip;
        return roles;
    }

    /// <summary>A setting's value, or null when it is empty or still an unknown %variable%.</summary>
    private static string? Given(string value)
    {
        var text = value.Trim();
        return text.Length == 0 || text.Length > 1 && text[0] == '%' && text[^1] == '%' ? null : text;
    }

    private static string? Arg(ActionRunContext context, string key) =>
        VariableResolver.Format(context.Args.GetValueOrDefault(key)) is { Length: > 0 } s ? s : null;
}
