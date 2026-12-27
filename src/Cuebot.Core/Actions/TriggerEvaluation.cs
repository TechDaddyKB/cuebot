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

    /// <summary>The action, or one it runs, waits for approval (<see cref="ActionReadiness"/>).</summary>
    Locked,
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
/// How long an explanation may take in all, and when it is no longer wanted. Asking a trigger's filter again and again can
/// be slow (a regular expression); what is not done in time is left out.
/// </summary>
public sealed class ExplainLimit(TimeSpan total, CancellationToken ct = default)
{
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(2);

    private readonly long _start = System.Diagnostics.Stopwatch.GetTimestamp();

    public ExplainLimit(CancellationToken ct = default) : this(Default, ct)
    {
    }

    /// <summary>The time is up. Throws when the explanation is no longer wanted.</summary>
    public bool IsUp
    {
        get
        {
            ct.ThrowIfCancellationRequested();
            return System.Diagnostics.Stopwatch.GetElapsedTime(_start) >= total;
        }
    }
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
        List<TriggerCheck>? report, out TriggerMatch? match, out string? detail, ExplainLimit? limit = null, ActionBlock? block = null)
    {
        match = null;
        detail = null;
        DispatchOutcome? failed = null;

        if (!action.Enabled) failed = DispatchOutcome.ActionOff;
        if (report is null && failed is not null) return failed.Value;
        report?.Add(new(TriggerCheckKind.Action, action.Enabled, action.Enabled ? "The action is on." : "The action is turned off."));

        if (block is not null)
        {
            if (failed is null) detail = block.Message;
            failed ??= DispatchOutcome.Locked;
            if (report is null) return failed.Value;
            report.Add(new(TriggerCheckKind.Action, false, block.Message));
        }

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
            if (matched && trigger.Imported is { } imported) matched = Transfer.Profile.Import.ImportedEvents.Matches(imported, trigger.Settings, args);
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
            match = new TriggerMatch(action, trigger, type, args, trigger.Imported is null ? RangeTriggers.Width(type, settings) : null);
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
            foreach (var text in FilterProbe.Explain(type, trigger, e, limit)) report.Add(new(TriggerCheckKind.Filter, false, text));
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
        var winners = matches.Where(m => m.Trigger.Imported?.SmallestRange == true).GroupBy(m => m.Trigger.Type)
            .ToDictionary(g => g.Key, g => g.MinBy(m => Transfer.Profile.Import.ImportedEvents.Width(m.Trigger)));
        var known = matches.Any(Transfer.Profile.Import.ImportedEvents.ById);
        var personal = matches.Any(m => Transfer.Profile.Import.ImportedEvents.IsWelcome(m, personal: true));
        foreach (var m in matches)
        {
            yield return known && Transfer.Profile.Import.ImportedEvents.OnlyByTitle(m) ? (m, DispatchOutcome.LessSpecific)
                : personal && Transfer.Profile.Import.ImportedEvents.IsWelcome(m, personal: false) ? (m, DispatchOutcome.LessSpecific)
                : m.Trigger.Imported?.SmallestRange == true && winners[m.Trigger.Type] != m ? (m, DispatchOutcome.LessSpecific)
                : !RangeTriggers.IsMostSpecific(m, narrowest) ? (m, DispatchOutcome.LessSpecific)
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
        DispatchOutcome.Locked => "The action is locked until you approve it.",
        _ => outcome.ToString(),
    };
}

/// <summary>
/// Finds which settings of a trigger an event does not meet by asking the trigger's own filter: it runs it once while
/// noting what the filter reads, then again with one setting at a time changed. The setting whose change lets the event
/// through is the one that said no. So the filter stays the only copy of its rule. Nothing is committed.
/// A value of the event (viewer text) never becomes a setting: the filter may read that as a regular expression. Where only
/// the wanted value itself will do, the event gets the setting's value instead.
/// </summary>
internal static class FilterProbe
{
    private const int MaxRuns = 300;
    private const int MaxValueLength = 120;

    public static IReadOnlyList<string> Explain(ITriggerType type, TriggerDefinition trigger, BotEvent e, ExplainLimit? limit = null)
    {
        try
        {
            return new Probe(type, trigger, e, limit ?? new ExplainLimit()).Explain();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return [$"The trigger's settings do not match this event ({ex.Message})."];
        }
    }

