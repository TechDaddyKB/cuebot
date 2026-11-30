using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;

namespace Cuebot.Core.Actions;

/// <summary>What became of one trigger when an event came in.</summary>
public enum DispatchOutcome
{
    /// <summary>The action was started (it may still wait in its queue).</summary>
    Ran,

    /// <summary>The action is turned off.</summary>
    ActionOff,

    /// <summary>The trigger is turned off.</summary>
    TriggerOff,

    /// <summary>No module offers this trigger type.</summary>
    UnknownTrigger,

    /// <summary>The trigger listens for other events.</summary>
    WrongEvent,

    /// <summary>"Only while live" is on and nothing it counts is live.</summary>
    NotLive,

    /// <summary>The trigger's settings do not match the event.</summary>
    Filtered,

    /// <summary>The event matches, but a cooldown or another limit the trigger keeps held it back.</summary>
    HeldBack,

    /// <summary>Checking the trigger failed.</summary>
    Failed,

    /// <summary>A trigger of the same type with a narrower range took the event.</summary>
    LessSpecific,

    /// <summary>Another trigger of the same action already started it for this event.</summary>
    AlreadyStarted,
}

/// <summary>
/// Optional: a trigger type that remembers something between events (a cooldown, the last value). The engine calls
/// this <see cref="Matches"/> instead of <see cref="ITriggerType.Matches"/>, so that explaining a trigger can ask
/// without using the cooldown up.
/// </summary>
public interface IStatefulTriggerType : ITriggerType
{
    /// <param name="commit">False only asks: nothing may change.</param>
    /// <param name="heldBack">When the settings match but the kept state says no: why, as a short sentence.</param>
    bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args, bool commit, out string? heldBack);
}

public enum TriggerCheckKind { Action, Trigger, Event, Platform, Live, Filter, HeldBack, Specificity, Error, Queue }

/// <summary>One line of an explanation: what was checked, how it went (null = a note), and the values it compared.</summary>
public sealed record TriggerCheck(TriggerCheckKind Kind, bool? Passed, string Text);

/// <summary>One trigger's explanation.</summary>
public sealed record TriggerExplanation(Guid TriggerId, string Title, DispatchOutcome Outcome, IReadOnlyList<TriggerCheck> Checks)
{
    /// <summary>The line that decided it: the first failed check, or why it would run.</summary>
    public string Summary => Checks.FirstOrDefault(c => c.Passed == false)?.Text ?? TriggerEvaluator.Text(Outcome);
}

/// <summary>Would (or why would not) this event start the action.</summary>
public sealed record ActionExplanation(Guid ActionId, string ActionName, IReadOnlyList<TriggerExplanation> Triggers, IReadOnlyList<TriggerCheck> Notes)
{
    public bool WouldRun => Triggers.Any(t => t.Outcome is DispatchOutcome.Ran or DispatchOutcome.AlreadyStarted);

    /// <summary>Why checking itself failed, or null.</summary>
    public string? Error { get; init; }
}

/// <summary>
/// The rules that decide whether a trigger starts its action, in one place: <see cref="ActionEngine.Dispatch"/> runs them
/// for real and <see cref="ActionEngine.Explain"/> asks them with <c>commit: false</c> and a report.
/// </summary>
internal sealed class TriggerEvaluator(Registry registry, StreamLiveState live, AppLog log, string source)
{
    /// <summary>The trigger's type when it listens for this event; a trigger that does not is no candidate for it.</summary>
    public ITriggerType? Listener(TriggerDefinition trigger, BotEvent e) =>
        registry.GetTrigger(trigger.Type) is { } type && type.EventTypes.Contains(e.Type) ? type : null;

