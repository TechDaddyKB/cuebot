using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Steps about other commands: run one, switch it on or off, set its waiting time, pause them all.</summary>
internal sealed class CommandStep : ISourceStepTranslator
{
    private const string Gone = "The command it is about is no longer in this backup.";
    private const string NotHere = "The command it is about does not come over yet.";

    public IReadOnlyCollection<string> Kinds { get; } = ["CommandActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var fields = step.Fields;
        switch (fields.Choice("ActionType")?.Number)
        {
            case 0: return Run(fields, context);
            case 1: return State(SetActionStateSubAction.Disable);
            case 2: return State(SetActionStateSubAction.Enable);
            case 8: return State(SetActionStateSubAction.Toggle);
            case 3: return GroupState("Disable");
            case 4: return GroupState("Enable");
            case 5: return StepTranslation.Of(context.Make("core.cancelRuns", ("target", CancelRunsSubAction.AllActions), ("keepThisRun", StepTexts.No)));
            case 6: return StepTranslation.Of(context.Make("core.setActionQueuePause", ("queue", QueueChoices.All), ("state", SetActionQueuePauseSubAction.Pause)));
            case 7: return StepTranslation.Of(context.Make("core.setActionQueuePause", ("queue", QueueChoices.All), ("state", SetActionQueuePauseSubAction.Resume)));
            case 9: return StepTranslation.Of(context.Make("core.stop"));
            case 10: return Cooldown(fields, context);
            case 11: return PauseWelcomes(SetActionQueuePauseSubAction.Pause);
            case 12: return PauseWelcomes(SetActionQueuePauseSubAction.Resume);
            default: return StepTranslation.NotYet("Cuebot does not know what it does to the command.");
        }

        StepTranslation PauseWelcomes(string state) =>
            StepTranslation.Of(context.Make("core.setActionQueuePause", ("queue", context.Builder.WelcomeQueue), ("state", state)));

        StepTranslation State(string state)
        {
            if (Target(fields, context, out var problem) is not { } id) return StepTranslation.NotYet(problem);
            var action = context.Make("core.setActionState", ("action", context.Action(id)!), ("state", state));
            // A chat command has two switches in Cuebot. Both have to agree, or viewers are told that nothing is ready.
            return context.Command(id) is { } command
                ? StepTranslation.Of(context.Make("commands.setState", ("command", command), ("state", state)), action)
                : StepTranslation.Of(action);
        }

        StepTranslation GroupState(string state) => fields.Text("CommandGroupName") is { } group
            && context.Builder.CommandGroups.TryGetValue(group.Trim(), out var name) && TransferReferences.IsLiteral(name)
            ? StepTranslation.Of(context.Make("commands.setGroupState", ("group", name), ("state", state)),
                context.Make("core.setActionGroupState", ("group", name), ("state", state)))
            : StepTranslation.NotYet("Cuebot could not find this group among the imported commands.");
    }

    /// <summary>The same question for the report. A step that runs a command follows it there.</summary>
    internal static string? Problem(SourceStep step, SourceProfile source, Func<Guid, SourceCommand?> find)
    {
        if (step.Kind != "CommandActionModel" || step.Fields.Choice("ActionType")?.Number is not (1 or 2 or 8 or 10)) return null;
        return step.Fields.Id("CommandID") is not { } id ? NotChosen(step.Fields) : find(id) is not { } target ? Gone : CommandImport.HasAction(target, source) ? null : NotHere;
    }

    private static string NotChosen(SourceFields fields) =>
        string.IsNullOrEmpty(fields.Text("PreMadeType")) ? "No command is chosen in this step." : "It is about a built-in command of the other bot.";

    private static Guid? Target(SourceFields fields, SourceStepContext context, out string problem)
    {
        problem = "";
        if (fields.Id("CommandID") is { } id)
        {
            if (context.Action(id) is not null) return id;
            problem = context.Builder.FindCommand(id) is null ? Gone : NotHere;
        }
        else problem = NotChosen(fields);
        return null;
    }

    private static StepTranslation Run(SourceFields fields, SourceStepContext context)
    {
        if (Target(fields, context, out var problem) is not { } id) return StepTranslation.NotYet(problem);
        var wait = fields.Flag("WaitForCommandToFinish");
        var run = context.Make("core.runAction", ("action", context.Action(id)!), ("wait", wait ? StepTexts.Yes : StepTexts.No), ("skipDisabled", StepTexts.Yes));
        if (!wait) run.Parameters["useQueue"] = StepTexts.Yes;
        if (context.Text(fields.Text("Arguments")) is { } words && !string.IsNullOrWhiteSpace(words)) run.Parameters["input"] = words;
        if (!fields.Flag("IgnoreUsageRequirements")) run.Parameters[CommandRunCheck.Setting] = StepTexts.Yes;
        return StepTranslation.Of(run);
    }

    private static StepTranslation Cooldown(SourceFields fields, SourceStepContext context)
    {
        if (Target(fields, context, out var problem) is not { } id) return StepTranslation.NotYet(problem);
        var target = context.Builder.FindCommand(id)!;
        var command = context.Command(id);
        if (command is null && target.Requirements.Any(r => r.Kind == "CooldownRequirementModel" && (r.Fields.Choice("Type")?.Number switch
        {
            0 or 1 => r.Fields.Integer("IndividualAmount") > 0,
            2 or 3 => context.Builder.Source.CooldownGroups.Any(g => g.Seconds > 0 &&
                string.Equals(g.Name.Trim(), r.Fields.Text("GroupName")?.Trim(), StringComparison.OrdinalIgnoreCase)),
            _ => false,
        })))
            command = context.Builder.IdOf(target.Id, CommandImport.CommandRole).ToString("D");
        if (command is null) return StepTranslation.NotYet("This command has no waiting time to change.");
        var text = context.Text(fields.Text("Arguments")).Trim();
        if (text.Length == 0 || int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number <= 0)
            return StepTranslation.Of(context.Make("commands.setCooldown", ("command", command), ("change", SetCommandCooldownSubAction.Clear), ("which", SetCommandCooldownSubAction.Everything)));
        if (StepTexts.IsFixed(text) && number <= 0) return StepTranslation.Nothing("Its time is not a whole number.");
        var perPerson = target.Requirements.FirstOrDefault(r => r.Kind == "CooldownRequirementModel")?.Fields.Choice("Type")?.Number is 1 or 3;
        return StepTranslation.Of(context.Make("commands.setCooldown", ("command", command), ("change", SetCommandCooldownSubAction.Set), ("seconds", text),
            ("which", perPerson ? SetCommandCooldownSubAction.OneViewer : SetCommandCooldownSubAction.Everyone)));
    }
}
