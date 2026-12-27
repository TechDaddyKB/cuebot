using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;

namespace Cuebot.Core.Commands;

/// <summary>
/// "Run action" with "Check the rules of its command": the target runs only when its chat command would run for this viewer
/// too, and costs the same. Does nothing for a step without that setting.
/// </summary>
internal sealed class CommandRunCheck(CommandStore store, Func<CommandService> commands) : IRunActionCheck
{
    public const string Setting = "checkRules";

    public async Task<string?> WhyNotAsync(ActionRunContext context, ActionDefinition target, IReadOnlyDictionary<string, object?> args,
        ParameterValues parameters, CancellationToken ct) =>
        (await AdmitAsync(context, target, args, parameters, ct).ConfigureAwait(false)).WhyNot;

    public Task<RunAdmission> AdmitAsync(ActionRunContext context, ActionDefinition target, IReadOnlyDictionary<string, object?> args,
        ParameterValues parameters, CancellationToken ct)
    {
        if (!parameters.GetBool(Setting)) return Task.FromResult(RunAdmission.Free);
        var names = target.Triggers.Where(t => t.Enabled && string.Equals(t.Type, CommandService.TriggeredEvent, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Settings.GetValueOrDefault("command")?.Trim() ?? "").Where(n => n.Length > 0).ToArray();
        if (names.Length == 0) return Task.FromResult(RunAdmission.Free);
        // Rules that are gone cannot be checked, so they must not count as passed.
        return names.Select(store.Find).FirstOrDefault(c => c is not null) is { } command
            ? commands().AdmitAsync(command, target, args, ct)
            : Task.FromResult(new RunAdmission($"The command of '{target.Name}' is gone, so its rules cannot be checked"));
    }
}
