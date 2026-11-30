using System.Text;
using Cuebot.App.Diagnostics;
using Cuebot.Core.Actions;

namespace Cuebot.App.ViewModels.History;

/// <summary>
/// A run as text for the clipboard. Secrets, account names and ids, e-mail addresses and the home folder are removed, also
/// where a step's error repeats a variable's value.
/// </summary>
public static class RunReport
{
    public static string Text(ActionRunEntry run)
    {
        var accounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var secrets = new HashSet<string>(StringComparer.Ordinal);
        var all = run.ArgsWhenQueued.Concat(run.ArgsAfterRun ?? new Dictionary<string, object?>());
        foreach (var (name, value) in all)
        {
            var text = VariableResolver.Format(value);
            if (SecretScrubber.IsSecretName(name)) Collect(secrets, text);
            else if (SecretScrubber.IsAccountName(name)) Collect(accounts, text);
        }
        var scrub = new ScrubOptions { KnownAccountNames = accounts };

        var sb = new StringBuilder();
        sb.AppendLine($"{run.ActionName}: {run.State}");
        sb.AppendLine($"Trigger: {run.Source} · Queue: {run.Queue} · Queued: {run.QueuedAt:yyyy-MM-dd HH:mm:ss}");
        if (run.Error is { Length: > 0 } error) sb.AppendLine($"Error: {error}");
        var steps = run.Steps;
        if (steps.Count > 0)
        {
            sb.AppendLine().AppendLine("Steps");
            foreach (var step in steps)
            {
                var row = RunStepRow.From(step);
                sb.Append(' ', 2 * row.Depth).Append($"{row.Number}. {row.Name}: {row.StateText}");
                if (row.Duration.Length > 0) sb.Append($" ({row.Duration})");
                if (row.HasDetail) sb.Append($" - {row.Detail}");
                if (row.HasError) sb.Append($" - {row.Error}");
                sb.AppendLine();
            }
            if (run.OmittedSteps > 0) sb.AppendLine($"({run.OmittedSteps} more steps are no longer listed)");
        }
        var body = Scrub(sb.ToString(), secrets, scrub);

        var vars = new StringBuilder();
        Variables(vars, "Variables when queued", run.ArgsWhenQueued, secrets, scrub);
        if (run.ArgsAfterRun is { } after) Variables(vars, "Variables after the run", after, secrets, scrub);
        return body + vars;
    }

    private static void Variables(StringBuilder sb, string title, IReadOnlyDictionary<string, object?> args, HashSet<string> secrets, ScrubOptions scrub)
    {
        sb.AppendLine().AppendLine(title);
        foreach (var (name, value) in args.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var text = VariableResolver.Format(value);
            var shown = text.Length == 0 ? ""
                : SecretScrubber.IsSecretName(name) ? SecretScrubber.Redacted
                : SecretScrubber.IsAccountName(name) ? SecretScrubber.AccountPlaceholder
                : Scrub(text, secrets, scrub);
            sb.AppendLine($"{name} = {shown}");
        }
    }

    private static string Scrub(string text, HashSet<string> secrets, ScrubOptions scrub)
    {
        foreach (var secret in secrets.OrderByDescending(s => s.Length)) text = text.Replace(secret, SecretScrubber.Redacted, StringComparison.Ordinal);
        return SecretScrubber.ScrubText(text, scrub);
    }

    private static void Collect(HashSet<string> into, string text)
    {
        if (text.Length >= 4) into.Add(text);   // shorter values would blank out unrelated text
    }
}
