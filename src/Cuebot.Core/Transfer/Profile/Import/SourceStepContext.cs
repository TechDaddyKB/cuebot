using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Turns one kind of step of the source into Cuebot steps. Register one through DI for each kind Cuebot learns.</summary>
public interface ISourceStepTranslator
{
    /// <summary>The saved type names it is for, such as <c>ChatActionModel</c> (<see cref="SourceStep.Kind"/>).</summary>
    IReadOnlyCollection<string> Kinds { get; }

    /// <summary>
    /// Only called for steps the report's rules allow. It must not guess: what it is not sure about is
    /// <see cref="StepTranslation.NotYet"/>, and the step is then kept as a note that never runs.
    /// </summary>
    StepTranslation Translate(SourceStep step, SourceStepContext context);
}

/// <summary>The answer of a translator.</summary>
public sealed class StepTranslation
{
    private StepTranslation(IReadOnlyList<SubActionDefinition> steps, string? problem, bool notYet = false) => (Steps, Problem, IsPlaceholder) = (steps, problem, notYet);

    internal IReadOnlyList<SubActionDefinition> Steps { get; }
    internal string? Problem { get; }

    /// <summary>These Cuebot steps do it. Several are put in one group, so that one step stays one step.</summary>
    public static StepTranslation Of(params IReadOnlyList<SubActionDefinition> steps) =>
        steps.Count > 0 ? new(steps, null) : throw new ArgumentException("No steps; use Nothing.", nameof(steps));

    /// <summary>The step did nothing in the other bot either. A note takes its place.</summary>
    public static StepTranslation Nothing(string why) => new([], why);

    /// <summary>Cuebot cannot do this step. <paramref name="why"/> is shown to the streamer.</summary>
    public static StepTranslation NotYet(string why) => new([], why, notYet: true);

    internal bool IsPlaceholder { get; }
}

/// <summary>The action that is being made, for the translators of its steps.</summary>
public sealed class SourceStepContext
{
    private readonly ISourceTextConverter _texts;
    private readonly SourceStepTranslators _translators;
    private string _place = "";
    private int _made, _variables;
    private bool _enabled = true;

    internal SourceStepContext(ProfileImportBuilder builder, ProfileImportDraft item, SourceStepTranslators translators, ISourceTextConverter texts) =>
        (Builder, Item, _translators, _texts) = (builder, item, translators, texts);

    public ProfileImportBuilder Builder { get; }

    /// <summary>The item the steps belong to: say here what is different, or why it has to stay off.</summary>
    public ProfileImportDraft Item { get; }

    /// <summary>All settings of the source.</summary>
    public SourceFields Settings => Builder.Source.Settings;

    /// <summary>The step being translated and all steps around it were switched on in the other bot.</summary>
    internal bool Enabled => _enabled;
    internal StepDestinations Rules => _translators.Rules;

    /// <summary>A text holds codes only the resolver for imported items can answer.</summary>
    internal bool NeedsResolver { get; private set; }
    internal void UseResolver() => NeedsResolver = true;

    /// <summary>A text as Cuebot writes it. Every text of the source has to go through here.</summary>
    public string Text(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var result = _texts.Convert(text);
        NeedsResolver |= result.NeedsResolver;
        if (_enabled)
            foreach (var code in result.Unknown) Item.KeepOff($"Cuebot cannot answer the text code ${code}. Check this text before switching it on.");
        return result.Text;
    }

    /// <summary>A Cuebot step with an id that is the same in every import.</summary>
    public SubActionDefinition Make(string type, params IReadOnlyList<(string Key, string Value)> settings)
    {
        var step = new SubActionDefinition { Id = Builder.IdOf(Item.Source, $"{_place}#{Commands.ChatArgs.Invariant(_made++)}"), Type = type };
        foreach (var (key, value) in settings) step.Parameters[key] = value;
        return step;
    }

