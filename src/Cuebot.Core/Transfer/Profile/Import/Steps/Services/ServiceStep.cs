using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Steps for streaming programs, platforms, services and the overlay.</summary>
internal static class ServiceSteps
{
    public static void AddServiceSteps(this IServiceCollection services)
    {
        services.AddSingleton<ISourceStepTranslator, StreamingSoftwareStep>();
        services.AddSingleton<ISourceStepTranslator, TwitchStep>();
        services.AddSingleton<ISourceStepTranslator, PlatformSteps>();
        services.AddSingleton<ISourceStepTranslator, DiscordStep>();
        services.AddSingleton<ISourceStepTranslator, WebServiceSteps>();
        services.AddSingleton<ISourceStepTranslator, StageSteps>();
        services.AddSingleton<ISourceStepTranslator, AvatarSteps>();
        services.AddSingleton<ISourceStepTranslator, OverlayStep>();
    }
}

/// <summary>
/// A translator that tells the streamer the same differences as the report: the reasons of the rules for the step and what
/// <see cref="StepChecks"/> says about its settings.
/// </summary>
internal abstract class ServiceStep(params string[] kinds) : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds => kinds;

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var made = Make(step, step.Fields, step.Fields.Choice("ActionType")?.Number, context);
        if (made is not { Count: > 0 }) return StepTranslation.NotYet(Differences(step, context).Select(d => d.Text).FirstOrDefault() ?? "Cuebot cannot bring this step over yet.");
        if (step.Enabled)
            foreach (var (outcome, text) in Differences(step, context))
            {
                var note = $"{StepDestinations.Title(step)}: {text}";
                // The step cannot do its work until the streamer did something, so the command waits for that.
                if (outcome == MoveOutcome.NeedsYou) context.Item.KeepOff(note);
                else context.Item.Note(note);
            }
        return StepTranslation.Of(made);
    }

    /// <summary>The Cuebot steps, or null when there is none for these settings.</summary>
    protected abstract IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields fields, long? mode, SourceStepContext context);

    private static IEnumerable<(MoveOutcome Outcome, string Text)> Differences(SourceStep step, SourceStepContext context)
    {
        var catalog = ProfileDestinationCatalog.Default;
        return context.Rules.Find(step).Select(r => (Outcome: MoveReportBuilder.OutcomeOf(r), Text: catalog.FormatReason(r)))
            .Where(r => r.Outcome is MoveOutcome.Differs or MoveOutcome.NeedsYou)
            .Concat(StepChecks.For(step, context.Rules.SoftwareTarget(step.Fields)).Select(c => (c.Outcome, c.Text)));
    }

    protected static string YesNo(bool value) => value ? StepTexts.Yes : StepTexts.No;

    /// <summary>"on", "off" or, when nothing was saved, "switch".</summary>
    protected static string Switch(SourceFields fields, string name, string on, string off, string toggle = "Toggle") =>
        fields[name]?.Flag switch { true => on, false => off, null => toggle };

    /// <summary>A setting that is a number or a text with codes.</summary>
    protected static string Text(SourceFields fields, string name, SourceStepContext context) => context.Text(StepChecks.Words(fields, name));

    /// <summary>An amount in another unit; a text that is filled in later is worked out then.</summary>
    protected static string Times(string text, int factor)
    {
        if (StepTexts.TryNumber(text, out var number)) return StepTexts.Text(number * factor);
        return text.Trim().Length == 0 ? "" : $"$math(({text})*{Commands.ChatArgs.Invariant(factor)})$";
    }

    protected static (string, string)[] Filled(params (string Key, string Value)[] settings) => [.. settings.Where(s => !string.IsNullOrWhiteSpace(s.Value))];
}
