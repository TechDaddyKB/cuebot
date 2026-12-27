namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Checks shared by the read-only report and the move. Never put a private path in a reason.</summary>
internal static class LocalReview
{
    internal static string? Label(SourceStep step)
    {
        var label = Reports.MoveTexts.Line(step.Name);
        return label.Length == 0 || label.Equals(step.Kind, StringComparison.OrdinalIgnoreCase) ||
            label.Equals(Reports.StepDestinations.Title(step), StringComparison.OrdinalIgnoreCase) ? null : label;
    }

    public static string? Difference(SourceStep step) => step.Kind switch
    {
        "FileActionModel" => step.Fields.Choice("ActionType")?.Number switch
        {
            1 => "Cuebot adds a line break after the text. Check the last line of an existing file before appending.",
            5 or 6 or 7 or 8 or 9 => "Cuebot edits one line at a time. Check line endings and the first matching line.",
            10 or 11 or 12 or 13 => "Cuebot counts all lines and checks up to 10,000 lines in a loop.",
            _ => "Check the file and the name used to save its contents. A missing file can leave the result empty.",
        },
        "ExternalProgramActionModel" => "Review the program and its arguments. Cuebot chooses how to open the window and captures up to 1,000 lines from each output.",
        "WebRequestActionModel" => "Review the address, headers and body. Cuebot keeps HTML escapes and leaves missing JSON values blank.",
        "ScriptActionModel" => "Review the code and adapt its entry point and result. Use Cuebot variables in code. Viewer text is never pasted into a script.",
        "InputActionModel" when step.Fields.Choice("ActionType")?.Number == 1 => "Cuebot releases the key after a quarter of a second.",
        "SoundActionModel" when step.Fields.Integer("ActionType") == 0 => "Check the audio device and file format. Cuebot uses the system output when no device is set.",
        "TextToSpeechActionModel" => "Check the voice, output and speech service. Cuebot queues speech and reads plain text.",
        "ConsumablesActionModel" => "Check the currency link. Without it, this step stays off. Cuebot uses its own list of viewers here now.",
        "ModerationActionModel" when step.Fields.Integer("ActionType") == 3 => "Banning a viewer does not separately delete the message that started the command.",
        "UserLookupActionModel" => "Cuebot uses the target viewer variables and asks the selected platform for the account.",
        _ => null,
    };

    public static string? MissingFile(SourceStep step)
    {
        if (step.Kind is not ("FileActionModel" or "ExternalProgramActionModel" or "SoundActionModel")
            || step.Kind == "SoundActionModel" && step.Fields.Integer("ActionType") != 0) return null;
        var path = step.Fields.Text("FilePath") ?? "";
        foreach (var part in path.Split('|'))
        {
            if (Remote(part) || part.Contains('$')) continue;
            // No network shares or relative paths are probed from a backup.
            if (!Path.IsPathFullyQualified(part) || part.StartsWith(@"\\", StringComparison.Ordinal) || part.StartsWith("//", StringComparison.Ordinal)
                || !File.Exists(part)) return "Cuebot could not find this file on this computer. Check its path before switching the command on.";
        }
        return null;
    }

    public static bool Remote(string path) => path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
    public static string Flag(bool value) => value ? StepTexts.Yes : StepTexts.No;
}
