using System.Diagnostics;

namespace Cuebot.Core.Actions.Preview;

/// <summary>
/// "Preview effects": follows an action's steps without running any. It only uses <see cref="StepPreviews"/> and the
/// copies in a <see cref="PreviewRequest"/>; it never sees a step handler, the engine, a service or a connection
/// (<c>PreviewArchitectureTests</c> checks what its code can reach). It never throws and is always bounded.
/// </summary>
public static class ActionPreviewer
{
    public static ActionPreview Run(PreviewRequest request, CancellationToken ct = default)
    {
        var run = new PreviewRun(request, ct);
        string? problem = null;
        try
        {
            run.Follow();
        }
        catch (OperationCanceledException)
        {
            problem = "The preview was cancelled.";
        }
        catch (PreviewLimitException ex)
        {
            problem = $"The preview ends here: {ex.Message}.";
        }
        catch (Exception ex)
        {
            problem = $"The preview ends here because something in it went wrong: {ex.Message}";
        }
        return run.Result(problem);
    }
}

/// <summary>One preview.</summary>
internal sealed class PreviewRun
{
    private const string Unpreviewed = "set by a step that is not previewed";

    private readonly PreviewRequest _request;
    private readonly CancellationToken _ct;
    private readonly long _startedAt = Stopwatch.GetTimestamp();
    private readonly SortedSet<string> _globalsRead = new(StringComparer.OrdinalIgnoreCase);
    private readonly PreviewText _text;
    private readonly List<Entry> _entries = [];
    private ActionDefinition _action;
    private Entry? _parent;
    private int _count;
    private int _work;
    private int _nesting;
    private int _muted;
    private int _maybe;
    private int _runDepth;
    private int? _lane;
    private string? _choice;

    public PreviewRun(PreviewRequest request, CancellationToken ct)
    {
        _request = request;
        _ct = ct;
        _action = request.Action;
        _text = new PreviewText(request, _globalsRead);
    }

    public void Follow()
    {
        var scope = new PreviewScope();
        foreach (var (name, value) in _request.Variables) scope.Set(name, PreviewValue.From(value));
        Body(_request.Action, scope);
    }

    public ActionPreview Result(string? problem) => new(_request.Action.Id, _request.Action.Name, _entries.Select(e => e.ToStep()).ToArray())
    {
        Problem = problem, Omitted = _count - _entries.Count, GlobalsRead = [.. _globalsRead],
    };

    // ---- what a run does, without doing it ----

    private PreviewFlow Body(ActionDefinition action, PreviewScope scope)
    {
        const string real = "only a real run has one";
        scope.Set("actionName", PreviewValue.Of(action.Name));
        scope.Set("actionId", PreviewValue.Of(action.Id));
        scope.Set("runId", PreviewValue.Not(real));
        scope.Set("runningActionId", PreviewValue.Not(real));
        scope.Set("actionQueuedAt", PreviewValue.Not(real));
        scope.Set("queueName", PreviewValue.Of(string.IsNullOrWhiteSpace(action.Queue) ? _request.Queue : action.Queue.Trim()));
        if (scope.Arg("isTest") is null) scope.Set("isTest", PreviewValue.Of(false));

        if (action.RandomAction) return OneOf(action.SubActions, scope);
        if (action.ConcurrentSubActions)
        {
            SkipTurnedOff(action.SubActions);
            return Listed(Together(action.SubActions.Where(s => s.Enabled).Select(s => (IReadOnlyList<SubActionDefinition>)[s]).ToArray(), scope, oneList: true));
        }
        return Chain(action.SubActions, scope);
    }

    private void SkipTurnedOff(IReadOnlyList<SubActionDefinition> steps)
    {
        foreach (var step in steps)
            if (!step.Enabled) Skip(step, "Turned off");
    }

    /// <summary>How a list of steps ended, for the list around it (<see cref="ActionDefinition.ContinueAfterFailure"/>).</summary>
    private PreviewFlow Listed(PreviewFlow flow) => _action.ContinueAfterFailure ? flow.CarriedOn() : flow;

