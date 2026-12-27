using System.Collections.Concurrent;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;

namespace Cuebot.Core.Commands;

public sealed partial class CommandService
{
    private readonly Lazy<CommandRequirements> _requirements;
    private readonly Func<ActionEngine>? _engine;

    private void ApplyRules(CommandDefinition command, CommandMatch match, IReadOnlyDictionary<string, object?> chat,
        List<BotEvent> results)
    {
        var engine = _engine?.Invoke();
        var args = CommandArgs(command, match, chat);
        var targets = engine?.Actions.Where(a => a.Enabled && a.Triggers.Any(t => t.Enabled &&
            string.Equals(t.Type, TriggeredEvent, StringComparison.OrdinalIgnoreCase) &&
            _live.Allows(t.OnlyWhileLive, t.LivePlatforms) &&
            CommandTriggers.Matches(args, t.Settings.GetValueOrDefault("command") ?? ""))).ToArray() ?? [];
        var admission = engine is not null && targets.Length == 0 && string.IsNullOrWhiteSpace(command.Reply)
            ? new CommandAdmission(new("There isn't an action or reply ready for this command."))
            : _requirements.Value.CheckAndCharge(command, chat, match, targets);
        if (admission.Failure is { } failure)
        {
            var denied = FailureEvent(command, args, failure);
            if (denied is null) return;
            results.Add(denied);
            _bus.Publish(denied);
        }
        if (!admission.Allowed) return;
        try
        {
            var events = admission.Runs.Select(run => Trigger(command, run.Match,
                CommandStore.UserKey(run.Platform, run.Id, run.User), CommandArgs(command, run.Match, run.Chat), run.Inputs)).ToArray();
            results.AddRange(events);
            if (engine is null)
            {
                foreach (var e in events) _bus.Publish(e);
            }
            else _ = DeliverAsync(engine, events, admission, command.ExtraRules!.RefundOnFailure);
        }
        catch
        {
            admission.Refund();
            throw;
        }
    }

    // Dispatch is synchronous, but a selected run may wait in a queue or finish before Publish returns.
    // Record its id before either can happen. Never use a viewer-controlled argument as a refund token.
    private async Task DeliverAsync(ActionEngine engine, BotEvent[] events, CommandAdmission admission, bool refundOnFailure)
    {
        var runs = new ConcurrentDictionary<Guid, TaskCompletionSource<ActionRunRecord>>();
        var started = false;
        var failed = false;
        void Completed(ActionRunRecord record)
        {
            if (runs.TryGetValue(record.RunId, out var source)) source.TrySetResult(record);
        }
        engine.RunCompleted += Completed;
        try
        {
            foreach (var e in events)
            {
                e.RunSelected = id => runs[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                try { _bus.Publish(e); }
                finally { e.RunSelected = null; }
                if (e.Reply is { } sent)
                {
                    var ok = await sent.ConfigureAwait(false);
                    started |= ok;
                    failed |= !ok;
                    e.Reply = null;
                }
                foreach (var source in runs.Values)
                {
                    var record = await source.Task.ConfigureAwait(false);
                    started |= record.StartedAt.HasValue;
                    failed |= !record.Success;
                }
                runs.Clear();
            }
        }
        catch (Exception ex)
        {
            failed = true;
            _log.Error(Source, "Command delivery failed", ex);
        }
        finally
        {
            engine.RunCompleted -= Completed;
            if (!started || failed && refundOnFailure) admission.Refund();
        }
    }

    private BotEvent? FailureEvent(CommandDefinition command, Dictionary<string, object?> args, CommandFailure failure)
    {
        var rules = command.ExtraRules!;
        var feedback = rules.Feedback ?? new();
        var rule = failure.Index >= 0 ? rules.Requirements?[failure.Index] : null;
        var scope = feedback.Scope switch
        {
            CommandErrorScope.Rule => $"{command.Id}:{ChatArgs.Invariant(failure.Index)}",
            CommandErrorScope.Command => command.Id.ToString(),
            CommandErrorScope.Kind => "kind:" + rule?.Kind,
            CommandErrorScope.Global => "all",
            _ => null,
        };
        if (scope is null || !Cooldowns.TryStart("hint:" + scope, "", TimeSpan.FromSeconds(Math.Max(1, feedback.Seconds)),
            TimeSpan.Zero).Allowed) return null;
        var text = !string.IsNullOrWhiteSpace(rule?.FailureReply) ? rule.FailureReply :
            !string.IsNullOrWhiteSpace(feedback.DefaultReply) ? feedback.DefaultReply : failure.Reason;
        var name = UserName(args);
        string? reply = null;
        if (!args.GetBool("isBot") && !args.GetBool("isBotAccount") && !args.GetBool("isInternal"))
            reply = (feedback.MentionViewer && name.Length > 0 ? $"@{name}: " : "") + text.Trim();
        args["deniedReason"] = failure.Reason;
        if (failure.Remaining <= TimeSpan.Zero) return new(DeniedEvent, args) { FailureReply = reply };
        args["cooldownType"] = rule?.Cooldown.ToString() ?? "Command";
        args["remaining"] = args["cooldownLeft"] = (int)Math.Ceiling(failure.Remaining.TotalSeconds);
        args["remainingMs"] = (long)Math.Ceiling(failure.Remaining.TotalMilliseconds);
        return new(CooldownEvent, args) { FailureReply = reply };
    }
}
