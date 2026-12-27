using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Users;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>What follows when a rule applies: strikes, the log, triggers, and the platform.</summary>
public sealed partial class AutoModService
{
    private const int AtOnce = 4;   // calls to one platform
    private static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MessagePause = TimeSpan.FromSeconds(10);
    private static readonly ModActor Actor = ModActor.Automation(LogSource);

    /// <summary>What to do about one message (or a strike a step gave). An empty message id: there is no message.</summary>
    private sealed record Plan(AutoModLogRow Row, ViewerRef Who, ChatRoles Roles, string MessageId, string? ChannelId, string ChatText, Guid? ActionId);

    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _calls = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Task, byte> _running = new();
    private readonly Dictionary<string, DateTimeOffset> _out = new(StringComparer.Ordinal);          // who is timed out or banned, until when
    private readonly Dictionary<string, DateTimeOffset> _lastMessage = new(StringComparer.Ordinal);   // per platform
    private readonly Queue<DateTimeOffset> _actions = new();                                          // of the last minute

    /// <summary>Waits for the work in the background (tests).</summary>
    internal Task WhenIdle() => Task.WhenAll(_running.Keys);

    private void Act(AutoModRules rules, AutoModMessage message, AutoModHit hit)
    {
        var who = new ViewerRef(message.Platform, message.UserId, message.UserName);
        var (plan, level) = Prepare(rules.Settings, who, ChatArgs.RolesOf(message.Args), hit.Rule, hit.Reason, message.IsShared, message.MessageId,
            message.ChannelId, new AutoModLogRow { Text = Shorten(message.Text), Rule = hit.RuleId, Matched = Shorten(hit.Matched) });
        Changed?.Invoke();
        if (plan.Row.WatchOnly) return;
        var args = EventArgs(plan, message.Text);
        args["isSharedChat"] = message.IsShared;
        _bus.Publish(new BotEvent(AutoModEvents.MessageBlocked, args));
        FinishStrike(plan, level, args);
    }