    /// <summary>Steps in order. Takes over the scope.</summary>
    public PreviewFlow Chain(IReadOnlyList<SubActionDefinition> steps, PreviewScope scope) => Listed(ChainCore(steps, scope));

    private PreviewFlow ChainCore(IReadOnlyList<SubActionDefinition> steps, PreviewScope scope)
    {
        var ends = new PreviewFlow();
        var maybe = _maybe;
        var choice = _choice;
        var next = 0;
        var reached = true;
        try
        {
            while (next < steps.Count)
            {
                var step = steps[next++];
                _choice = choice;
                if (!step.Enabled)
                {
                    Skip(step, "Turned off");
                    continue;
                }
                var flow = Step(step, scope);
                var completed = flow[PreviewFlow.End.Completed];
                for (var end = PreviewFlow.End.Stop; end <= PreviewFlow.End.Fail; end++) ends.Add(end, flow[end]?.Clone());
                if (completed is null)
                {
                    reached = false;
                    if (flow.Only(PreviewFlow.End.Continue)) return ends;
                    break;
                }
                if (!flow.Certain) _maybe++;
                scope = completed;
            }
            _choice = choice;
            for (; next < steps.Count; next++) Skip(steps[next], steps[next].Enabled ? "Not reached" : "Turned off");
            return reached ? ends.Add(PreviewFlow.End.Completed, scope) : ends;
        }
        finally
        {
            _maybe = maybe;
            _choice = choice;
        }
    }

    /// <summary>One step, whatever it is. Takes over the scope.</summary>
    private PreviewFlow Step(SubActionDefinition step, PreviewScope scope)
    {
        Spend();
        if (++_nesting > PreviewLimits.Nesting) throw new PreviewLimitException("its steps are nested too deep");
        var parent = _parent;
        var entry = _parent = Add(step, PreviewState.Shown);
        var maybe = _maybe;
        _choice = null;
        var before = scope.Clone();
        try
        {
            if (step.EditedBy is not null) scope.Set(ModInfluence.ArgName, PreviewValue.Of(true));
            if (StepPreviews.Find(step.Type ?? "") is not { } preview) return NotPreviewed(step, entry, scope, null);
            if (preview is EffectPreview) entry.State = PreviewState.Planned;
            var flow = preview.Preview(new PreviewCall(this, preview, step, entry, scope));
            if (step.EditedBy is not null) flow[PreviewFlow.End.Completed]?.Set(ModInfluence.ArgName, PreviewValue.Of(true));
            if (entry.Note is null && flow.Certain && entry.State == PreviewState.Shown)
            {
                entry.Note = flow.Only(PreviewFlow.End.Stop) ? "Stops the action"
                    : flow.Only(PreviewFlow.End.Break) ? "Leaves the loop"
                    : flow.Only(PreviewFlow.End.Continue) ? "Next loop round" : null;
            }
            return flow;
        }
        catch (PreviewFailException ex)
        {
            entry.State = PreviewState.WouldFail;
            entry.Text = "";
            entry.Note = ex.Message;
            return new PreviewFlow().Add(PreviewFlow.End.Fail, before);
        }
        catch (PreviewUnavailableException ex)
        {
            // It cannot say what it would do, so what it might do counts like a step that is not previewed.
            return NotPreviewed(step, entry, before, ex.Message);
        }
        finally
        {
            if (step.AfterMiss is not null && entry.State is PreviewState.Planned or PreviewState.NotPreviewed) entry.Note = Carries(entry.Note);
            _nesting--;
            _maybe = maybe;
            _parent = parent;
        }
    }

    /// <summary>The preview asks nobody whether a target is there, so it only says what happens when it is not.</summary>
    private static string Carries(string? note)
    {
        const string text = "If its target is not there, the action carries on.";
        return note is null ? text : $"{note} {text}";
    }