    /// <summary>A variable name for this action only, for a step that needs one of its own.</summary>
    public string OwnVariable(string stem) => stem + Commands.ChatArgs.Invariant(++_variables);

    /// <summary>Steps inside a step, or the steps of a command, in order.</summary>
    public List<SubActionDefinition> Steps(IEnumerable<SourceStep> steps)
    {
        var made = new List<SubActionDefinition>();
        foreach (var step in steps)
        {
            var (place, count, enabled) = (_place, _made, _enabled);
            _enabled &= step.Enabled;
            (_place, _made) = (step.Id.Key, 0);
            var translated = _translators.Translate(step, this);
            if (translated.Type is not (GroupSubAction.Id or CommentSubAction.Id) && LocalReview.Label(step) is { } label)
            {
                // Notes are literal, even if the label happens to look like a code. Never give a random group an extra choice.
                var note = Make(CommentSubAction.Id, ("text", label));
                note.Enabled = false;
                var group = Make(GroupSubAction.Id, ("name", StepDestinations.Title(step)));
                group.Enabled = translated.Enabled;
                group.Branches[GroupSubAction.Steps] = [note, translated];
                translated = group;
            }
            made.Add(translated);
            (_place, _made, _enabled) = (place, count, enabled);
        }
        return made;
    }

    /// <summary>The Cuebot action of a command of the source, for a setting that names an action. Null when there is none.</summary>
    public string? Action(Guid command) =>
        Builder.FindCommand(command) is { } found && CommandImport.HasAction(found, Builder.Source) ? Builder.IdOf(found.Id, CommandImport.ActionRole).ToString("D") : null;

    /// <summary>The Cuebot chat command of a command of the source, or null when it has none.</summary>
    public string? Command(Guid command) =>
        Builder.FindCommand(command) is { } found && CommandImport.IsChat(found) ? Builder.IdOf(found.Id, CommandImport.CommandRole).ToString("D") : null;

    /// <summary>
    /// The global variable a step may write to, or null with the reason. A variable the streamer has already is never
    /// touched by something imported.
    /// </summary>
    internal string? Variable(string name, out string problem)
    {
        problem = "";
        if (Builder.Counters.TryGetValue(name, out var counter))
        {
            problem = counter.Problem ?? "";
            return counter.Variable;
        }
        if (!Builder.Globals.Contains(name) || !Builder.Globals.IsPersisted(name)) return name;
        problem = $"Cuebot already has a variable called \"{MoveTexts.Line(name)}\", which this step would change.";
        return null;
    }
}

/// <summary>Finds the translator of a step, and makes the note that stands for a step without one.</summary>
internal sealed class SourceStepTranslators
{
    /// <summary>The value of <see cref="BundleImporter.PlaceholderMarkerKey"/> on notes made here.</summary>
    public const string PlaceholderSource = "sourceProfile";
    private const string PlaceholderJsonKey = "sourceJson";
    private const int MostJson = 32 * 1024;

    private readonly Dictionary<string, ISourceStepTranslator> _byKind = new(StringComparer.Ordinal);
    private readonly StepDestinations _rules;
    private readonly Destinations.ProfileDestinationCatalog _catalog = Destinations.ProfileDestinationCatalog.Default;

    internal StepDestinations Rules => _rules;

    /// <param name="translators">A later one for the same kind replaces an earlier one.</param>
    public SourceStepTranslators(IEnumerable<ISourceStepTranslator> translators, SourceProfile profile)
    {
        foreach (var translator in translators)
            foreach (var kind in translator.Kinds) _byKind[kind] = translator;
        _rules = new StepDestinations(_catalog, profile.Settings.Choice("DefaultStreamingSoftware")?.Number, profile.Widgets, profile.OverlayPages);
    }