    /// <summary>
    /// Checks one trigger that listens for the event. Without a report it stops at the first "no"; with one every check is
    /// made and written down.
    /// </summary>
    public DispatchOutcome Evaluate(ActionDefinition action, TriggerDefinition trigger, ITriggerType type, BotEvent e, bool commit,
        List<TriggerCheck>? report, out TriggerMatch? match, out string? detail)
    {
        match = null;
        detail = null;
        DispatchOutcome? failed = null;

        if (!action.Enabled) failed = DispatchOutcome.ActionOff;
        if (report is null && failed is not null) return failed.Value;
        report?.Add(new(TriggerCheckKind.Action, action.Enabled, action.Enabled ? "The action is on." : "The action is turned off."));

        if (!trigger.Enabled) failed ??= DispatchOutcome.TriggerOff;
        if (report is null && failed is not null) return failed.Value;
        report?.Add(new(TriggerCheckKind.Trigger, trigger.Enabled, trigger.Enabled ? "The trigger is on." : "The trigger is turned off."));

        report?.Add(new(TriggerCheckKind.Event, true, $"It listens for this event ({e.Type})."));

        var allowed = live.Allows(trigger.OnlyWhileLive, trigger.LivePlatforms); // "Test trigger" skips this
        if (!allowed) failed ??= DispatchOutcome.NotLive;
        if (report is null && failed is not null) return failed.Value;
        if (trigger.OnlyWhileLive) report?.Add(new(TriggerCheckKind.Live, allowed, LiveText(trigger, allowed)));

        var args = new Dictionary<string, object?>(e.Args, StringComparer.OrdinalIgnoreCase);
        var settings = ParameterValues.From(type.Parameters, trigger.Settings);
        bool matched;
        string? heldBack;
        try
        {
            matched = Ask(type, e, trigger, settings, args, commit, out heldBack);
        }
        catch (Exception ex)
        {
            if (commit) log.Error(source, $"Trigger '{type.DisplayName}' on '{action.Name}' failed", ex);
            detail = ex.Message;
            report?.Add(new(TriggerCheckKind.Error, false, $"Checking its settings failed: {ex.Message}"));
            return failed ?? DispatchOutcome.Failed;
        }
        if (matched)
        {
            report?.Add(new(TriggerCheckKind.Filter, true, trigger.Settings.Count == 0 ? "It has no settings to match." : "Its settings match this event."));
            if (failed is not null) return failed.Value;
            match = new TriggerMatch(action, trigger, type, args, RangeTriggers.Width(type, settings));
            return DispatchOutcome.Ran;
        }
        if (heldBack is not null)
        {
            detail = heldBack;
            report?.Add(new(TriggerCheckKind.Filter, true, "Its settings match this event."));
            report?.Add(new(TriggerCheckKind.HeldBack, false, heldBack));
            return failed ?? DispatchOutcome.HeldBack;
        }
        if (report is not null)
        {
            foreach (var text in FilterProbe.Explain(type, trigger, e)) report.Add(new(TriggerCheckKind.Filter, false, text));
        }
        return failed ?? DispatchOutcome.Filtered;
    }

    /// <summary>The trigger type's own filter.</summary>
    internal static bool Ask(ITriggerType type, BotEvent e, TriggerDefinition trigger, ParameterValues settings,
        Dictionary<string, object?> args, bool commit, out string? heldBack)
    {
        heldBack = null;
        return type is IStatefulTriggerType stateful
            ? stateful.Matches(e, trigger, settings, args, commit, out heldBack)
            : type.Matches(e, trigger, settings, args);
    }

    /// <summary>
    /// Which of the matches start their action: the narrowest range per trigger type (unless "Always run"), and one run per
    /// action per event.
    /// </summary>
    public static IEnumerable<(TriggerMatch Match, DispatchOutcome Outcome)> Choose(IReadOnlyList<TriggerMatch> matches)
    {
        if (matches.Count == 0) yield break;
        var narrowest = RangeTriggers.Narrowest(matches);
        var started = new HashSet<Guid>();
        foreach (var m in matches)
        {
            yield return !RangeTriggers.IsMostSpecific(m, narrowest) ? (m, DispatchOutcome.LessSpecific)
                : started.Add(m.Action.Id) ? (m, DispatchOutcome.Ran)
                : (m, DispatchOutcome.AlreadyStarted);
        }
    }

    /// <summary>Why a trigger that listens for other events is not started by this one.</summary>
    public static void ReportWrongEvent(List<TriggerCheck> report, ITriggerType type, BotEvent e)
    {
        var wanted = type.EventTypes.ToArray();
        var platforms = wanted.Select(Platform).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!platforms.Contains(Platform(e.Type), StringComparer.OrdinalIgnoreCase))
            report.Add(new(TriggerCheckKind.Platform, false,
                $"It belongs to {type.Category} and listens for {string.Join(" or ", wanted)}; this event is {e.Type}."));
        else
            report.Add(new(TriggerCheckKind.Event, false, $"It listens for {string.Join(" or ", wanted)}; this event is {e.Type}."));