    /// <summary>
    /// A step that is not on the list. Nothing is known about what it sets, unless it is known to set nothing
    /// (<see cref="UnpreviewedSteps"/>); branches it has may run.
    /// </summary>
    private PreviewFlow NotPreviewed(SubActionDefinition step, Entry entry, PreviewScope scope, string? why)
    {
        entry.State = PreviewState.NotPreviewed;
        entry.Text = "";
        entry.Branch = null;
        var leaves = why is null ? UnpreviewedSteps.Find(step.Type ?? "") : null;
        if (leaves is { } known)
        {
            entry.Note = "What it does is not shown.";
            foreach (var key in known.VariableSettings) LoseNamed(step, key, scope, scope.Set, scope.LoseArgs);
            if (known.AllGlobals) scope.LoseGlobals(Unpreviewed);
            else if (known.GlobalSetting is { } global) LoseNamed(step, global, scope, (name, v) => scope.LoseGlobal(name, v.Unavailable!), scope.LoseGlobals);
            if (known.VariableSettings.Length > 0 || known.AllGlobals || known.GlobalSetting is not null)
                entry.Note = "What it does is not shown. What it sets is unavailable below.";
            return PreviewFlow.Done(scope);
        }

        scope.LoseArgs(Unpreviewed);
        scope.LoseGlobals(Unpreviewed);
        entry.Note = why is null
            ? "What it does is not shown. It could set any variable, so all variables are unavailable below."
            : $"Not previewed: it uses something unavailable ({why}). All variables are unavailable below.";
        var flow = PreviewFlow.Done(scope.Clone()).Add(PreviewFlow.End.Stop, scope.Clone())
            .Add(PreviewFlow.End.Break, scope.Clone()).Add(PreviewFlow.End.Continue, scope.Clone());
        _maybe++;
        foreach (var (name, steps) in step.Branches)
        {
            if (steps.Count == 0) continue;
            _choice = name;
            var branch = Chain(steps, scope.Clone());
            _choice = null;
            flow.Add(branch);
        }
        return flow;
    }

    /// <summary>The variable a setting names becomes unavailable (all of them when the name itself is).</summary>
    private void LoseNamed(SubActionDefinition step, string setting, PreviewScope scope, Action<string, PreviewValue> lose, Action<string> loseAll)
    {
        var keys = setting.Split('|');
        foreach (var key in keys)
        {
            var name = Text(step.Parameters.GetValueOrDefault(key) ?? "", scope);
            if (!name.Known)
            {
                loseAll(Unpreviewed);
                return;
            }
            if (name.Display.Trim() is not { Length: > 0 } text) continue;
            lose(text, PreviewValue.Not(Unpreviewed));
            return;
        }
    }

    /// <summary>One of several ways, when it is not known which: each from its own copy of the variables.</summary>
    public PreviewFlow Ways(PreviewScope scope, IReadOnlyList<(string Choice, Func<PreviewScope, PreviewFlow> Follow)> ways)
    {
        if (ways.Count == 1) return ways[0].Follow(scope);
        var flow = new PreviewFlow();
        _maybe++;
        try
        {
            foreach (var (choice, follow) in ways)
            {
                _choice = choice;
                flow.Add(follow(scope.Clone()));
            }
        }
        finally
        {
            _maybe--;
            _choice = null;
        }
        return flow;
    }

