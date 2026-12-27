using System.Collections.Concurrent;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;

namespace Cuebot.Core.Commands;

public sealed partial class CommandService
{
    private readonly Lazy<CommandRequirements> _requirements;
    private readonly Func<ActionEngine>? _engine;

    /// <summary>Paid commands whose runs have not all ended, with the runs they wait for.</summary>
    private readonly ConcurrentDictionary<Task, ConcurrentDictionary<Guid, TaskCompletionSource<ActionRunRecord>>> _open = new();
    private ActionEngine? _running;   // kept, because services cannot be asked for any more while closing
    private volatile bool _closing;

    private void ApplyRules(CommandDefinition command, CommandMatch match, IReadOnlyDictionary<string, object?> chat,
        List<BotEvent> results)
    {
        var engine = _engine?.Invoke();
        var args = CommandArgs(command, match, chat);
        var targets = engine?.Actions.Where(a => a.Enabled && a.Triggers.Any(t => t.Enabled &&
            string.Equals(t.Type, TriggeredEvent, StringComparison.OrdinalIgnoreCase) &&
            _live.Allows(t.OnlyWhileLive, t.LivePlatforms) &&
            CommandTriggers.Matches(args, t.Settings.GetValueOrDefault("command") ?? "")) &&
            // A locked action made for this command has already held it back. One that listens to every command must not.
            engine.WhyBlocked(a) is null).ToArray() ?? [];
        var admission = engine is not null && targets.Length == 0 && string.IsNullOrWhiteSpace(command.Reply)
            ? new CommandAdmission(new("There isn't an action or reply ready for this command."))
            : _requirements.Value.CheckAndCharge(command, chat, match, targets);
        if (!admission.Allowed)
        {
            var failure = admission.Failure ?? new($"This needs {ChatArgs.Invariant(admission.Needed)} more viewer{(admission.Needed == 1 ? "" : "s")}.",
                command.ExtraRules!.Requirements!.FindIndex(r => r.Kind == RequirementKind.Viewers));
            if (FailureEvent(command, args, failure, admission.Waiting) is not { } hint) return;
            if (!admission.Waiting) results.Add(hint);
            _bus.Publish(hint);
            return;
        }
        try
        {
            var events = admission.Runs.Select(run => Trigger(command, run.Match,
                CommandStore.UserKey(run.Platform, run.Id, run.User), CommandArgs(command, run.Match, run.Chat), run.Inputs, run.Rank)).ToArray();
            results.AddRange(events);
            if (engine is null)
            {
                foreach (var e in events) _bus.Publish(e);
            }
            else
            {
                var runs = new ConcurrentDictionary<Guid, TaskCompletionSource<ActionRunRecord>>();
                var delivery = DeliverAsync(engine, events, admission, command.ExtraRules!.RefundOnFailure, runs);
                if (delivery.IsCompleted) return;
                _running = engine;
                _open[delivery] = runs;
                _ = delivery.ContinueWith(t => _open.TryRemove(t, out _), TaskScheduler.Default);
            }
        }
        catch
        {
            admission.Refund();
            throw;
        }
    }

    // Dispatch is synchronous, but a selected run may wait in a queue or finish before Publish returns.
    // Record its id before either can happen. Never use a viewer-controlled argument as a refund token.
    private async Task DeliverAsync(ActionEngine engine, BotEvent[] events, CommandAdmission admission, bool refundOnFailure,
        ConcurrentDictionary<Guid, TaskCompletionSource<ActionRunRecord>> runs)
    {
        var delivered = 0;
        void Completed(ActionRunRecord record)
        {
            if (runs.TryGetValue(record.RunId, out var source)) source.TrySetResult(record);
        }
        engine.RunCompleted += Completed;
        try
        {
            for (var i = 0; i < events.Length && !_closing; i++)
            {
                var (e, started, failed) = (events[i], false, false);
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
                if (!started || failed && refundOnFailure) admission.Refund(admission.Runs[i]);
                delivered = i + 1;
            }
        }
        catch (Exception ex)
        {
            _log.Error(Source, "Command delivery failed", ex);
        }
        finally
        {
            engine.RunCompleted -= Completed;
            foreach (var run in admission.Runs.Skip(delivered)) admission.Refund(run);
        }
    }

