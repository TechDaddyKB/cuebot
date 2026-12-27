using Cuebot.Core.Actions;

namespace Cuebot.Core.BuiltIn;

/// <summary>
/// If / Else. "matches regex" also sets Streamer.bot's capture arguments when it matches: %match.count% (groups,
/// including group 0), %match[0]%.. (each group's text) and one argument per named group. "does not exist" / "exists"
/// test whether an argument is defined; the value is its bare name (or %name%). "Combine with" adds up to three more
/// conditions (All = AND, Any = OR, None, Exactly one), checked in order and stopping as soon as the answer is known.
/// Steps saved without it keep their single condition.
/// </summary>
public sealed class IfSubAction : ISubActionHandler
{
    public const string True = "True";
    public const string False = "False";
    public const string DoesNotExist = "does not exist";
    public const string Exists = "exists";

    public const string OnlyThis = "Only this";
    public const string All = "All";
    public const string Any = "Any";
    public const string None = "None";
    public const string ExactlyOne = "Exactly one";
    public const string NotUsed = "not used";
    public const int MaxConditions = 4;

    public static readonly IReadOnlyList<string> Operators = [.. Conditions.Operators, DoesNotExist, Exists];

    private static readonly IReadOnlyDictionary<string, string> CombineLabels = new Dictionary<string, string>
    {
        [OnlyThis] = "Only this condition",
        [All] = "All must be true (AND)",
        [Any] = "Any can be true (OR)",
        [None] = "None may be true",
        [ExactlyOne] = "Exactly one must be true",
    };

    public string TypeId => "core.if";
    public string Category => Categories.Logic;
    public string DisplayName => "If";
    public IReadOnlyList<string> Branches { get; } = [True, False];
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("left", "Value") { DefaultValue = "%message%", Help = "For \"does not exist\" / \"exists\": the argument's name" },
        new("operator", "Operator", ParameterKind.Choice) { DefaultValue = "equals", Choices = Operators, ChoiceLabels = Conditions.Labels },
        new("right", "Compare to"),
        new("combine", "Combine with", ParameterKind.Choice)
        {
            DefaultValue = OnlyThis, Choices = [OnlyThis, All, Any, None, ExactlyOne], ChoiceLabels = CombineLabels,
        },
        .. Enumerable.Range(2, MaxConditions - 1).SelectMany(ExtraCondition),
        new("caseSensitive", "Capital letters matter", ParameterKind.Boolean) { DefaultValue = "false" },
    ];

    private static IEnumerable<ParameterDescriptor> ExtraCondition(int n) =>
    [
        new($"left{n}", $"Value {n}"),
        new($"operator{n}", $"Operator {n}", ParameterKind.Choice)
        {
            DefaultValue = NotUsed, Choices = [NotUsed, .. Operators], ChoiceLabels = Conditions.Labels,
        },
        new($"right{n}", $"Compare to {n}"),
    ];

    /// <summary>The setting names of each condition in use: the first, plus the extra ones when "Combine with" is on.</summary>
    public static IReadOnlyList<(string Left, string Operator, string Right)> ConditionKeys(Func<string, string?> get)
    {
        var keys = new List<(string, string, string)> { ("left", "operator", "right") };
        if (string.Equals(get("combine")?.Trim(), OnlyThis, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(get("combine"))) return keys;
        for (var n = 2; n <= MaxConditions; n++)
        {
            var op = get($"operator{n}")?.Trim();
            if (!string.IsNullOrEmpty(op) && !op.Equals(NotUsed, StringComparison.OrdinalIgnoreCase)) keys.Add(($"left{n}", $"operator{n}", $"right{n}"));
        }
        return keys;
    }

    /// <summary>Whether "Combine with" asks for any one condition to be enough.</summary>
    public static bool IsAny(string? combine) => string.Equals(combine?.Trim(), Any, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The answer when "trueSoFar" of the conditions checked were true and "left" are still unchecked, or null while
    /// the rest can still change it.
    /// </summary>
    public static bool? Decide(string? combine, int trueSoFar, int falseSoFar, int left)
    {
        var mode = combine?.Trim() ?? "";
        if (mode.Equals(None, StringComparison.OrdinalIgnoreCase)) return trueSoFar > 0 ? false : left == 0 ? true : null;
        if (mode.Equals(ExactlyOne, StringComparison.OrdinalIgnoreCase)) return trueSoFar > 1 ? false : left == 0 ? trueSoFar == 1 : null;
        if (IsAny(mode)) return trueSoFar > 0 ? true : left == 0 ? false : null;
        return falseSoFar > 0 ? false : left == 0 ? true : null;
    }

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var caseSensitive = p.GetBool("caseSensitive");
        var conditions = ConditionKeys(p.GetString);
        int yes = 0, no = 0;
        bool? result = null;
        foreach (var (left, op, right) in conditions)
        {
            if (Check(context, p[left], p[op].Trim(), p[right], caseSensitive)) yes++;
            else no++;
            if ((result = Decide(p["combine"], yes, no, conditions.Count - yes - no)) is not null) break;
        }
        return Task.FromResult(SubActionResult.TakeBranch(result == true ? True : False));
    }

    private static bool Check(ActionRunContext context, string left, string op, string right, bool caseSensitive)
    {
        bool result;
        if (op.Equals(DoesNotExist, StringComparison.OrdinalIgnoreCase) || op.Equals(Exists, StringComparison.OrdinalIgnoreCase))
        {
            result = ArgumentExists(context, left) == op.Equals(Exists, StringComparison.OrdinalIgnoreCase);
        }
        else if (op.Equals("matches regex", StringComparison.OrdinalIgnoreCase))
        {
            var match = System.Text.RegularExpressions.Regex.Match(left, right,
                Conditions.RegexOptionsFor(caseSensitive), TimeSpan.FromSeconds(1));
            result = match.Success;
            if (match.Success) SetCaptures(context.Args, match);
        }
        else
        {
            result = Conditions.Evaluate(left, op, right, caseSensitive);
        }
        return result;
    }

    /// <summary>Whether an argument is defined. A resolved %name% that became a value means it exists.</summary>
    private static bool ArgumentExists(ActionRunContext context, string text)
    {
        var name = text.Trim();
        // The value field is resolved before we see it: a bare name stays as it is, %name% of a missing argument stays
        // "%name%", and %name% of a defined one became its value.
        if (name.Length > 1 && name[0] == '%' && name[^1] == '%') return false;
        if (name.Length == 0) return false;
        return context.Args.ContainsKey(name);
    }

    /// <summary>Streamer.bot's regex capture arguments.</summary>
    public static void SetCaptures(IDictionary<string, object?> args, System.Text.RegularExpressions.Match match)
    {
        args["match.count"] = match.Groups.Count;
        for (var i = 0; i < match.Groups.Count; i++)
        {
            var group = match.Groups[i];
            args[$"match[{i}]"] = group.Value;
            if (!int.TryParse(group.Name, out _)) args[group.Name] = group.Value;
        }
    }
}