        static string Platform(string eventType) => eventType.Split('.')[0];
    }

    private static string LiveText(TriggerDefinition trigger, bool allowed)
    {
        var where = trigger.LivePlatforms is { Count: > 0 } platforms ? string.Join(" or ", platforms) : "a connected platform";
        return allowed ? $"You are live on {where}." : $"It runs only while you are live on {where}, and you are not.";
    }

    /// <summary>The short wording of an outcome.</summary>
    public static string Text(DispatchOutcome outcome) => outcome switch
    {
        DispatchOutcome.Ran => "Everything matches: the action runs.",
        DispatchOutcome.ActionOff => "The action is turned off.",
        DispatchOutcome.TriggerOff => "The trigger is turned off.",
        DispatchOutcome.UnknownTrigger => "Cuebot does not know this trigger type.",
        DispatchOutcome.WrongEvent => "The trigger listens for other events.",
        DispatchOutcome.NotLive => "It runs only while you are live, and you were not.",
        DispatchOutcome.Filtered => "The trigger's settings do not match this event.",
        DispatchOutcome.HeldBack => "A cooldown held it back.",
        DispatchOutcome.Failed => "Checking the trigger failed.",
        DispatchOutcome.LessSpecific => "A trigger of the same type with a narrower range took this event.",
        DispatchOutcome.AlreadyStarted => "Another trigger already started this action for this event.",
        _ => outcome.ToString(),
    };
}

/// <summary>
/// Finds which settings of a trigger an event does not meet by asking the trigger's own filter: it runs it once while
/// noting what the filter reads, then again with one setting at a time changed. The setting whose change lets the event
/// through is the one that said no. So the filter stays the only copy of its rule. Nothing is committed.
/// </summary>
internal static class FilterProbe
{
    private const int MaxRuns = 300;
    private const int MaxValueLength = 120;

    public static IReadOnlyList<string> Explain(ITriggerType type, TriggerDefinition trigger, BotEvent e)
    {
        try
        {
            return new Probe(type, trigger, e).Explain();
        }
        catch (Exception ex)
        {
            return [$"The trigger's settings do not match this event ({ex.Message})."];
        }
    }

    private sealed class Probe(ITriggerType type, TriggerDefinition trigger, BotEvent e)
    {
        private readonly Dictionary<string, ParameterDescriptor> _parameters =
            type.Parameters.GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        private int _runs;

        public IReadOnlyList<string> Explain()
        {
            var changed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>();
            var trace = Run(changed);
            if (trace.Matched) return ["Its settings match this event now, but did not when it came in."];
            while (!trace.Matched && _runs < MaxRuns)
            {
                if (Relax(trace, changed) is not { } step) break;
                lines.Add(Line(trace, step.Key));
                changed[step.Key] = step.Value;
                trace = step.After;
            }
            if (!trace.Matched && lines.Count == 0) lines.Add(Unknown(trace));
            return lines;
        }

        /// <summary>The setting to blame: changing it lets the event through, or at least past the point it stopped.</summary>
        private (string Key, string Value, Trace After)? Relax(Trace trace, Dictionary<string, string> changed)
        {
            (string, string, Trace)? further = null;
            var settings = trace.Reads.Where(r => r.IsSetting && !changed.ContainsKey(r.Key)).Select(r => r.Key)
                .Reverse().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var key in settings)
            {
                if (!_parameters.TryGetValue(key, out var p)) continue;
                foreach (var value in Alternatives(p, Raw(p), trace))
                {
                    if (_runs >= MaxRuns) return further;
                    var after = Run(new Dictionary<string, string>(changed, StringComparer.OrdinalIgnoreCase) { [key] = value });
                    if (after.Matched) return (key, value, after);
                    if (further is null && after.Reads.Count > trace.Reads.Count && !after.Threw) further = (key, value, after);
                }
            }
            return further;
        }

        private IEnumerable<string> Alternatives(ParameterDescriptor p, string raw, Trace trace)
        {
            IEnumerable<string> options = p.Kind switch
            {
                ParameterKind.Boolean => [bool.TryParse(raw, out var on) && on ? "false" : "true"],
                ParameterKind.Number => [p.DefaultValue, "0", "", "-1000000000", "1000000000", .. Values(trace)],
                ParameterKind.Choice => [p.DefaultValue, "Any", "", .. p.Choices.Take(12), .. Values(trace)],
                _ => [p.DefaultValue, "", .. Values(trace)],
            };
            return options.Where(o => o != raw).Distinct(StringComparer.Ordinal);
        }

        /// <summary>The event's own values: a text setting that must equal one of them is met by it.</summary>
        private static IEnumerable<string> Values(Trace trace) =>
            trace.Reads.Where(r => !r.IsSetting && r.Found).Select(r => VariableResolver.Format(r.Value)).Where(v => v.Length is > 0 and < 500).Reverse().Take(6);

        private string Line(Trace trace, string key)
        {
            var p = _parameters[key];
            var setting = $"{p.Label} is {Shown(p, Raw(p))}";
            var actual = ReadsFor(trace, key);
            return actual.Count == 0 ? $"{setting}, which this event does not match." : $"{setting}, but this event has {string.Join(" and ", actual)}.";
        }