    public SubActionDefinition Translate(SourceStep step, SourceStepContext context)
    {
        if (step.Enabled && (LocalReview.Difference(step) ?? QueueSteps.Difference(step, context.Settings)) is { } note) context.Item.Note(note);
        if (step.Enabled && LocalReview.MissingFile(step) is { } problem) context.Item.KeepOff(problem);
        var result = Find(step, context);
        CarryOnSteps.Mark(result.Steps);
        SubActionDefinition made;
        // The note says that the step did not come over, and holds what it was set to.
        if (result.Problem is not null) SourceReads.Cover(step.Fields);
        if (result.IsPlaceholder) made = Placeholder(step, result.Problem!, context);
        else if (result.Steps.Count == 0) made = context.Make(CommentSubAction.Id, ("text", $"{Title(step)}: {result.Problem}"));
        else if (result.Steps.Count == 1) made = result.Steps[0];
        else
        {
            made = context.Make(GroupSubAction.Id, ("name", Title(step)));
            made.Branches[GroupSubAction.Steps] = [.. result.Steps];
        }
        if (!step.Enabled) made.Enabled = false;
        return made;
    }

    private StepTranslation Find(SourceStep step, SourceStepContext context)
    {
        if (!step.IsKnown) return StepTranslation.NotYet("Cuebot does not know this step.");
        // Speech has its own rule for every service, the same one the report uses.
        if (step.Kind == "TextToSpeechActionModel" && _byKind.TryGetValue(step.Kind, out var speech)) return speech.Translate(step, context);
        if (_rules.Checks(step).FirstOrDefault(c => c.Blocks) is { } check) return StepTranslation.NotYet(check.Text);
        if (step.Fields.Choice("ProviderType")?.IsUncertain == true || step.Fields.Choice("ActionType")?.IsUncertain == true)
            return StepTranslation.NotYet("This number meant different things in different versions. Choose the setting again.");
        // The report's rules decide what cannot come over, so that the report and the import never disagree.
        foreach (var rule in _rules.Find(step))
            if (!rule.IsKnown) return StepTranslation.NotYet("Cuebot cannot tell what this step does.");
            else if (MoveReportBuilder.OutcomeOf(rule) is MoveOutcome.Later or MoveOutcome.StaysOff) return StepTranslation.NotYet(_catalog.FormatReason(rule));
        if (LocalReview.Problem(step) is { } problem) return StepTranslation.NotYet(problem);
        return _byKind.TryGetValue(step.Kind, out var translator) ? translator.Translate(step, context)
            : StepTranslation.NotYet("Cuebot cannot bring this kind of step over yet.");
    }

    /// <summary>
    /// A switched-off note with everything the step held, without its logins. Steps inside it come along switched off, so
    /// nothing is lost and nothing runs.
    /// </summary>
    private static SubActionDefinition Placeholder(SourceStep step, string why, SourceStepContext context)
    {
        var title = Title(step);
        if (step.Enabled) context.Item.Placeholders.Add($"{title}: {why}");
        var made = context.Make(CommentSubAction.Id, ("text", $"Not brought over: {title}. {why}"));
        made.Enabled = false;
        made.Parameters[BundleImporter.PlaceholderMarkerKey] = PlaceholderSource;
        made.Parameters[BundleImporter.PlaceholderTypeKey] = title;
        made.Parameters[PlaceholderJsonKey] = SourceJson.Write(step.Fields, MostJson);
        if (step.Children.Count == 0) return made;

        var children = context.Steps(step.Children);
        foreach (var child in children) child.Enabled = false;
        var group = context.Make(GroupSubAction.Id, ("name", $"Not brought over: {title}"));
        group.Enabled = false;
        group.Branches[GroupSubAction.Steps] = [made, .. children];
        return group;
    }

    private static string Title(SourceStep step)
    {
        var kind = step.IsKnown ? StepDestinations.Title(step) : "Unknown step";
        return MoveTexts.Line(step.Name) is { Length: > 0 } name && !string.Equals(name, kind, StringComparison.OrdinalIgnoreCase) ? $"{kind} \"{name}\"" : kind;
    }
}