    /// <summary>One random step of several ("one of"): none is picked.</summary>
    public PreviewFlow OneOf(IReadOnlyList<SubActionDefinition> steps, PreviewScope scope)
    {
        SkipTurnedOff(steps);
        var enabled = steps.Where(s => s.Enabled).ToArray();
        if (enabled.Length == 0) return PreviewFlow.Done(scope);
        var pickable = enabled.Where(s => double.IsFinite(s.Weight) && s.Weight > 0).ToArray();
        var even = pickable.Length == 0;
        if (even) pickable = enabled;
        else
        {
            foreach (var never in enabled.Where(s => !pickable.Contains(s))) Skip(never, "Its chance is 0");
        }
        var total = even ? pickable.Length : pickable.Sum(s => s.Weight);
        return Ways(scope, pickable.Select(s => (
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"One of {pickable.Length}, chance {(even ? 1 : s.Weight) / total:0%}"),
            (Func<PreviewScope, PreviewFlow>)(way => Listed(Step(s, way))))).ToArray());
    }

    /// <summary>Chains that run at the same time: their own copies of the variables, merged in lane order.</summary>
    /// <param name="oneList">The lanes are the steps of one list, so a failure ends all of them.</param>
    public PreviewFlow Together(IReadOnlyList<IReadOnlyList<SubActionDefinition>> lanes, PreviewScope scope, bool oneList = false)
    {
        PreviewFlow Lane(IReadOnlyList<SubActionDefinition> lane, PreviewScope from) => oneList ? ChainCore(lane, from) : Chain(lane, from);
        var used = lanes.Where(lane => lane.Any(s => s.Enabled)).ToArray();
        if (used.Length == 0) return PreviewFlow.Done(scope);

        // Globals are shared: what any lane may change is unavailable to every lane.
        _muted++;
        try
        {
            var settled = false;
            for (var i = 0; i < 4 && !settled; i++)
            {
                var shared = scope.Clone();
                foreach (var lane in used)
                    if (Lane(lane, scope.Clone()).Any() is { } after) shared.LoseGlobalsLike(after);
                settled = shared.Matches(scope);
                scope = shared;
            }
            if (!settled) scope.LoseGlobals("set in another lane");
        }
        finally
        {
            _muted--;
        }

        var outer = _lane;
        var flows = new PreviewFlow[used.Length];
        try
        {
            for (var i = 0; i < used.Length; i++)
            {
                _lane = used.Length > 1 ? i + 1 : outer;
                flows[i] = Lane(used[i], scope.Clone());
            }
        }
        finally
        {
            _lane = outer;
        }
        return Join(flows, scope);
    }

    private static PreviewFlow Join(IReadOnlyList<PreviewFlow> lanes, PreviewScope before)
    {
        bool Any(PreviewFlow.End end) => lanes.Any(l => l[end] is not null);
        bool Surely(PreviewFlow.End end) => lanes.Any(l => l.Only(end));

        var calm = !Any(PreviewFlow.End.Stop) && !Any(PreviewFlow.End.Fail) && lanes.All(l => l.Certain);
        var after = before.Clone();
        foreach (var lane in lanes)
            if (lane.Any() is { } end) after.TakeChanges(before, end, calm ? null : "set in lanes that can end each other");

        var flow = new PreviewFlow();
        if (calm)
        {
            return flow.Add(Any(PreviewFlow.End.Break) ? PreviewFlow.End.Break
                : Any(PreviewFlow.End.Continue) ? PreviewFlow.End.Continue : PreviewFlow.End.Completed, after);
        }
        if (Any(PreviewFlow.End.Stop)) flow.Add(PreviewFlow.End.Stop, after.Clone());
        if (Any(PreviewFlow.End.Fail)) flow.Add(PreviewFlow.End.Fail, after.Clone());
        if (Surely(PreviewFlow.End.Stop) || Surely(PreviewFlow.End.Fail)) return flow;
        if (Any(PreviewFlow.End.Break)) flow.Add(PreviewFlow.End.Break, after.Clone());
        if (Any(PreviewFlow.End.Continue)) flow.Add(PreviewFlow.End.Continue, after.Clone());
        if (lanes.All(l => l[PreviewFlow.End.Completed] is not null)) flow.Add(PreviewFlow.End.Completed, after.Clone());
        return flow;
    }

    /// <summary>A loop body whose number of rounds is not known: shown once, with only what holds in every round.</summary>
    public PreviewFlow AnyRounds(PreviewScope scope, Func<PreviewScope, PreviewFlow> body)
    {
        const string rounds = "depends on how often the loop goes round";
        _muted++;
        try
        {
            var settled = false;
            for (var i = 0; i < 8 && !settled; i++)
            {
                var flow = body(scope.Clone());
                var next = scope;
                foreach (var end in new[] { PreviewFlow.End.Completed, PreviewFlow.End.Continue })
                    if (flow[end] is { } after) next = PreviewScope.Merge(next, after, rounds);
                settled = next.Matches(scope);
                scope = next;
            }
            if (!settled)
            {
                scope.LoseArgs(rounds);
                scope.LoseGlobals(rounds);
            }
        }
        finally
        {
            _muted--;
        }

        _maybe++;
        try
        {
            var flow = body(scope.Clone());
            var ends = new PreviewFlow().Add(PreviewFlow.End.Stop, flow[PreviewFlow.End.Stop]).Add(PreviewFlow.End.Fail, flow[PreviewFlow.End.Fail]);
            foreach (var end in new[] { PreviewFlow.End.Completed, PreviewFlow.End.Continue, PreviewFlow.End.Break })
                if (flow[end] is { } after) scope = PreviewScope.Merge(scope, after, rounds);
            return ends.Add(PreviewFlow.End.Completed, scope);
        }
        finally
        {
            _maybe--;
        }
    }

    /// <summary>Another action's steps, with a copy of the variables; null when it has steps that cannot be previewed.</summary>
    public PreviewFlow? Other(ActionDefinition action, PreviewScope scope)
    {
        if (!AllPreviewed(action.SubActions)) return null;
        if (_runDepth >= ActionEngine.MaxDepth)
            throw new PreviewFailException($"'{action.Name}' exceeded the maximum nesting depth of {ActionEngine.MaxDepth}; is an action running itself?");
        var outer = _action;
        var lane = _lane;
        _action = action;
        _lane = null;
        _runDepth++;
        try
        {
            return Body(action, scope);
        }
        finally
        {
            _runDepth--;
            _action = outer;
            _lane = lane;
        }
    }

    public ActionDefinition? FindAction(string name)
    {
        foreach (var action in _request.Actions)
            if (string.Equals(action.Name, name, StringComparison.OrdinalIgnoreCase)) return action;
        if (!Guid.TryParse(name, out var id)) return null;
        foreach (var action in _request.Actions)
            if (action.Id == id) return action;
        return null;
    }

    private static bool AllPreviewed(IReadOnlyList<SubActionDefinition> steps, int depth = 0)
    {
        if (depth > PreviewLimits.Nesting) return false;
        foreach (var step in steps)
        {
            if (!step.Enabled) continue;
            if (StepPreviews.Find(step.Type ?? "") is null) return false;
            foreach (var branch in step.Branches.Values)
                if (!AllPreviewed(branch, depth + 1)) return false;
        }
        return true;
    }

    public PreviewString Text(string template, PreviewScope scope) => _action.SourceText == true ? _text.ResolveSource(template, scope) : _text.Resolve(template, scope);

    public PreviewValue? Global(string name, PreviewScope scope) => _text.FindGlobal(name, scope);

    // ---- limits and the list ----

    /// <summary>Counts one piece of work; ends the preview when it was cancelled or gets too big.</summary>
    public void Spend()
    {
        _ct.ThrowIfCancellationRequested();
        if (++_work > PreviewLimits.Work) throw new PreviewLimitException($"it follows {PreviewLimits.Work} steps at most");
        if (Stopwatch.GetElapsedTime(_startedAt) > PreviewLimits.Time) throw new PreviewLimitException("it took too long");
    }

    private void Skip(SubActionDefinition step, string why)
    {
        Spend();
        Add(step, PreviewState.Skipped).Note = why;
    }

    private Entry Add(SubActionDefinition step, PreviewState state)
    {
        var entry = new Entry(step, _action.Id, _parent, _muted > 0 ? 0 : ++_count)
        {
            State = state, MayRun = _maybe > 0, Lane = _lane, Choice = _choice,
        };
        if (_muted == 0 && _entries.Count < PreviewLimits.Steps) _entries.Add(entry);
        return entry;
    }

    internal sealed class Entry(SubActionDefinition step, Guid actionId, Entry? parent, int number)
    {
        public string? Name { get; set; }
        public PreviewState State { get; set; }
        public string Text { get; set; } = "";
        public string? Note { get; set; }
        public string? Branch { get; set; }
        public string? Choice { get; init; }
        public string? Rounds { get; set; }
        public bool MayRun { get; init; }
        public int? Lane { get; init; }
        private int Number { get; } = number;
        private int Depth { get; } = parent is null ? 0 : parent.Depth + 1;
        private Entry? Parent { get; } = parent;

        public PreviewStep ToStep() => new()
        {
            Number = Number, StepId = step.Id, ActionId = actionId, Type = step.Type ?? "", Name = Name, State = State, Text = Text, Note = Note,
            Branch = Branch, Choice = Choice, MayRun = MayRun, Rounds = Rounds, Depth = Depth, ParentNumber = Parent?.Number, Lane = Lane,
        };
    }
}