/// <summary>
/// Switch: compares an input with each case in order and runs the first matching case's branch, else "Default".
/// Parameter "cases" holds one case per line; a line may list several values separated by '|'. The line text
/// (trimmed) is the branch name, so the branches are dynamic (<see cref="IDynamicBranchesProvider"/>).
/// Case values may contain variables; they are resolved when the switch runs. Sets %switchCase% to the matched
/// branch name.
/// </summary>
public sealed class SwitchSubAction : IFlowContainerHandler, IDynamicBranchesProvider
{
    public const string Id = "core.switch";
    public const string Default = "Default";
    public const char ValueSeparator = '|';

    public string TypeId => Id;
    public string Category => Categories.Logic;
    public string DisplayName => "Switch";
    public IReadOnlyList<string> Branches { get; } = [Default];
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("input", "Value") { DefaultValue = "%message%" },
        new("cases", "Cases", ParameterKind.Multiline)
        {
            Help = "One case per line. Separate several values for the same case with |. The first matching case wins.",
        },
        new("operator", "Match with", ParameterKind.Choice) { DefaultValue = "equals", Choices = Conditions.Operators, ChoiceLabels = Conditions.Labels },
    ];

    /// <summary>The case lines of a raw "cases" parameter: trimmed, non-empty, distinct, in order.</summary>
    public static IReadOnlyList<string> ParseCases(string? cases) =>
        (cases ?? "").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !string.Equals(line, Default, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>The values of one case line.</summary>
    public static IReadOnlyList<string> SplitValues(string caseLine) =>
        caseLine.Split(ValueSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public IReadOnlyList<string> GetBranches(IReadOnlyDictionary<string, string> parameters) =>
        [.. ParseCases(parameters.GetValueOrDefault("cases")), Default];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct) =>
        throw new NotSupportedException("Switch runs through ExecuteFlowAsync");

    public Task<FlowOutcome> ExecuteFlowAsync(ActionRunContext context, FlowStep step, CancellationToken ct)
    {
        var p = step.ResolveParameters();
        var input = p["input"];
        var op = p["operator"];
        var matched = ParseCases(step.Definition.Parameters.GetValueOrDefault("cases"))
            .FirstOrDefault(line => SplitValues(line).Any(value => Conditions.Evaluate(input, op, context.Resolve(value))))
            ?? Default;
        context.Args["switchCase"] = matched;
        return step.RunBranchAsync(matched, ct);
    }
}

