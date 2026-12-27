using System.Globalization;
using System.Text.RegularExpressions;
using Cuebot.Core.BuiltIn;

namespace Cuebot.Core.Actions.Preview;

/// <summary>Logic and flow: the same rules as the real steps, on the preview's variables, with "not known" as a third answer.</summary>
internal static class FlowPreviews
{
    public static IReadOnlyList<IStepPreview> All { get; } =
    [
        new IfPreview(), new SwitchPreview(), new WhilePreview(), new ParallelPreview(), new GroupPreview(), new RunActionPreview(), new DelayPreview(),
        new EndPreview("core.stop", PreviewFlow.End.Stop), new EndPreview("core.loopBreak", PreviewFlow.End.Break),
        new EndPreview("core.loopContinue", PreviewFlow.End.Continue), new CommentPreview(),
    ];

    /// <summary>True, false, or null when it cannot be known.</summary>
    internal static bool? Compare(PreviewString left, string op, PreviewString right, out Match? match, bool caseSensitive = false)
    {
        match = null;
        var needsRight = !op.Equals("is empty", StringComparison.OrdinalIgnoreCase) && !op.Equals("is not empty", StringComparison.OrdinalIgnoreCase);
        if (!left.Known || needsRight && !right.Known) return null;
        try
        {
            if (!op.Equals("matches regex", StringComparison.OrdinalIgnoreCase)) return Conditions.Evaluate(left.Display, op, right.Display, caseSensitive);
            match = Regex.Match(left.Display, right.Display, Conditions.RegexOptionsFor(caseSensitive), PreviewLimits.Pattern);
            return match.Success;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
        catch (ArgumentException ex)
        {
            throw new PreviewFailException(ex.Message);
        }
    }

    internal static string Quote(PreviewString text) => Quote(text.Display);

    internal static string Quote(string text) => text.Length > 300 ? $"\"{text[..297]}...\"" : $"\"{text}\"";
}

internal sealed class IfPreview : IStepPreview
{
    private static readonly string[] Ops = [.. IfSubAction.Operators];

    public string TypeId => "core.if";
    public IReadOnlyList<PreviewSetting> Settings { get; } =
    [
        new("left", "%message%"), new("operator", "equals", Ops), new("right"),
        new("combine", IfSubAction.OnlyThis, IfSubAction.OnlyThis, IfSubAction.All, IfSubAction.Any, IfSubAction.None, IfSubAction.ExactlyOne),
        .. Enumerable.Range(2, IfSubAction.MaxConditions - 1).SelectMany(n => new PreviewSetting[]
        {
            new($"left{n}"), new($"operator{n}", IfSubAction.NotUsed, [IfSubAction.NotUsed, .. Ops]), new($"right{n}"),
        }),
        new("caseSensitive", "false"),
    ];

    public PreviewFlow Preview(PreviewCall call)
    {
        var combine = call.Known("combine").Trim();
        var caseSensitive = call.Known("caseSensitive").Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        bool? result = null;
        int yes = 0, no = 0;
        string? why = null;
        var texts = new List<string>();
        // All settings are filled in before the first condition is checked (a search pattern sets variables).
        var conditions = IfSubAction.ConditionKeys(call.Known).Select(k => (Left: call.Text(k.Left), Op: call.Known(k.Operator).Trim(), Right: call.Text(k.Right))).ToArray();
        foreach (var (left, op, right) in conditions)
        {
            texts.Add($"{FlowPreviews.Quote(left)} {op} {FlowPreviews.Quote(right)}");
            bool? answer;
            if (op.Equals(IfSubAction.Exists, StringComparison.OrdinalIgnoreCase) || op.Equals(IfSubAction.DoesNotExist, StringComparison.OrdinalIgnoreCase))
            {
                answer = Exists(call, left) is { } exists ? exists == op.Equals(IfSubAction.Exists, StringComparison.OrdinalIgnoreCase) : null;
            }
            else
            {
                Match? match;
                try
                {
                    answer = FlowPreviews.Compare(left, op, right, out match, caseSensitive);
                }
                catch (PreviewFailException ex) when (why is not null)
                {
                    throw new PreviewUnavailableException(ex.Message);   // only fails if the check gets this far
                }
                if (op.Equals("matches regex", StringComparison.OrdinalIgnoreCase))
                {
                    if (answer is null || why is not null) call.Scope.LoseArgs("set by a search pattern that may or may not match");
                    else if (match is { Success: true })
                    {
                        var captures = new Dictionary<string, object?>();
                        IfSubAction.SetCaptures(captures, match);
                        foreach (var (name, value) in captures) call.Scope.Set(name, PreviewValue.From(value));
                    }
                }
            }
            if (answer is null) why ??= left.Unavailable ?? right.Unavailable ?? "it could not be worked out";
            else if (answer == true) yes++;
            else no++;
            // Unknown ones count as not checked yet: an answer here holds whatever they turn out to be.
            if ((result = IfSubAction.Decide(combine, yes, no, conditions.Length - yes - no)) is null) continue;
            why = null;
            break;
        }

        var lead = combine.Equals(IfSubAction.None, StringComparison.OrdinalIgnoreCase) ? "none of "
            : combine.Equals(IfSubAction.ExactlyOne, StringComparison.OrdinalIgnoreCase) ? "exactly one of " : "";
        call.Say($"If {lead}{string.Join(lead.Length > 0 || IfSubAction.IsAny(combine) ? " or " : " and ", texts)}");
        if (result is { } known)
        {
            var branch = known ? IfSubAction.True : IfSubAction.False;
            call.Took(branch);
            return call.Follow(branch);
        }
        call.Note($"Either way is possible: {why}");
        return call.Ways([(IfSubAction.True, at => call.Follow(IfSubAction.True, at)), (IfSubAction.False, at => call.Follow(IfSubAction.False, at))]);
    }