/// <summary>A step preview's view of the preview: its settings, the variables and the steps inside it.</summary>
internal sealed class PreviewCall(PreviewRun run, IStepPreview preview, SubActionDefinition step, PreviewRun.Entry entry, PreviewScope scope)
{
    public SubActionDefinition Definition => step;

    /// <summary>The variables at this step; the step may change them.</summary>
    public PreviewScope Scope { get; } = scope;

    public void Spend() => run.Spend();

    public void Name(string name) => entry.Name = name;
    public void Say(string text) => entry.Text = text;
    public void Note(string text) => entry.Note = text;
    public void Took(string branch) => entry.Branch = branch;
    public void Rounds(string text) => entry.Rounds = text;
    public void MarkNotPreviewed() => entry.State = PreviewState.NotPreviewed;

    public PreviewString Text(string key) => Text(key, Scope);

    public PreviewString Text(string key, PreviewScope at)
    {
        PreviewSetting? setting = null;
        foreach (var s in preview.Settings)
            if (s.Key == key) setting = s;
        if (setting is null) return new PreviewString("", "not a setting");
        var raw = step.Parameters.TryGetValue(key, out var v) ? v ?? "" : setting.Default;
        var text = run.Text(raw, at);
        if (!text.Known || setting.Choices.Length == 0 && !setting.OpenList) return text;
        var trimmed = text.Display.Trim();
        foreach (var choice in setting.Choices)
            if (string.Equals(choice, trimmed, StringComparison.OrdinalIgnoreCase)) return new PreviewString(choice, null);
        return setting.OpenList ? new PreviewString(trimmed, null) : text;
    }