/// <summary>
/// Run at the same time: starts all of its lanes ("Lane 1".."Lane N") together, each running its steps in order, and
/// continues with the next step once every lane is done. Each lane gets its own copy of the arguments; changes are
/// merged back in lane order (later lanes win). A Stop or a failure in one lane cancels the others. Loop Break /
/// Continue in a lane reach the enclosing loop after all lanes have finished.
/// </summary>
public sealed class ParallelSubAction : IFlowContainerHandler, IDynamicBranchesProvider
{
    public const string Id = "core.parallel";
    public const int MinLanes = 2;
    public const int MaxLanes = 10;

    public string TypeId => Id;
    public string Category => Categories.Logic;
    public string DisplayName => "Run at the same time";
    public IReadOnlyList<string> Branches { get; } = [Lane(1), Lane(2)];
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("lanes", "Lanes", ParameterKind.Number)
        {
            DefaultValue = "2",
            Help = $"How many lanes run side by side ({MinLanes} to {MaxLanes}). The next step waits until all of them are done.",
        },
    ];

    /// <summary>The branch name of lane <paramref name="number"/> (1-based).</summary>
    public static string Lane(int number) => $"Lane {number}";

    /// <summary>The lane count a raw "lanes" parameter asks for, kept between <see cref="MinLanes"/> and <see cref="MaxLanes"/>.</summary>
    public static int LaneCount(string? lanes) =>
        int.TryParse(lanes?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? Math.Clamp(n, MinLanes, MaxLanes)
            : MinLanes;

    public IReadOnlyList<string> GetBranches(IReadOnlyDictionary<string, string> parameters) =>
        [.. Enumerable.Range(1, LaneCount(parameters.GetValueOrDefault("lanes"))).Select(Lane)];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct) =>
        throw new NotSupportedException("Run at the same time runs through ExecuteFlowAsync");

    public Task<FlowOutcome> ExecuteFlowAsync(ActionRunContext context, FlowStep step, CancellationToken ct) =>
        step.RunBranchesTogetherAsync(GetBranches(step.Definition.Parameters), ct);
}

/// <summary>
/// While: repeats its "Body" branch while the condition holds (checked before each iteration, with variables
/// re-resolved). Loop Break / Loop Continue inside the body (even nested in groups or If branches) control it.
/// Sets %loopIteration% (0-based; the previous value is restored when the loop ends). Stops after "maxIterations" (0 = no limit) as a safety net.
/// </summary>
public sealed class WhileSubAction : IFlowContainerHandler
{
    public const string Id = "core.while";
    public const string Body = "Body";
    public const string IterationArg = "loopIteration";

    public string TypeId => Id;
    public string Category => Categories.Logic;
    public string DisplayName => "While";
    public IReadOnlyList<string> Branches { get; } = [Body];
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("left", "Value") { DefaultValue = "%loopIteration%" },
        new("operator", "Operator", ParameterKind.Choice) { DefaultValue = "less than", Choices = Conditions.Operators, ChoiceLabels = Conditions.Labels },
        new("right", "Compare to") { DefaultValue = "10" },
        new("maxIterations", "Safety limit (iterations, 0 = none)", ParameterKind.Number) { DefaultValue = "10000" },
    ];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct) =>
        throw new NotSupportedException("While runs through ExecuteFlowAsync");

    public async Task<FlowOutcome> ExecuteFlowAsync(ActionRunContext context, FlowStep step, CancellationToken ct)
    {
        // Restore the enclosing loop's %loopIteration% afterwards, so nested loops don't clobber it.
        var hadOuter = context.Args.TryGetValue(IterationArg, out var outer);
        try
        {
            return await LoopAsync(context, step, ct).ConfigureAwait(false);
        }
        finally
        {
            if (hadOuter) context.Args[IterationArg] = outer;
        }
    }

    private static async Task<FlowOutcome> LoopAsync(ActionRunContext context, FlowStep step, CancellationToken ct)
    {
        for (var i = 0; ; i++)
        {
            ct.ThrowIfCancellationRequested();
            context.Args[IterationArg] = i;
            if (i > 0) await step.PrepareAsync(ct).ConfigureAwait(false);
            var p = step.ResolveParameters();
            var max = p.GetInt("maxIterations", 10000);
            if (max > 0 && i >= max)
            {
                context.Log.Warn(context.Action.Name, $"While loop stopped after {max} iterations (safety limit)");
                return FlowOutcome.Completed;
            }
            if (!Conditions.Evaluate(p["left"], p["operator"], p["right"])) return FlowOutcome.Completed;

            var outcome = await step.RunBranchAsync(Body, ct).ConfigureAwait(false);
            if (outcome == FlowOutcome.Stop) return FlowOutcome.Stop;
            if (outcome == FlowOutcome.Break) return FlowOutcome.Completed;
            // Completed or Continue: next iteration. Yield now and then so a tight loop never starves the thread.
            if (i % 64 == 63) await Task.Yield();
        }
    }
}