    private static bool? Exists(PreviewCall call, PreviewString text)
    {
        if (!text.Known) return null;
        var name = text.Display.Trim();
        if (name.Length > 1 && name[0] == '%' && name[^1] == '%' || name.Length == 0) return false;
        return call.Scope.Arg(name) is { } value ? value.Known ? true : null : false;
    }
}

internal sealed class SwitchPreview : IStepPreview
{
    public string TypeId => SwitchSubAction.Id;
    public IReadOnlyList<PreviewSetting> Settings { get; } =
        [new("input", "%message%"), new("cases"), new("operator", "equals", [.. Conditions.Operators])];

    public PreviewFlow Preview(PreviewCall call)
    {
        var input = call.Text("input");
        var op = call.Known("operator");
        call.Say($"Compare {FlowPreviews.Quote(input)}");
        var ways = new List<string>();
        var sure = false;
        foreach (var line in SwitchSubAction.ParseCases(call.Definition.Parameters.GetValueOrDefault("cases")))
        {
            call.Spend();
            var possible = false;
            foreach (var value in SwitchSubAction.SplitValues(line))
            {
                bool? answer;
                try
                {
                    answer = FlowPreviews.Compare(input, op, call.Resolve(value), out _);
                }
                catch (PreviewFailException ex) when (possible || ways.Count > 0)
                {
                    throw new PreviewUnavailableException(ex.Message);
                }
                if (answer == false) continue;
                possible = true;
                sure = answer == true;
                if (sure) break;
            }
            if (possible) ways.Add(line);
            if (sure) break;
        }
        if (!sure) ways.Add(SwitchSubAction.Default);
        if (ways.Count == 1) call.Took(ways[0]);
        else call.Note($"Any of these is possible: {input.Unavailable ?? "a case uses something unavailable"}");
        return call.Ways(ways.Select(line => (line, (Func<PreviewScope, PreviewFlow>)(at =>
        {
            at.Set("switchCase", PreviewValue.Of(line));
            return call.Follow(line, at);
        }))).ToArray());
    }
}

internal sealed class WhilePreview : IStepPreview
{
    public string TypeId => WhileSubAction.Id;
    public IReadOnlyList<PreviewSetting> Settings { get; } =
        [new("left", "%loopIteration%"), new("operator", "less than", [.. Conditions.Operators]), new("right", "10"), new("maxIterations", "10000")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var outer = call.Scope.Arg(WhileSubAction.IterationArg);
        var ends = Loop(call);
        if (outer is { } value) ends[PreviewFlow.End.Completed]?.Set(WhileSubAction.IterationArg, value);
        return ends;
    }