        /// <summary>The event values a setting was compared with: those read after it, else the one read just before it.</summary>
        private static IReadOnlyList<string> ReadsFor(Trace trace, string key)
        {
            var at = trace.Reads.FindIndex(r => r.IsSetting && string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
            var reads = trace.Reads.Skip(at + 1).Where(r => !r.IsSetting).ToList();
            if (reads.Count == 0 && trace.Reads.Take(at).LastOrDefault(r => !r.IsSetting) is { } before) reads.Add(before);
            return reads.DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase).TakeLast(3).Select(Shown).ToArray();
        }

        private string Unknown(Trace trace)
        {
            var settings = trace.Reads.Where(r => r.IsSetting && _parameters.ContainsKey(r.Key)).DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
                .Select(r => $"{_parameters[r.Key].Label} is {Shown(_parameters[r.Key], Raw(_parameters[r.Key]))}").TakeLast(3).ToArray();
            var values = trace.Reads.Where(r => !r.IsSetting).DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase).TakeLast(3).Select(Shown).ToArray();
            var text = "The trigger's settings do not match this event";
            if (settings.Length > 0) text += $": {string.Join(", ", settings)}";
            if (values.Length > 0) text += $"; this event has {string.Join(", ", values)}";
            return text + ".";
        }

        private string Raw(ParameterDescriptor p) => p.Canonical(trigger.Settings.TryGetValue(p.Key, out var v) ? v : p.DefaultValue);

        private static string Shown(ParameterDescriptor p, string value) => p.Kind switch
        {
            ParameterKind.Boolean => bool.TryParse(value, out var on) && on ? "on" : "off",
            ParameterKind.Number when value.Length > 0 => value,
            _ => value.Length == 0 ? "empty" : $"\"{Short(p.ChoiceLabel(value))}\"",
        };

        private static string Shown(Read r) => !r.Found ? $"no {r.Key}"
            : r.Value is string s ? $"{r.Key} = \"{Short(s)}\""
            : $"{r.Key} = {Short(VariableResolver.Format(r.Value))}";

        private static string Short(string text)
        {
            text = text.ReplaceLineEndings(" ");
            return text.Length > MaxValueLength ? text[..(MaxValueLength - 3)] + "..." : text;
        }

        private Trace Run(Dictionary<string, string> changed)
        {
            _runs++;
            var trace = new Trace();
            var raw = new Dictionary<string, string>(trigger.Settings, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in changed) raw[key] = value;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in type.Parameters) values[d.Key] = d.Canonical(raw.TryGetValue(d.Key, out var v) ? v : d.DefaultValue);
            var copy = new TriggerDefinition
            {
                Id = trigger.Id, Type = trigger.Type, Enabled = trigger.Enabled, Settings = raw, AlwaysRun = trigger.AlwaysRun,
                OnlyWhileLive = trigger.OnlyWhileLive, LivePlatforms = trigger.LivePlatforms,
            };
            try
            {
                trace.Matched = TriggerEvaluator.Ask(type, new BotEvent(e, new Recording<object?>(e.Args, (k, f, v) => trace.Reads.Add(new Read(false, k, f, v)))),
                    copy, new ParameterValues(new Recording<string>(values, (k, f, v) => trace.Reads.Add(new Read(true, k, f, v)))),
                    new Dictionary<string, object?>(e.Args, StringComparer.OrdinalIgnoreCase), commit: false, out var heldBack)
                    || heldBack is not null;   // the settings match; a cooldown is another matter
            }
            catch (Exception)
            {
                trace.Threw = true;
            }
            return trace;
        }
    }

    private sealed class Trace
    {
        public List<Read> Reads { get; } = [];
        public bool Matched { get; set; }
        public bool Threw { get; set; }
    }

    private sealed record Read(bool IsSetting, string Key, bool Found, object? Value);

    /// <summary>A view of a dictionary that notes every key looked up.</summary>
    private sealed class Recording<T>(IReadOnlyDictionary<string, T> inner, Action<string, bool, T?> read) : IReadOnlyDictionary<string, T>
    {
        public T this[string key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key);
        public IEnumerable<string> Keys => inner.Keys;
        public IEnumerable<T> Values => inner.Values;
        public int Count => inner.Count;

        public bool ContainsKey(string key) => TryGetValue(key, out _);

        public bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value)
        {
            var found = inner.TryGetValue(key, out value);
            read(key, found, found ? value : default);
            return found;
        }

        public IEnumerator<KeyValuePair<string, T>> GetEnumerator() => inner.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