    /// <summary>What is different from the real settings and the real event.</summary>
    private sealed record Change(IReadOnlyDictionary<string, string> Settings, IReadOnlyDictionary<string, object?> Values)
    {
        public static readonly Change None = new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase));

        public Change WithSetting(string key, string value) =>
            this with { Settings = new Dictionary<string, string>(Settings, StringComparer.OrdinalIgnoreCase) { [key] = value } };

        public Change WithValue(string key, object? value) =>
            this with { Values = new Dictionary<string, object?>(Values, StringComparer.OrdinalIgnoreCase) { [key] = value } };
    }

    private sealed class Probe(ITriggerType type, TriggerDefinition trigger, BotEvent e, ExplainLimit limit)
    {
        private readonly Dictionary<string, ParameterDescriptor> _parameters =
            type.Parameters.GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        private int _runs;

        public IReadOnlyList<string> Explain()
        {
            var change = Change.None;
            var blamed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>();
            var trace = Run(change);
            if (trace.Matched) return ["Its settings match this event now, but did not when it came in."];
            while (!trace.Matched && !IsOver)
            {
                if (Relax(trace, change, blamed) is not { } step) break;
                lines.Add(Line(trace, step.Key));
                blamed.Add(step.Key);
                change = step.Change;
                trace = step.After;
            }
            if (!trace.Matched && lines.Count == 0) lines.Add(Unknown(trace));
            return lines;
        }

        /// <summary>The setting to blame: changing it lets the event through, or at least past the point it stopped.</summary>
        private (string Key, Change Change, Trace After)? Relax(Trace trace, Change change, HashSet<string> blamed)
        {
            (string, Change, Trace)? further = null;
            var settings = trace.Reads.Where(r => r.IsSetting && !blamed.Contains(r.Key)).Select(r => r.Key)
                .Reverse().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var key in settings)
            {
                if (!_parameters.TryGetValue(key, out var p)) continue;
                var alternatives = Alternatives(p, Raw(p), trace).Select(value => change.WithSetting(key, value));
                if (p.Kind is not (ParameterKind.Boolean or ParameterKind.Number)) alternatives = alternatives.Concat(Wanted(trace, key, Raw(p), change));
                foreach (var candidate in alternatives)
                {
                    if (IsOver) return further;
                    var after = Run(candidate);
                    if (after.Matched) return (key, candidate, after);
                    if (further is null && after.Reads.Count > trace.Reads.Count && !after.Threw) further = (key, candidate, after);
                }
            }
            return further;
        }

        private IEnumerable<string> Alternatives(ParameterDescriptor p, string raw, Trace trace)
        {
            IEnumerable<string> options = p.Kind switch
            {
                ParameterKind.Boolean => [bool.TryParse(raw, out var on) && on ? "false" : "true"],
                ParameterKind.Number => [p.DefaultValue, "0", "", "-1000000000", "1000000000", .. Values(trace).Where(IsNumber)],
                ParameterKind.Choice => [p.DefaultValue, "Any", "", .. p.Choices.Take(12), .. Values(trace).Where(v => p.Choices.Contains(v, StringComparer.OrdinalIgnoreCase))],
                _ => [p.DefaultValue, "", AnyText],
            };
            return options.Where(o => o != raw).Distinct(StringComparer.Ordinal);
        }

        /// <summary>What every text meets where a setting is a regular expression.</summary>
        private const string AnyText = ".*";

        private static bool IsNumber(string value) =>
            double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);

        private bool IsOver => _runs >= MaxRuns || limit.IsUp;

        /// <summary>The event with the wanted text where it has another: the value compared with the setting first, then the others.</summary>
        private static IEnumerable<Change> Wanted(Trace trace, string key, string raw, Change change)
        {
            // An empty setting that has to be filled in: both get the same made-up text.
            if (raw.Length == 0) change = change.WithSetting(key, raw = "cuebot");
            var at = trace.Reads.FindIndex(r => r.IsSetting && string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
            var values = trace.Reads.Skip(at + 1).Concat(trace.Reads.Take(at).Reverse()).Where(r => !r.IsSetting && r.Found && VariableResolver.Format(r.Value).Length > 0)
                .DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase).Take(6);
            foreach (var value in values)
            {
                yield return change.WithValue(value.Key, raw);
                if (bool.TryParse(raw, out var on)) yield return change.WithValue(value.Key, on);
                else if (long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number)) yield return change.WithValue(value.Key, number);
            }
        }

        /// <summary>The event's own values: a number or choice that must equal one of them is met by it.</summary>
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

        private Trace Run(Change change)
        {
            _runs++;
            var trace = new Trace();
            var raw = new Dictionary<string, string>(trigger.Settings, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in change.Settings) raw[key] = value;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in type.Parameters) values[d.Key] = d.Canonical(raw.TryGetValue(d.Key, out var v) ? v : d.DefaultValue);
            var copy = new TriggerDefinition
            {
                Id = trigger.Id, Type = trigger.Type, Enabled = trigger.Enabled, Settings = raw, AlwaysRun = trigger.AlwaysRun,
                OnlyWhileLive = trigger.OnlyWhileLive, LivePlatforms = trigger.LivePlatforms,
            };
            var args = new Dictionary<string, object?>(e.Args, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in change.Values) args[key] = value;
            // Noted with the event's real value: that is what the explanation is about.
            void Noted(string key, bool found, object? value) =>
                trace.Reads.Add(change.Values.ContainsKey(key) ? new Read(false, key, e.Args.TryGetValue(key, out var real), real) : new Read(false, key, found, value));
            try
            {
                trace.Matched = TriggerEvaluator.Ask(type, new BotEvent(e, new Recording<object?>(args, Noted)),
                    copy, new ParameterValues(new Recording<string>(values, (k, f, v) => trace.Reads.Add(new Read(true, k, f, v)))),
                    new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase), commit: false, out var heldBack)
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
