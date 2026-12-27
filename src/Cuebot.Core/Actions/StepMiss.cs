namespace Cuebot.Core.Actions;

/// <summary>
/// Why a step could not do its work although nothing is wrong with it. Everything else a step can fail with (a refused
/// approval, a missing permission, a rejected or unanswered request, a wrong setting) is a failure and never one of these.
/// </summary>
public enum StepMiss
{
    /// <summary>The program, platform or service is not connected, and nothing was sent.</summary>
    NotConnected,

    /// <summary>The scene, source, reward, user or other thing the step is about does not exist there.</summary>
    TargetNotFound,

    /// <summary>The file the step reads does not exist.</summary>
    InputFileMissing,
}

/// <summary>What a marked step does after a <see cref="StepMiss"/> (<see cref="SubActionDefinition.AfterMiss"/>).</summary>
public enum AfterMiss
{
    /// <summary>The next step of the list runs.</summary>
    NextStep,

    /// <summary>The rest of the list is skipped, because it needs this step; the list around it goes on.</summary>
    EndList,
}

/// <summary>
/// Lets a step's error say that it was a <see cref="StepMiss"/>. The error keeps its type and text, so whoever does not
/// ask sees no difference.
/// </summary>
public static class StepMisses
{
    private const string Key = "Cuebot.StepMiss";

    /// <summary>For the place that throws: <c>throw new XException("...").AsMiss(StepMiss.TargetNotFound)</c>.</summary>
    public static T AsMiss<T>(this T error, StepMiss miss) where T : Exception
    {
        error.Data[Key] = miss;
        return error;
    }

    /// <summary>What was missed, or null when this is a real failure. Only the error itself counts, not one inside it.</summary>
    public static StepMiss? Miss(this Exception error) => error.Data[Key] is StepMiss miss ? miss : null;

    /// <summary>An error that repeats the text of <paramref name="inner"/> is the same miss.</summary>
    public static T AsMissOf<T>(this T error, Exception inner) where T : Exception =>
        inner.Miss() is { } miss ? error.AsMiss(miss) : error;

    /// <summary>
    /// Takes away what an earlier step of the same kind found, so that the steps after a miss do not work with it: the
    /// variables of a lookup are gone, and a variable that says whether it worked is false.
    /// </summary>
    /// <param name="skipped">The steps that are skipped with it. What they would have set is as old.</param>
    internal static void ForgetResults(ActionRunContext context, SubActionDefinition step, IEnumerable<SubActionDefinition> skipped)
    {
        var args = context.Args;
        var known = (IEnumerable<string>?)ActionHelp.SubAction(step.Type)?.Variables.Keys ?? [];
        switch (step.Type)
        {
            case "twitch.getUserInfo" or "kick.getUserInfo":
                var start = step.Parameters.GetValueOrDefault("prefix")?.Trim() is { Length: > 0 } own ? own : "target";
                foreach (var name in args.Keys.Where(k => k.StartsWith(start, StringComparison.OrdinalIgnoreCase)).ToArray()) Forget(name);
                args[start + "Found"] = false;
                break;
            case "obs.getCurrentScene" or "slobs.getCurrentScene" or "youtube.getChannelInfo":
                foreach (var name in known) Forget(name);
                break;
            case "overlays.layer" or "overlays.showOnce" or "speech.speak" or "chat.moderate":
                foreach (var name in known) Forget(name);
                if (step.Type == "speech.speak") args["success"] = false;
                if (step.Type == "chat.moderate") args["moderationSuccess"] = false;
                return;
            case "points.add" or "points.remove" or "points.transfer":
                foreach (var suffix in new[] { "", "Formatted", "User", "UserId", "Platform" })
                {
                    Forget("points" + suffix);
                    if (step.Type == "points.transfer") Forget("targetPoints" + suffix);
                }
                args[step.Type switch { "points.add" => "pointsAdded", "points.remove" => "pointsRemoved", _ => "pointsTransferred" }] = 0L;
                args["pointsSkipped"] = true;
                return;
            default:
                foreach (var name in known)
                    if (name.EndsWith("success", StringComparison.OrdinalIgnoreCase)) args[name] = false;
                return;
        }
        foreach (var next in Transfer.TransferReferences.Walk(skipped))
        {
            if (!next.Enabled || next.Type != "core.setArgument" || next.Parameters.GetValueOrDefault("name")?.Trim() is not { Length: > 0 } name) continue;
            if (name.EndsWith("Found", StringComparison.OrdinalIgnoreCase)) args[name] = false;
            else Forget(name);
        }

        void Forget(string name)
        {
            if (!name.StartsWith("__", StringComparison.Ordinal)) args.Remove(name);   // those are Cuebot's own marks
        }
    }
}