    /// <summary>Cuebot closes: end what is still waiting now, while the points it gives back can still be saved.</summary>
    private void RefundWaiting()
    {
        _closing = true;
        foreach (var id in _open.Values.SelectMany(runs => runs.Keys)) _running!.Cancel(id);
        if (!Task.WhenAll(_open.Keys).Wait(TimeSpan.FromSeconds(2)))
            _log.Warn(Source, "Some commands were still running while closing; their points were not given back");
    }

    /// <summary>The event for a refused command (or, for people who wait for others, just the hint), unless one was recent.</summary>
    private BotEvent? FailureEvent(CommandDefinition command, Dictionary<string, object?> args, CommandFailure failure, bool waiting)
    {
        var rules = command.ExtraRules!;
        var feedback = rules.Feedback ?? new();
        var rule = failure.Index >= 0 ? rules.Requirements?[failure.Index] : null;
        var scope = feedback.Scope switch
        {
            CommandErrorScope.Command => command.Id.ToString(),
            CommandErrorScope.Kind => "kind:" + rule?.Kind,
            CommandErrorScope.Global => "all",
            _ => $"{command.Id}:{ChatArgs.Invariant(failure.Index)}",
        };
        if (!Cooldowns.TryStart("hint:" + scope, "", TimeSpan.FromSeconds(Math.Max(1, feedback.Seconds)),
            TimeSpan.Zero).Allowed) return null;
        var text = !string.IsNullOrWhiteSpace(rule?.FailureReply) ? rule.FailureReply :
            !waiting && !string.IsNullOrWhiteSpace(feedback.DefaultReply) ? feedback.DefaultReply : failure.Reason;
        foreach (var (key, value) in failure.Variables ?? new Dictionary<string, object?>()) args.TryAdd(key, value);
        // A template, so the viewer's name goes in as a variable and is never read as one.
        var name = args.GetString("userName").Length > 0 ? "userName" : "user";
        string? reply = null;
        if (feedback.Scope != CommandErrorScope.Silent && !args.GetBool("isBot") && !args.GetBool("isBotAccount") && !args.GetBool("isInternal"))
            reply = (feedback.MentionViewer && UserName(args).Length > 0 ? $"@%{name}%: " : "") + text.Trim();
        if (waiting) return new(WaitingEvent, args) { FailureReply = reply };
        args["deniedReason"] = failure.Reason;
        if (failure.Remaining <= TimeSpan.Zero) return new(DeniedEvent, args) { FailureReply = reply };
        args["remaining"] = args["cooldownLeft"] = (int)Math.Ceiling(failure.Remaining.TotalSeconds);
        if (rule is not null) args["cooldownType"] = rule.Cooldown.ToString();
        else
        {
            var key = command.Id.ToString();
            var userKey = CommandStore.UserKey(args.GetString("platform"), args.GetString("userId"), UserName(args));
            var waits = _requirements.Value.Cooldowns;
            var (global, user) = (waits.GlobalRemaining(key), waits.UserRemaining(key, userKey));
            args["cooldownType"] = (global >= user ? CooldownKind.Global : CooldownKind.User).ToString();
            args["globalCooldownLeft"] = (int)Math.Ceiling(global.TotalSeconds);
            args["userCooldownLeft"] = (int)Math.Ceiling(user.TotalSeconds);
        }
        args["remainingMs"] = (long)Math.Ceiling(failure.Remaining.TotalMilliseconds);
        return new(CooldownEvent, args) { FailureReply = reply };
    }
}
