using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Runs its steps when the conditions are met, once or as long as they are.</summary>
internal sealed partial class ConditionStep : ISourceStepTranslator
{
    private sealed record Clause(string Left, string Operator, string Right);

    public IReadOnlyCollection<string> Kinds { get; } = ["ConditionalActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var fields = step.Fields;
        var saved = fields.List("Clauses");
        if (saved.Count == 0 || fields.Choice("Operator")?.Number is not (>= 0 and <= 2 and var combine))
            return StepTranslation.NotYet("Part of the condition is missing.");
        var clauses = new List<Clause>();
        foreach (var clause in saved)
        {
            if (Read(clause.Fields, context, out var problem) is not { } read) return StepTranslation.NotYet(problem);
            clauses.Add(read);
        }
        if (combine == 2 && clauses.Count > IfSubAction.MaxConditions)
            return StepTranslation.NotYet($"Cuebot can check \"exactly one\" for {IfSubAction.MaxConditions} conditions at most.");

        var sensitive = fields.Flag("CaseSensitive");
        if (!fields.Flag("RepeatWhileTrue")) return StepTranslation.Of(Check(clauses, combine, sensitive, context.Steps(step.Children), null, context));

        context.Item.Note("A step that repeats while something is true stops after 10,000 rounds.");
        if (clauses is [var only] && !sensitive && only.Operator is not (IfSubAction.Exists or IfSubAction.DoesNotExist))
        {
            var simple = context.Make(WhileSubAction.Id, ("left", only.Left), ("operator", only.Operator), ("right", only.Right));
            simple.Branches[WhileSubAction.Body] = context.Steps(step.Children);
            return StepTranslation.Of(simple);
        }
        var loop = context.Make(WhileSubAction.Id, ("left", "1"), ("operator", "equals"), ("right", "1"));
        loop.Branches[WhileSubAction.Body] = Check(clauses, combine, sensitive, context.Steps(step.Children), () => context.Make("core.loopBreak"), context);
        return StepTranslation.Of(loop);
    }

    /// <summary>The steps that run <paramref name="body"/> when the conditions are met, and otherwise <paramref name="otherwise"/>.</summary>
    private static List<SubActionDefinition> Check(List<Clause> clauses, long combine, bool sensitive, List<SubActionDefinition> body, Func<SubActionDefinition>? otherwise, SourceStepContext context)
    {
        if (clauses.Count <= IfSubAction.MaxConditions) return [If(clauses, combine, body)];
        var parts = clauses.Chunk(IfSubAction.MaxConditions).ToArray();
        if (combine == 0)
        {
            // All of them: one check inside the other.
            foreach (var part in parts.Reverse()) body = [If(part, combine, body)];
            return body;
        }

        // Any of them: remember when one of the checks was met.
        var met = context.OwnVariable("met");
        List<SubActionDefinition> steps = [Remember("no")];
        foreach (var part in parts)
        {
            var check = If(part, combine, [Remember("yes")]);
            check.Branches.Remove(IfSubAction.False);
            steps.Add(check);
        }
        steps.Add(If([new Clause($"%{met}%", "equals", "yes")], 0, body));
        return steps;

        SubActionDefinition Remember(string value) => context.Make("core.setArgument", ("name", met), ("value", value));

        SubActionDefinition If(IReadOnlyList<Clause> some, long how, List<SubActionDefinition> then)
        {
            var step = context.Make("core.if", ("left", some[0].Left), ("operator", some[0].Operator), ("right", some[0].Right));
            if (some.Count > 1) step.Parameters["combine"] = how switch { 0 => IfSubAction.All, 1 => IfSubAction.Any, _ => IfSubAction.ExactlyOne };
            for (var i = 1; i < some.Count; i++)
            {
                var number = Commands.ChatArgs.Invariant(i + 1);
                step.Parameters["left" + number] = some[i].Left;
                step.Parameters["operator" + number] = some[i].Operator;
                step.Parameters["right" + number] = some[i].Right;
            }
            if (sensitive) step.Parameters["caseSensitive"] = StepTexts.Yes;
            step.Branches[IfSubAction.True] = then;
            if (otherwise is not null) step.Branches[IfSubAction.False] = [otherwise()];
            return step;
        }
    }

    private static Clause? Read(SourceFields fields, SourceStepContext context, out string problem)
    {
        problem = "";
        var one = context.Text(fields.Text("Value1"));
        var two = context.Text(fields.Text("Value2"));
        switch (fields.Choice("ComparisionType")?.Number)
        {
            case 0: return new(one, "equals", two);
            case 1: return new(one, "not equals", two);
            case 2: return new(one, "greater than", two);
            case 3: return new(one, "at least", two);
            case 4: return new(one, "less than", two);
            case 5: return new(one, "at most", two);
            case 6: return new(one, "contains", two);
            case 7: return new(one, "does not contain", two);
            case 8:
                var three = context.Text(fields.Text("Value3"));
                decimal low = 0, high = 0;
                if (StepTexts.IsFixed(two) && !StepTexts.TryNumber(two, out low) || StepTexts.IsFixed(three) && !StepTexts.TryNumber(three, out high))
                {
                    problem = "It checks a range that is not made of numbers.";
                    return null;
                }
                return new(one, "between", $"{two.Trim()}..{three.Trim()}");
            case 9 or 10:
                if (OneVariable().Match(one.Trim()) is { Success: true } variable)
                    return new(variable.Groups[1].Value, fields.Choice("ComparisionType")!.Number == 9 ? IfSubAction.Exists : IfSubAction.DoesNotExist, "");
                problem = "It checks if a text code has a value, which Cuebot can only do for a single variable.";
                return null;
            case 11: return new(one, "matches regex", two);
            case 12 or 13:
                var separator = context.Settings.Text("DelimitedArgumentsSeparator") is { Length: > 0 } own ? own : "|";
                if (separator != "|")
                {
                    if (!StepTexts.IsFixed(two) || two.Contains('|'))
                    {
                        problem = "It checks a list that Cuebot cannot take apart.";
                        return null;
                    }
                    two = two.Replace(separator, "|", StringComparison.Ordinal);
                }
                return new(one, fields.Choice("ComparisionType")!.Number == 12 ? "is one of" : "is not one of", two);
            default:
                problem = "Part of the condition is missing.";
                return null;
        }
    }

    [GeneratedRegex(@"^%([^%\s]+)%$")]
    private static partial Regex OneVariable();
}
