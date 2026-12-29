using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Desktop.Hotkeys;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Only translates the reader's cleaned values. The profile review locks each of these steps separately.</summary>
internal sealed class SystemSteps : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["ExternalProgramActionModel", "ScriptActionModel", "InputActionModel", "WebRequestActionModel"];

    internal static string? Problem(SourceStep step)
    {
        var f = step.Fields;
        switch (step.Kind)
        {
            case "ExternalProgramActionModel":
                return string.IsNullOrWhiteSpace(f.Text("FilePath")) ? "Choose the program again."
                    : f.Integer("TimeoutSeconds") is > 4294967 ? "This program waits longer than Cuebot can wait." : null;
            case "ScriptActionModel":
                return f.Text("Script") is not { Length: > 0 } ? "There is no code to review."
                    : f.Choice("ActionType")?.Number is not (0 or 1) ? "Cuebot cannot run this script language." : null;
            case "InputActionModel":
                return f.Choice("Mouse") is not null || f.Integer("ActionType") is not (0 or 1) || HotkeyImport.Key(f) is null ? "Cuebot cannot send this key or mouse action." : null;
            default:
                if (Local(f.Text("Url") ?? "")) return JsonProblem(f);
                if (Method(f) is null || string.IsNullOrEmpty(f.Text("Url"))) return "Check the web address and request method.";
                return f.Map("CustomHeaders").Any(h => h.Value.Text is not { } text || h.Key.IndexOfAny(['\r', '\n', ':']) >= 0 || text.IndexOfAny(['\r', '\n']) >= 0)
                    ? "Review the web request headers. A header could not be read safely." : JsonProblem(f);
        }
    }

    private static string? JsonProblem(SourceFields f) => f.Integer("ResponseType") != 0 && f.Map("JSONToSpecialIdentifiers").Any(p =>
        SetTextStep.NameOf(p.Value.Text).Length == 0 || p.Key.Contains('$') || p.Key.Contains('\'') || p.Key.Contains(']')) ? "Check the JSON paths and result names." : null;

    private static bool Local(string path) => Path.IsPathFullyQualified(path) || path.Length >= 3 && path[1] == ':' && path[2] == '\\';
    private static string? Method(SourceFields f) => f.Integer("HttpMethod", f["HttpMethod"] is null ? 0 : -1) switch { 0 => "GET", 1 => "POST", 2 => "PUT", 3 => "DELETE", _ => null };

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var f = step.Fields;
        switch (step.Kind)
        {
            case "ExternalProgramActionModel":
                var path = context.Text(LocalReview.PathOf(f));
                if (path.IndexOfAny(['$', '%']) >= 0) context.UseResolver();
                var end = path.LastIndexOfAny(['/', '\\']);
                var directory = end < 0 ? "" : path[..(end + 1)];
                var timeout = f.Integer("TimeoutSeconds");
                var capture = f.Flag("SaveOutput");
                return StepTranslation.Of(context.Make("core.runProgram", ("path", path), ("workingDirectory", directory),
                    ("arguments", context.Text(f.Text("Arguments"))), ("captureOutput", LocalReview.Flag(capture)),
                    ("wait", LocalReview.Flag(capture || f.Flag("WaitForFinish"))), ("waitSeconds", (timeout > 0 ? timeout : 30).ToString(CultureInfo.InvariantCulture))));
            case "ScriptActionModel":
                context.Item.KeepOff(LocalReview.Difference(step)!);
                return StepTranslation.Of(context.Make(f.Integer("ActionType") == 0 ? "code.csharp" : "code.python", ("code", f.Text("Script")!)));
            case "InputActionModel":
                var modifiers = (f.Flag("Control") ? HotkeyModifiers.Ctrl : 0) | (f.Flag("Shift") ? HotkeyModifiers.Shift : 0) | (f.Flag("Alt") ? HotkeyModifiers.Alt : 0);
                return StepTranslation.Of(context.Make("input.keyboardPress", ("keys", new HotkeyGesture(modifiers, HotkeyImport.Key(f)!).ToString()), ("hold", "250")));
            default: return Request(f, context);
        }
    }

    private static StepTranslation Request(SourceFields fields, SourceStepContext context)
    {
        var path = fields.Text("Url") ?? "";
        if (Local(path))
        {
            var read = context.Make("core.readFile", ("path", context.Text(path)), ("variable", "httpResponse"));
            return Result(read);
        }
        var method = Method(fields)!;
        var headers = new List<string>();
        var contentType = "application/json";
        foreach (var (key, value) in fields.Map("CustomHeaders"))
        {
            var text = value.Text!;
            if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) contentType = context.Text(text);
            else headers.Add(key + ": " + context.Text(text));
        }
        var body = method is "POST" or "PUT" ? context.Text(fields.Text("RequestBody")) : "";
        context.UseResolver();
        return Result(context.Make("core.httpRequest", ("url", context.Text(path)), ("method", method), ("timeout", "10"),
            ("headers", string.Join('\n', headers)), ("contentType", contentType), ("body", body), ("variable", "httpResponse"), ("sourceWeb", "true")));

        StepTranslation Result(Actions.SubActionDefinition request)
        {
            if (fields.Integer("ResponseType") == 0)
            {
                SourceReads.Forget(fields, "JSONToSpecialIdentifiers");
                return StepTranslation.Of(request);
            }
            var read = new List<Actions.SubActionDefinition>();
            foreach (var (key, name) in fields.Map("JSONToSpecialIdentifiers"))
            {
                var variable = SetTextStep.NameOf(name.Text);
                var jsonPath = "$";
                foreach (var part in key.Split('/', StringSplitOptions.RemoveEmptyEntries))
                    jsonPath += int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _) ? $"[{part}]" : $"['{part}']";
                read.Add(context.Make("core.jsonGetValue", ("argument", "httpResponse"), ("path", jsonPath), ("variable", variable)));
            }
            if (request.Type == "core.readFile") return StepTranslation.Of([request, .. read]);
            var success = context.Make("core.if", ("left", "%httpSuccess%"), ("operator", "equals"), ("right", "True"));
            success.Branches[IfSubAction.True] = read;
            return StepTranslation.Of(request, success);
        }
    }
}
