using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using static Cuebot.Core.BuiltIn.EditFileLinesSubAction;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed class FileStep : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["FileActionModel"];

    internal static string? Problem(SourceFields f)
    {
        var mode = f.Integer("ActionType", -1);
        var path = f.Text("FilePath") ?? "";
        if (string.IsNullOrWhiteSpace(path)) return "Choose the file again.";
        if (mode is 2 or 3 or 4 or 5 or 6 or >= 10 && SetTextStep.NameOf(f.Text("TransferText")).Length == 0) return "Choose a name for the result.";
        if (LocalReview.Remote(path) && mode != 2) return "Only a whole file can be read from a web address.";
        if (mode == 9 && f.Flag("CaseSensitive")) return "Cuebot ignores capital letters when removing a matching line.";
        if (mode is >= 5 and <= 9 && path.Contains('$')) return "Cuebot changes lines only in a file with a fixed name.";
        return null;
    }

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var f = step.Fields;
        var mode = f.Integer("ActionType", -1);
        var path = context.Text(LocalReview.PathOf(f));
        // Values from chat are looked at before they become part of a path.
        if (path.IndexOfAny(['$', '%']) >= 0) context.UseResolver();
        var transfer = f.Text("TransferText");
        var name = SetTextStep.NameOf(transfer);
        if (LocalReview.Remote(path))
        {
            context.UseResolver();
            return StepTranslation.Of(context.Make("core.httpRequest", ("url", path), ("method", "GET"), ("sourceWeb", "true"), ("variable", name)));
        }

        var index = mode is 3 or 5 or 7 ? context.Text(f.Text("LineIndex")) : "";
        switch (mode)
        {
            case 0 or 1:
                return StepTranslation.Of(context.Make("core.writeFile", ("path", path), ("content", context.Text(transfer)),
                    ("mode", mode == 0 ? WriteFileSubAction.Overwrite : WriteFileSubAction.AppendLine), ("newLine", "false"), ("createFolders", "true")));
            case 2: return StepTranslation.Of(Read("core.readFile", name));
            case 3: return StepTranslation.Of(context.Make("core.readSpecificLine", ("path", path), ("variable", name), ("lineNumber", index)));
            case 4: return StepTranslation.Of(context.Make("core.readRandomLine", ("path", path), ("variable", name), ("skipEmpty", "false")));
            case 5 or 6 or 7 or 8 or 9:
                var edit = context.Make(Id, ("path", path), ("action", mode is 7 or 8 ? Insert : Remove),
                    ("where", mode switch { 6 or 8 => AtRandom, 9 => Equal, _ => AtNumber }));
                if (mode is 5 or 7) edit.Parameters["lineNumber"] = index;
                if (mode is 7 or 8 or 9) edit.Parameters[mode == 9 ? "find" : "content"] = context.Text(transfer);
                return mode is 5 or 6 ? StepTranslation.Of(edit, Set(name, "%removedLine%")) : StepTranslation.Of(edit);
            case 10: return StepTranslation.Of(Read("core.readLines", context.OwnVariable("fileLine")), Set(name, "%lineCount%"));
            case 11 or 12 or 13:
                var prefix = context.OwnVariable("fileLine") + "_";
                var count = context.OwnVariable("lines");
                var number = name + "linenumber";
                var current = $"$parse({prefix}%loopIteration%)$";
                var loop = context.Make(WhileSubAction.Id, ("right", $"%{count}%"), ("maxIterations", "10000"));
                var body = new List<SubActionDefinition> { Set(name, current), Set(number, "$math(%loopIteration%+1)$") };
                if (mode == 12) body.Add(context.Make("core.loopBreak"));
                else body.AddRange(context.Steps(step.Children));
                var chain = new List<SubActionDefinition> { Read("core.readLines", prefix), Set(count, "%lineCount%") };
                if (mode == 11) loop.Branches[WhileSubAction.Body] = body;
                else
                {
                    var search = context.OwnVariable("search");
                    chain.AddRange([Set(search, context.Text(f.Text("SearchText"))), Set(name, ""), Set(number, "0")]);
                    var test = context.Make("core.if", ("left", current), ("operator", "contains"), ("right", $"%{search}%"),
                        ("caseSensitive", LocalReview.Flag(f.Flag("CaseSensitive"))));
                    test.Branches[IfSubAction.True] = body;
                    loop.Branches[WhileSubAction.Body] = [test];
                }
                chain.Add(loop);
                return StepTranslation.Of(chain);
            default: return StepTranslation.NotYet("Check how the file is used.");
        }

        SubActionDefinition Read(string type, string variable) => context.Make(type, ("path", path), ("variable", variable));
        SubActionDefinition Set(string variable, string value) => context.Make("core.setArgument", ("name", variable), ("value", value));
    }
}