    /// <summary>A setting as it was typed, for a step that fills in the variables itself.</summary>
    public string Raw(string key) => step.Parameters.GetValueOrDefault(key) ?? "";

    public PreviewString Resolve(string template) => run.Text(template, Scope);

    /// <summary>A setting the step needs to know.</summary>
    public string Known(string key)
    {
        var text = Text(key);
        return text.Known ? text.Display : throw new PreviewUnavailableException(text.Unavailable!);
    }

    public bool KnownBool(string key, bool fallback = false) => bool.TryParse(Known(key), out var v) ? v : fallback;

    public PreviewValue? Global(string name) => run.Global(name, Scope);
    public ActionDefinition? FindAction(string name) => run.FindAction(name);
    public PreviewFlow? Other(ActionDefinition action, PreviewScope at) => run.Other(action, at);
    public PreviewFlow Ways(IReadOnlyList<(string, Func<PreviewScope, PreviewFlow>)> ways) => run.Ways(Scope, ways);
    public PreviewFlow Together(IReadOnlyList<string> branches) => run.Together(branches.Select(Branch).ToArray(), Scope);
    public PreviewFlow OneOf(string branch) => run.OneOf(Branch(branch), Scope);
    public PreviewFlow Follow(string branch) => Follow(branch, Scope);
    public PreviewFlow Follow(string branch, PreviewScope at) => run.Chain(Branch(branch), at);
    public PreviewFlow AnyRounds(PreviewScope at, Func<PreviewScope, PreviewFlow> body) => run.AnyRounds(at, body);

    private IReadOnlyList<SubActionDefinition> Branch(string name) => step.Branches.TryGetValue(name, out var steps) ? steps : [];
}