    private static PreviewFlow Loop(PreviewCall call)
    {
        var ends = new PreviewFlow();
        var scope = call.Scope;
        for (var i = 0; ; i++)
        {
            call.Spend();
            scope.Set(WhileSubAction.IterationArg, PreviewValue.Of(i));
            var (left, op, right) = (call.Text("left", scope), call.Text("operator", scope), call.Text("right", scope));
            if (i == 0) call.Say($"While {FlowPreviews.Quote(left)} {op.Display} {FlowPreviews.Quote(right)}");
            var max = call.Text("maxIterations", scope);
            var limit = max.Known ? int.TryParse(max.Display, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 10000 : (int?)null;
            if (limit > 0 && i >= limit) return Finish(call, ends, scope, i, "It stops at its safety limit.");
            bool? go;
            try
            {
                go = op.Known && limit is not null ? FlowPreviews.Compare(left, op.Display, right, out _) : null;
            }
            catch (PreviewFailException ex) when (i > 0)
            {
                call.Note(ex.Message);
                return ends.Add(PreviewFlow.End.Fail, scope);
            }
            if (go == false) return Finish(call, ends, scope, i, null);
            if (go is null || i >= PreviewLimits.Rounds)
            {
                call.Rounds(i == 0 ? "goes round any number of times" : $"goes round {i} times or more");
                call.Note(go is null ? $"How often is not known: {left.Unavailable ?? right.Unavailable ?? op.Unavailable ?? "it could not be worked out"}"
                    : $"A preview follows {PreviewLimits.Rounds} rounds. The rest is shown once.");
                return ends.Add(call.AnyRounds(scope, at =>
                {
                    at.Set(WhileSubAction.IterationArg, PreviewValue.Not("depends on how often the loop goes round"));
                    return call.Follow(WhileSubAction.Body, at);
                }));
            }

            var flow = call.Follow(WhileSubAction.Body, scope.Clone());
            foreach (var end in new[] { PreviewFlow.End.Stop, PreviewFlow.End.Fail }) ends.Add(end, flow[end]);
            ends.Add(PreviewFlow.End.Completed, flow[PreviewFlow.End.Break]);
            var again = new PreviewFlow().Add(PreviewFlow.End.Completed, flow[PreviewFlow.End.Completed])
                .Add(PreviewFlow.End.Completed, flow[PreviewFlow.End.Continue])[PreviewFlow.End.Completed];
            if (again is null)
            {
                call.Rounds(Times(i + 1));
                return ends;
            }
            scope = again;
        }
    }

    private static PreviewFlow Finish(PreviewCall call, PreviewFlow ends, PreviewScope scope, int rounds, string? note)
    {
        call.Rounds(ends.Any() is null ? Times(rounds) : $"goes round {rounds} times at most");
        if (note is not null) call.Note(note);
        return ends.Add(PreviewFlow.End.Completed, scope);
    }

    private static string Times(int rounds) => rounds == 1 ? "goes round once" : $"goes round {rounds} times";
}

internal sealed class ParallelPreview : IStepPreview
{
    public string TypeId => ParallelSubAction.Id;
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("lanes", "2")];

    public PreviewFlow Preview(PreviewCall call)
    {
        // The real step reads the number of lanes as typed.
        var lanes = Enumerable.Range(1, ParallelSubAction.LaneCount(call.Definition.Parameters.GetValueOrDefault("lanes"))).Select(ParallelSubAction.Lane).ToArray();
        call.Say($"Start {lanes.Length} lanes together");
        call.Note("Which lane is faster is not predicted.");
        return call.Together(lanes);
    }
}

internal sealed class GroupPreview : IStepPreview
{
    public string TypeId => GroupSubAction.Id;
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("name", "Group"), new("random", "false"), new("noRepeat", "false"), new("color")];

    public PreviewFlow Preview(PreviewCall call)
    {
        if (call.Definition.Parameters.GetValueOrDefault("name") is { Length: > 0 and < 100 } name) call.Name(name);
        if (!call.KnownBool("random")) return call.Follow(GroupSubAction.Steps);
        call.Say("Run one random step");
        call.Note("One of these runs. Which one is random, so none is picked.");
        return call.OneOf(GroupSubAction.Steps);
    }
}