/// <summary>Leaves the nearest enclosing loop. Outside a loop it ends the action like Stop.</summary>
public sealed class LoopBreakSubAction : ISubActionHandler
{
    public string TypeId => "core.loopBreak";
    public string Category => Categories.Logic;
    public string DisplayName => "Loop break";
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct) =>
        Task.FromResult(SubActionResult.BreakLoop);
}

/// <summary>Skips to the next iteration of the nearest enclosing loop. Outside a loop it ends the action like Stop.</summary>
public sealed class LoopContinueSubAction : ISubActionHandler
{
    public string TypeId => "core.loopContinue";
    public string Category => Categories.Logic;
    public string DisplayName => "Loop continue";
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct) =>
        Task.FromResult(SubActionResult.ContinueLoop);
}

/// <summary>
/// Split text into inputs (type id "core.getInput", called "Get input" before Cuebot added Streamer.bot's dialog): splits a
/// text (default %rawInput%) into %input0%..%inputN% and %inputCount%. A blank separator splits
/// on whitespace. Stale %inputN% arguments beyond the new count are removed.
/// </summary>
public sealed class GetInputSubAction : ISubActionHandler
{
    public string TypeId => "core.getInput";
    public string Category => Categories.Logic;
    public string DisplayName => "Split text into inputs";
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("input", "Text") { DefaultValue = "%rawInput%" },
        new("separator", "Separator") { Help = "Leave blank to split on spaces" },
    ];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var text = p["input"];
        // An unresolved default (no rawInput argument) means no input.
        if (text == "%rawInput%") text = "";
        var separator = p["separator"];
        var parts = string.IsNullOrEmpty(separator)
            ? text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : text.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        for (var i = parts.Length; context.Args.Remove($"input{i}"); i++)
        {
        }
        for (var i = 0; i < parts.Length; i++) context.Args[$"input{i}"] = parts[i];
        context.Args["inputCount"] = parts.Length;
        return Task.FromResult(SubActionResult.Next);
    }
}

/// <summary>
/// Get Input (Streamer.bot semantics): opens a dialog with a title, a prompt and an optional starting text, and stores
/// what the user typed in the output argument (default %inputResult%, auto-typed when asked). %success% is true when
/// OK was pressed, false when the dialog was cancelled or closed, or when no dialog can be shown (headless).
/// </summary>
public sealed class GetInputDialogSubAction(UserPromptService prompts) : ISubActionHandler
{
    public string TypeId => "core.getInputDialog";
    public string Category => Categories.Logic;
    public string DisplayName => "Ask me for input (popup)";
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("title", "Title") { DefaultValue = "Cuebot" },
        new("prompt", "Prompt") { DefaultValue = "Enter a value" },
        new("originalText", "Original text") { Help = "Starting text in the input box" },
        new("variable", "Output variable") { DefaultValue = "inputResult" },
        new("autoType", "Auto type output", ParameterKind.Boolean) { DefaultValue = "false" },
    ];

    public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var name = p["variable"].Trim().Trim('%');
        if (name.Length == 0) name = "inputResult";
        if (!prompts.IsAvailable) context.Log.Warn(context.Action.Name, "Get input: no dialog can be shown here (headless); treating it as cancelled");
        var text = await prompts.AskAsync(new UserPromptRequest(p["title"], p["prompt"], p["originalText"]), ct).ConfigureAwait(false);
        context.Args["success"] = text is not null;
        if (text is not null) context.Args[name] = p.GetBool("autoType") ? Cuebot.Core.Variables.VariableValues.AutoType(text) : text;
        return SubActionResult.Next;
    }
}