    /// <summary>Decides on everything and writes it down, in one go, so that messages arriving together are counted one by one.</summary>
    private (Plan Plan, StrikeLevel? Level) Prepare(AutoModSettings s, ViewerRef who, ChatRoles roles, AutoModRule rule, string reason,
        bool isShared, string messageId, string? channelId, AutoModLogRow row)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            var isOut = _out.TryGetValue(KeyOf(who), out var until) && until > now;
            StrikeLevel? level = null;
            var strikes = 0;
            if (rule.Strike && !isShared && !isOut)
            {
                strikes = StrikesOf(who, now) + 1;
                level = s.Strikes[Math.Min(strikes, AutoModSettings.StrikeLevels) - 1];
                if (s.Mode == AutoModMode.On) AddStrikes(who, 1, now);
            }
            var action = isShared ? AutoModAction.HideOnly : level is not null && level.Action > rule.Action ? level.Action : rule.Action;
            var seconds = Math.Max(rule.Action == AutoModAction.Timeout ? rule.TimeoutSeconds : 0, level?.Action == AutoModAction.Timeout ? level.TimeoutSeconds : 0);
            var note = isShared ? "From another channel of a shared chat: only kept out of Cuebot." : "";
            if (isOut)
            {
                // Written before the timeout began, or the platform is slow.
                if (action > AutoModAction.Delete) action = AutoModAction.Delete;
                note = "Already timed out or banned.";
            }
            if (s.Mode == AutoModMode.On && action != AutoModAction.HideOnly)
            {
                while (_actions.TryPeek(out var first) && now - first >= TimeSpan.FromMinutes(1)) _actions.Dequeue();
                if (_actions.Count >= s.MaxActionsPerMinute)
                {
                    action = AutoModAction.HideOnly;
                    note = $"More than {s.MaxActionsPerMinute} in one minute: only kept out of Cuebot.";
                }
                else
                {
                    _actions.Enqueue(now);
                    if (action == AutoModAction.Timeout) _out[KeyOf(who)] = now.AddSeconds(seconds);
                    else if (action == AutoModAction.Ban) _out[KeyOf(who)] = now.AddDays(1);
                }
            }
            row = row with
            {
                Time = now, Platform = who.Platform, UserId = who.UserId, UserName = who.UserName, Reason = reason, Strikes = strikes,
                Action = action, TimeoutSeconds = action == AutoModAction.Timeout ? seconds : 0, WatchOnly = s.Mode != AutoModMode.On, Note = note,
            };
            AddRow(row);
            var text = isShared || isOut ? "" : rule.Message.Length > 0 ? rule.Message : level?.Message ?? "";
            return (new(row, who, roles, messageId, channelId, text, level?.ActionId), level);
        }
    }

    private static Dictionary<string, object?> EventArgs(Plan plan, string text) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["platform"] = plan.Who.Platform,
        ["user"] = plan.Who.UserName,
        ["userName"] = plan.Who.UserName,
        ["userId"] = plan.Who.UserId,
        ["message"] = text,
        ["messageId"] = plan.MessageId,
        ["reason"] = plan.Row.Reason,
        ["rule"] = plan.Row.Rule,
        ["matched"] = plan.Row.Matched,
        ["strikes"] = plan.Row.Strikes,
    };

    private void FinishStrike(Plan plan, StrikeLevel? level, Dictionary<string, object?> args)
    {
        if (level is not null)
        {
            args["strikeLevel"] = Math.Min(plan.Row.Strikes, AutoModSettings.StrikeLevels);
            _bus.Publish(new BotEvent(AutoModEvents.Strike, args));
        }
        if (plan.Row.Action == AutoModAction.HideOnly && plan.ChatText.Length == 0 && plan.ActionId is null) return;
        var work = Task.Run(() => CarryOutAsync(plan, args));
        _running.TryAdd(work, 0);
        _ = work.ContinueWith(w => _running.TryRemove(w, out _), TaskScheduler.Default);
    }

    private async Task CarryOutAsync(Plan plan, Dictionary<string, object?> args)
    {
        var notes = new List<string>();
        try
        {
            if (plan.ActionId is { } id) RunAction(id, args, notes);
            var calls = _calls.GetOrAdd(plan.Who.Platform, _ => new(AtOnce));
            await calls.WaitAsync(_stopping.Token).ConfigureAwait(false);
            try
            {
                using var limit = new CancellationTokenSource(CallLimit, _time);
                using var both = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, _stopping.Token);
                await OnPlatformAsync(plan, notes, both.Token).ConfigureAwait(false);
                await SayAsync(plan, notes, both.Token).ConfigureAwait(false);
            }
            finally
            {
                calls.Release();
            }
        }
        catch (OperationCanceledException)
        {
            notes.Add($"{plan.Who.Platform} did not answer in time.");
        }
        catch (Exception ex)
        {
            _log.Warn(LogSource, $"Could not finish on {plan.Who.Platform}: {ex.Message}");
            notes.Add(ex.Message);
        }
        if (notes.Count == 0) return;
        ChangeRow(plan.Row.Id, r => r with { Note = string.Join(" ", new[] { r.Note }.Concat(notes).Where(n => n.Length > 0).Distinct()) });
        Changed?.Invoke();
    }

    private async Task OnPlatformAsync(Plan plan, List<string> notes, CancellationToken ct)
    {
        var action = plan.Row.Action;
        if (action == AutoModAction.HideOnly) return;
        // Deleting comes first: a timeout does not remove the message everywhere.
        if (plan.MessageId.Length > 0) await RunAsync(ModerationAction.Delete).ConfigureAwait(false);
        else if (action == AutoModAction.Delete && plan.Row.Rule.Length > 0) notes.Add($"{plan.Who.Platform} did not say which message it is, so it could not be deleted.");
        if (action == AutoModAction.Delete) return;
        var done = false;
        try
        {
            var result = await RunAsync(action == AutoModAction.Ban ? ModerationAction.Ban : ModerationAction.Timeout).ConfigureAwait(false);
            done = result?.Ok == true;
            if (done && result!.Entry is { } entry) ChangeRow(plan.Row.Id, r => r with { ModLogId = entry.Id });
        }
        finally
        {
            if (!done)
                lock (_gate) _out.Remove(KeyOf(plan.Who));
        }

        async Task<ModerationResult?> RunAsync(ModerationAction what)
        {
            if (_parts.Moderation?.Invoke() is not { } moderation) return null;
            var platform = plan.Who.Platform;
            var cost = moderation.Capability(platform, what).QuotaCost;
            if (!Reserve(moderation, platform, cost, notes)) return null;
            var result = await moderation.ExecuteAsync(new ModerationCommand(platform, what)
            {
                TargetUserId = plan.Who.UserId,
                TargetName = plan.Who.UserName,
                // Whether VIPs are left alone was decided by the rule.
                TargetRoles = plan.Roles & ~ChatRoles.Vip,
                MessageId = what == ModerationAction.Delete ? plan.MessageId : "",
                ChannelId = plan.ChannelId,
                Duration = what == ModerationAction.Timeout ? TimeSpan.FromSeconds(plan.Row.TimeoutSeconds) : null,
                Reason = plan.Row.Reason,
            }, Actor, ct).ConfigureAwait(false);
            if (result.Result == ModResult.Skipped) Release(platform, cost);
            if (!result.Ok) notes.Add(result.Message);
            return result;
        }
    }

    // ---- the chat message ----

    private async Task SayAsync(Plan plan, List<string> notes, CancellationToken ct)
    {
        if (plan.ChatText.Length == 0 || _parts.Chat?.Invoke() is not { } chat) return;
        var platform = plan.Who.Platform;
        lock (_gate)
        {
            // One is enough when many are blocked at once.
            var now = _time.GetUtcNow();
            if (_lastMessage.TryGetValue(platform, out var last) && now >= last && now - last < MessagePause) return;
            _lastMessage[platform] = now;
        }
        if (_parts.Moderation?.Invoke() is { } moderation
            && !Reserve(moderation, platform, moderation.Moderators.ModeratorFor(platform)?.Capability(ModerationAction.Warn).QuotaCost ?? 0, notes)) return;
        try
        {
            await chat.SendAsync(platform, Fill(plan.ChatText, plan), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notes.Add($"The chat message was not sent: {ex.Message}");
        }
    }

    // Not a generated one: those share their helpers with the patterns a preview uses, which may only reach plain code.
    private static readonly Regex Placeholders = new("%(user|reason|strikes|platform)%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>In one pass, so a name like "%reason%" stays what it is.</summary>
    private static string Fill(string text, Plan plan) => Placeholders.Replace(text, m => m.Groups[1].Value.ToLowerInvariant() switch
    {
        "user" => plan.Who.UserName.TrimStart('@'),
        "reason" => plan.Row.Reason,
        "strikes" => ChatArgs.Invariant(plan.Row.Strikes),
        _ => plan.Who.Platform,
    });

    private void RunAction(Guid id, Dictionary<string, object?> args, List<string> notes)
    {
        var action = _parts.Profile?.Snapshot.Actions.FirstOrDefault(a => a.Id == id);
        if (action is null || _parts.Engine?.Invoke() is not { } engine)
        {
            notes.Add("The action of this strike does not exist any more.");
            return;
        }
        if (engine.WhyBlocked(action) is { } block)
        {
            notes.Add(block.Message);
            return;
        }
        _ = engine.RunAsync(action, args, _stopping.Token, LogSource);
    }

    // ---- the daily limit of a platform that counts units ----

    /// <summary>Units used today and the limit, for a platform that has one.</summary>
    public (int Used, int Limit, DateTimeOffset ResetsAt)? UnitsToday(string platform)
    {
        if (_parts.Moderation?.Invoke()?.QuotaFor(platform) is not { } quota) return null;
        lock (_gate) return (Units(platform, quota).Used, _rules.Settings.YouTubeDailyUnits, quota.ResetsAt);
    }

    private AutoModUnits Units(string platform, IPlatformQuota quota)
    {
        var now = _time.GetUtcNow();
        if (!_units.TryGetValue(platform, out var units) || units.ResetsAt <= now) _units[platform] = units = new() { ResetsAt = quota.ResetsAt };
        return units;
    }

    private bool Reserve(ModerationService moderation, string platform, int cost, List<string> notes)
    {
        if (cost <= 0 || moderation.QuotaFor(platform) is not { } quota) return true;
        string? why;
        lock (_gate)
        {
            var units = Units(platform, quota);
            var limit = _rules.Settings.YouTubeDailyUnits;
            why = units.Used + cost > limit ? $"Today's limit of {limit} {platform} units for auto-moderation is used up." : quota.Refuse(cost);
            if (why is null)
            {
                units.Used += cost;
                _dirty = true;
            }
        }
        if (why is null) return true;
        notes.Add(why);
        return false;
    }

    private void Release(string platform, int cost)
    {
        if (cost <= 0) return;
        lock (_gate)
            if (_units.TryGetValue(platform, out var units)) units.Used = Math.Max(0, units.Used - cost);
    }

    // ---- undo ----

    /// <summary>
    /// Takes back what one log row did, for the streamer: lifts the timeout or ban where the platform can, and takes the
    /// strike away. A deleted message cannot come back.
    /// </summary>
    /// <returns>What happened, for the page.</returns>
    public async Task<string> UndoAsync(string rowId, CancellationToken ct = default)
    {
        AutoModLogRow? row;
        lock (_gate) row = _rows.FirstOrDefault(r => r.Id == rowId);
        if (row is null || row.WatchOnly || row.Undone) return "There is nothing to undo.";
        var parts = new List<string>();
        if (row.ModLogId.Length > 0 && _parts.Moderation?.Invoke() is { } moderation)
        {
            var result = await moderation.ExecuteAsync(new ModerationCommand(row.Platform, ModerationAction.Unban)
            {
                TargetUserId = row.UserId, TargetName = row.UserName, UndoesRowId = row.ModLogId,
            }, ModActor.Streamer, ct).ConfigureAwait(false);
            if (!result.Ok) return $"Not undone: {result.Message}";
            parts.Add(result.Message + ".");
        }
        lock (_gate)
        {
            _out.Remove(KeyOf(row.Who));
            if (row.Strikes > 0 && AddStrikes(row.Who, -1, _time.GetUtcNow())) parts.Add("Took the strike away.");
        }
        ChangeRow(row.Id, r => r with { Undone = true });
        if (row.Action != AutoModAction.HideOnly && row.Text.Length > 0 && row.Note.Length == 0) parts.Add("The deleted message cannot come back.");
        Changed?.Invoke();
        return parts.Count > 0 ? string.Join(" ", parts) : "Marked as a mistake.";
    }

    private static string Shorten(string text) => text.Length > 500 ? text[..(char.IsHighSurrogate(text[499]) ? 499 : 500)] : text;
}
