using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat.Moderation;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// The other bot could delete the message that ran a chat command. The imported action gets a step for it, which the
/// streamer reads with the others. The report and the import ask the same question.
/// </summary>
internal static class DeleteMessageRule
{
    public const string Setting = "DeleteChatCommandsWhenRun", Kind = "SettingsRequirementModel";
    public const string Note = "The other bot asked to delete the message even if it refused the command. Cuebot tries only when the action starts on Twitch, YouTube or Kick. Messages from you, moderators and VIPs stay.";
    public const string Review = "Read and approve the first step, “Delete the chat message”, before switching the action on.";
    public const string InGame = "The other bot deleted the chat message of this command. Cuebot leaves it.";
    public const string OnlyChat = "It was set to delete the chat message, but only a chat command has one.";
    public const string StepName = "Delete the chat message";

    /// <summary>What it means for this command, or null when the message stayed in the other bot too.</summary>
    public static string? NoteOf(SourceCommand command, SourceFields rule, SourceFields settings) =>
        !CommandImport.IsChat(command) && !GameMapping.IsGame(command) ? rule.Flag("DeleteChatMessageWhenRun") ? OnlyChat : null
        : !Deletes(rule, settings) ? null : GameMapping.IsGame(command) ? InGame : Note;

    /// <summary>The command decides for itself. The setting for all commands counts unless this one opted out.</summary>
    private static bool Deletes(SourceFields rule, SourceFields settings) =>
        rule.Flag("DeleteChatMessageWhenRun") || settings.Flag(Setting) && !rule.Flag("DontDeleteChatMessageWhenRun");

    public static bool UsesSetting(SourceCommand command) => CommandImport.IsChat(command) &&
        command.Requirements.Any(r => r.Kind == Kind && !r.Fields.Flag("DeleteChatMessageWhenRun") && !r.Fields.Flag("DontDeleteChatMessageWhenRun"));

    public static bool Applies(SourceCommand command, SourceFields settings) =>
        CommandImport.IsChat(command) && command.Requirements.Any(r => r.Kind == Kind && Deletes(r.Fields, settings));

    /// <summary>
    /// Only for a message in chat that ran this command: another action or a test can start the action too. A message that
    /// cannot be deleted ends this group and nothing else.
    /// </summary>
    public static void AddTo(ActionDefinition action, Guid command, SourceStepContext context)
    {
        var check = context.Make("core.if", ("left", "%commandId%"), ("operator", "equals"), ("right", command.ToString("D")), ("combine", IfSubAction.All),
            ("left2", "%platform%"), ("operator2", "is one of"), ("right2", "Twitch|YouTube|Kick"),
            ("left3", "%isBroadcaster% %isModerator% %isVip%"), ("operator3", "does not contain"), ("right3", "True"));
        check.Branches[IfSubAction.True] = [context.Make(ModerateSubAction.Id, ("action", ModerateSubAction.Delete))];
        var group = context.Make(GroupSubAction.Id, ("name", StepName));
        group.Branches[GroupSubAction.Steps] = [check];
        action.SubActions.Insert(0, group);
    }
}
