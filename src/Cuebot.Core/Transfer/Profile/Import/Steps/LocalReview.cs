namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Checks shared by the read-only report and the move. Never put a private path in a reason.</summary>
internal static class LocalReview
{
    /// <summary>The name the streamer gave the step; null for the name every new step of its kind starts with.</summary>
    internal static string? Label(SourceStep step)
    {
        var label = Reports.MoveTexts.Line(step.Name);
        var name = Letters(label);
        return name.Length == 0 || Same(step.Kind) || Same(Reports.StepDestinations.Title(step)) || StartName(step.Kind) is { } start && Same(start) ? null : label;

        bool Same(string other) => name.Equals(Letters(other), StringComparison.OrdinalIgnoreCase);
    }

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit));

    private static string? StartName(string kind) => kind switch
    {
        "TITSActionModel" => "Twitch Integrated Throwing",
        "AitumActionModel" => "Aitum Vertical + Multistream",
        "RearSilverActionModel" => "RearSilver Avatar Suite",
        _ => null,
    };

    public static string? Difference(SourceStep step) => step.Kind switch
    {
        "FileActionModel" when step.Fields.Choice("ActionType")?.Number is 11 or 12 or 13 => "Cuebot looks at the first 10,000 lines of the file.",
        "ExternalProgramActionModel" when step.Fields.Flag("SaveOutput") => "Cuebot keeps the first 1,000 lines that the program prints.",
        "ExternalProgramActionModel" when !step.Fields.Flag("ShowWindow") => "The program may show its window. The other bot opened it hidden.",
        "WebRequestActionModel" when step.Fields.Integer("ResponseType") == 0 => "Cuebot leaves codes such as &amp; in the answer as they are.",
        "ScriptActionModel" => "Review the code and adapt its entry point and result. Use Cuebot variables in code. Viewer text is never pasted into a script.",
        "InputActionModel" when step.Fields.Choice("ActionType")?.Number == 1 => "Cuebot releases the key after a quarter of a second.",
        "ConsumablesActionModel" when step.Fields.Integer("ActionType") is 3 or 5 => "Cuebot changes the points of viewers who chatted a short while ago. It does not know who only watches.",
        "ConsumablesActionModel" when step.Fields.Integer("ActionType") is 2 or 4 && !string.IsNullOrWhiteSpace(step.Fields.Text("Username"))
            && step.Fields.Flag("UsersMustBePresent", true) => "Cuebot changes these points only for a viewer who chatted a short while ago.",
        "ModerationActionModel" when step.Fields.Integer("ActionType") is 0 or 1 or 3 => "Cuebot never times out or bans moderators and VIPs.",
        "CommandActionModel" when step.Fields.Choice("ActionType")?.Number == 11 => "A step that resumes every queue also resumes the welcome queue.",
        _ => null,
    };

    /// <summary>Why this step comes over as a note. The report and the import ask the same question.</summary>
    public static string? Problem(SourceStep step) => step.Kind switch
    {
        "SoundActionModel" or "TextToSpeechActionModel" => AudioSteps.Problem(step),
        "FileActionModel" => FileStep.Problem(step.Fields),
        "ExternalProgramActionModel" or "ScriptActionModel" or "InputActionModel" or "WebRequestActionModel" => SystemSteps.Problem(step),
        "ConsumablesActionModel" or "ModerationActionModel" => ViewerSteps.Problem(step),
        "RandomActionModel" or "RepeatActionModel" => ContainerSteps.Problem(step),
        "WaitActionModel" => WaitStep.Problem(step),
        "GameQueueActionModel" => QueueSteps.Problem(step),
        _ => null,
    };

    public static string? MissingFile(SourceStep step)
    {
        if (step.Kind is not ("FileActionModel" or "ExternalProgramActionModel" or "SoundActionModel")
            || step.Kind == "SoundActionModel" && step.Fields.Integer("ActionType") != 0) return null;
        // Writing makes the file.
        if (step.Kind == "FileActionModel" && step.Fields.Integer("ActionType", -1) is 0 or 1) return null;
        var path = PathOf(step.Fields);
        foreach (var part in path.Split('|'))
        {
            if (part.Length == 0 || Remote(part) || part.Contains('$')) continue;
            // Windows finds a program such as "notepad" by itself.
            if (step.Kind == "ExternalProgramActionModel" && part.IndexOfAny(['/', '\\']) < 0) continue;
            // No network shares or relative paths are probed from a backup.
            if (!Path.IsPathFullyQualified(part) || part.StartsWith(@"\\", StringComparison.Ordinal) || part.StartsWith("//", StringComparison.Ordinal)
                || !File.Exists(part)) return "Cuebot could not find this file on this computer. Check its path before switching the command on.";
        }
        return null;
    }

    /// <summary>A path as it is on this computer: it may start with %USERPROFILE%.</summary>
    public static string PathOf(SourceFields fields) => Environment.ExpandEnvironmentVariables(fields.Text("FilePath") ?? "");

    public static bool Remote(string path) => path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
    public static string Flag(bool value) => value ? StepTexts.Yes : StepTexts.No;
}