internal sealed class RunActionPreview : IStepPreview
{
    public string TypeId => "core.runAction";
    public IReadOnlyList<PreviewSetting> Settings { get; } =
        [new("action"), new("wait", "true"), new("arguments") { Raw = true }, new("skipDisabled", "false"), new("useQueue", "false"),
            new("input"), new("checkRules", "false")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var name = call.Known("action");
        var wait = call.KnownBool("wait", true);
        if (call.FindAction(name) is not { } action) throw new PreviewFailException($"No action named '{name}'");
        call.Say($"Run action {FlowPreviews.Quote(action.Name)}");
        if (call.KnownBool("skipDisabled") && !action.Enabled)
        {
            call.Note("It is off, so it is not run");
            return PreviewFlow.Done(call.Scope);
        }
        if (call.KnownBool("checkRules")) call.Note("Only if the viewer may use its command. That is not checked in a preview.");
        var start = call.Scope.Clone();
        if (call.Text("input") is { } input && !(input.Known && string.IsNullOrWhiteSpace(input.Display)))
        {
            var words = input.Known ? input.Display.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
            var text = input.Known ? PreviewValue.Of(string.Join(' ', words)) : PreviewValue.Not(input.Unavailable!);
            start.Set("rawInput", text);
            start.Set("input", text);
            start.Set("inputCount", input.Known ? PreviewValue.Of(words.Length) : PreviewValue.Not(input.Unavailable!));
            for (var i = 0; i < words.Length; i++) start.Set($"input{i}", PreviewValue.Of(words[i]));
        }
        foreach (var (key, template) in SendSignalSubAction.ParseArguments(call.Raw("arguments")))
        {
            var value = call.Resolve(template);
            start.Set(key, value.Known ? PreviewValue.Of(value.Display) : PreviewValue.Not(value.Unavailable!));
        }
        var queued = !wait && call.KnownBool("useQueue");
        var flow = call.Other(action, start);
        if (flow is null)
        {
            // It gets a copy of the variables, so only globals can differ afterwards.
            call.MarkNotPreviewed();
            call.Note("It has steps that cannot be previewed. Global variables are unavailable below.");
            call.Scope.LoseGlobals("set by a step that is not previewed");
            return PreviewFlow.Done(call.Scope);
        }
        if (!wait) call.Note(queued ? "Starts when its queue lets it; does not wait for it to finish" : "Does not wait for it to finish");
        var done = call.Scope;
        if (flow.Any() is { } after) done.LoseGlobalsLike(after);
        if (!wait || flow[PreviewFlow.End.Fail] is null) return PreviewFlow.Done(done);
        var ends = new PreviewFlow().Add(PreviewFlow.End.Fail, done.Clone());
        return flow.Only(PreviewFlow.End.Fail) ? ends : ends.Add(PreviewFlow.End.Completed, done);
    }
}

internal sealed class DelayPreview : IStepPreview
{
    public string TypeId => "core.delay";
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("milliseconds", "1000"), new("random", "false"), new("to", "2000")];

    public PreviewFlow Preview(PreviewCall call)
    {
        call.Note("Not waited for in a preview");
        var (from, random, to) = (call.Text("milliseconds"), call.Text("random"), call.Text("to"));
        if (from.Known && random.Known && (to.Known || !bool.TryParse(random.Display, out var r) || !r))
        {
            var low = Milliseconds(from.Display, 0);
            if (!bool.TryParse(random.Display, out var isRandom) || !isRandom)
            {
                call.Say($"Wait {Text(low)}");
                call.Scope.Set("delayMs", PreviewValue.Of(low));
                return PreviewFlow.Done(call.Scope);
            }
            var high = Milliseconds(to.Display, low);
            if (low > high) (low, high) = (high, low);
            call.Say($"Wait between {Text(low)} and {Text(high)}");
            call.Scope.Set("delayMs", low == high ? PreviewValue.Of(low) : PreviewValue.Not($"one of {low} to {high}"));
            return PreviewFlow.Done(call.Scope);
        }
        call.Say("Wait");
        call.Scope.Set("delayMs", PreviewValue.Not(from.Unavailable ?? random.Unavailable ?? to.Unavailable!));
        return PreviewFlow.Done(call.Scope);
    }

    private static int Milliseconds(string text, int fallback) =>
        Math.Max(0, int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) ? ms : fallback);

    private static string Text(int ms) => ms < 1000 ? $"{ms} ms" : string.Create(CultureInfo.InvariantCulture, $"{ms / 1000.0:0.###} s");
}

internal sealed class EndPreview(string typeId, PreviewFlow.End end) : IStepPreview
{
    public string TypeId => typeId;
    public IReadOnlyList<PreviewSetting> Settings => [];
    public PreviewFlow Preview(PreviewCall call) => new PreviewFlow().Add(end, call.Scope);
}

internal sealed class CommentPreview : IStepPreview
{
    public string TypeId => CommentSubAction.Id;
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("text"), new("color")];

    public PreviewFlow Preview(PreviewCall call)
    {
        call.Say(call.Text("text").Display is { Length: > 0 } text ? FlowPreviews.Quote(text) : "");
        return PreviewFlow.Done(call.Scope);
    }
}
