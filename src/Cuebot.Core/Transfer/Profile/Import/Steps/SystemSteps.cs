using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Desktop.Hotkeys;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Only translates the reader's cleaned values. The profile review locks each of these steps separately.</summary>
internal sealed class SystemSteps : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["ExternalProgramActionModel", "ScriptActionModel", "InputActionModel", "WebRequestActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var f = step.Fields;
        switch (step.Kind)
        {
            case "ExternalProgramActionModel":
                var path = context.Text(f.Text("FilePath"));
                if (string.IsNullOrWhiteSpace(path)) return StepTranslation.NotYet("Choose the program again.");
                var end = path.LastIndexOfAny(['/', '\\']);
                var directory = end < 0 ? "" : path[..(end + 1)];
                var timeout = f.Integer("TimeoutSeconds");
                if (timeout is > 4294967) return StepTranslation.NotYet("This program waits longer than Cuebot can wait.");
                var capture = f.Flag("SaveOutput");
                return StepTranslation.Of(context.Make("core.runProgram", ("path", path), ("workingDirectory", directory),
                    ("arguments", context.Text(f.Text("Arguments"))), ("captureOutput", LocalReview.Flag(capture)),
                    ("wait", LocalReview.Flag(capture || f.Flag("WaitForFinish"))), ("waitSeconds", (timeout > 0 ? timeout : 30).ToString(CultureInfo.InvariantCulture))));
            case "ScriptActionModel":
                if (f.Text("Script") is not { Length: > 0 } code) return StepTranslation.NotYet("There is no code to review.");
                if (f.Choice("ActionType")?.Number is not (0 or 1)) return StepTranslation.NotYet("Cuebot cannot run this script language.");
                context.Item.KeepOff(LocalReview.Difference(step)!);
                return StepTranslation.Of(context.Make(f.Integer("ActionType") == 0 ? "code.csharp" : "code.python", ("code", code)));
            case "InputActionModel":
                if (f.Choice("Mouse") is not null || f.Integer("ActionType") is not (0 or 1) || HotkeyImport.Key(f) is not { } key)
                    return StepTranslation.NotYet("Cuebot cannot send this key or mouse action.");
                var modifiers = (f.Flag("Control") ? HotkeyModifiers.Ctrl : 0) | (f.Flag("Shift") ? HotkeyModifiers.Shift : 0) | (f.Flag("Alt") ? HotkeyModifiers.Alt : 0);
                return StepTranslation.Of(context.Make("input.keyboardPress", ("keys", new HotkeyGesture(modifiers, key).ToString()), ("hold", "250")));
            default: return Request(f, context);
        }
    }

    private static StepTranslation Request(SourceFields fields, SourceStepContext context)
    {
        var path = fields.Text("Url") ?? "";
        if (Path.IsPathFullyQualified(path) || path.Length >= 3 && path[1] == ':' && path[2] == '\\')
        {
            var read = context.Make("core.readFile", ("path", context.Text(path)), ("variable", "httpResponse"));
            return Result(read);
        }
        var method = fields.Integer("HttpMethod", fields["HttpMethod"] is null ? 0 : -1) switch { 0 => "GET", 1 => "POST", 2 => "PUT", 3 => "DELETE", _ => null };
        if (method is null || path.Length == 0) return StepTranslation.NotYet("Check the web address and request method.");
        var headers = new List<string>();
        var contentType = "application/json";
        foreach (var (key, value) in fields.Map("CustomHeaders"))
        {
            if (value.Text is not { } text || key.IndexOfAny(['\r', '\n', ':']) >= 0 || text.IndexOfAny(['\r', '\n']) >= 0)
                return StepTranslation.NotYet("Review the web request headers. A header could not be read safely.");
            if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) contentType = context.Text(text);
            else headers.Add(key + ": " + context.Text(text));
        }
        var body = method is "POST" or "PUT" ? context.Text(fields.Text("RequestBody")) : "";
        context.UseResolver();
        return Result(context.Make("core.httpRequest", ("url", context.Text(path)), ("method", method), ("timeout", "10"),
            ("headers", string.Join('\n', headers)), ("contentType", contentType), ("body", body), ("variable", "httpResponse"), ("sourceWeb", "true")));

        StepTranslation Result(Actions.SubActionDefinition request)
        {
            if (fields.Integer("ResponseType") == 0) return StepTranslation.Of(request);
            var read = new List<Actions.SubActionDefinition>();
            foreach (var (key, name) in fields.Map("JSONToSpecialIdentifiers"))
            {
                var variable = SetTextStep.NameOf(name.Text);
                if (variable.Length == 0 || key.Contains('$') || key.Contains('\'') || key.Contains(']')) return StepTranslation.NotYet("Check the JSON paths and result names.");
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
