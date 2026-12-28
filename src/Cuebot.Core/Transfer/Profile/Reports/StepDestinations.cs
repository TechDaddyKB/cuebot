using System.Collections.Frozen;
using System.Globalization;
using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Finds the rules of the destination list that fit one step, from what the step is set to do.</summary>
internal sealed class StepDestinations
{
    private const string Model = "ActionModel";
    private const string ObsTarget = " (OBS target)";

    private sealed record Mode(string Text, long? Number, bool Obs, ProfileDestinationEntry Entry);

    private readonly FrozenDictionary<string, Mode[]> _modes;
    private readonly ProfileDestinationCatalog _catalog;

    private readonly long? _defaultSoftware;

    private readonly IReadOnlyList<SourceWidget> _widgets;
    private readonly IReadOnlyList<SourceOverlayPage> _pages;

    public OverlayStepPlan OverlayPlan(SourceFields fields) => OverlayStepPlan.For(fields, _widgets, _pages);

    /// <param name="widgets">The overlay widgets of the source, for steps that change one.</param>
    /// <param name="pages">Overlay endpoints for temporary items.</param>
    public StepDestinations(ProfileDestinationCatalog catalog, long? defaultSoftware = null, IReadOnlyList<SourceWidget>? widgets = null,
        IReadOnlyList<SourceOverlayPage>? pages = null)
    {
        _catalog = catalog;
        _widgets = widgets ?? [];
        _pages = pages ?? [];
        _defaultSoftware = defaultSoftware;
        _modes = catalog.ByArea[DestinationArea.Action].Select(e =>
        {
            var slash = e.Key.IndexOf('/', StringComparison.Ordinal);
            var name = e.Key[(e.Key.IndexOf(':', StringComparison.Ordinal) + 1)..slash];
            var mode = e.Key[(slash + 1)..];
            var obs = name.EndsWith(ObsTarget, StringComparison.Ordinal);
            var digits = mode.TakeWhile(char.IsAsciiDigit).Count();
            long? number = digits > 0 && digits < mode.Length && mode[digits] == ' ' ? long.Parse(mode[..digits], CultureInfo.InvariantCulture) : null;
            return (Name: obs ? name[..^ObsTarget.Length] : name, Mode: new Mode(mode, number, obs, e));
        }).GroupBy(m => m.Name, m => m.Mode).ToFrozenDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>What the step is called: "Text to speech".</summary>
    public static string Title(SourceStep step) => step.IsKnown ? MoveTexts.Words(step.Kind[..^Model.Length]) : "a step Cuebot does not know";

    /// <summary>The rules for this step without the steps inside it; an unknown entry where none fits.</summary>
    public IReadOnlyList<ProfileDestinationEntry> Find(SourceStep step)
    {
        if (!step.IsKnown || !step.Kind.EndsWith(Model, StringComparison.Ordinal) || !_modes.TryGetValue(step.Kind[..^Model.Length], out var modes)) return [Unknown()];
        var f = step.Fields;
        switch (step.Kind)
        {
            case "ChatActionModel":
                return [Named(modes, f.Flag("IsWhisper") ? "whisper" : f.Flag("SendAsStreamer") ? "message as streamer" : "message as bot")];
            case "ConsumablesActionModel":
                if (f.Id("StreamPassID") is not null) return [Named(modes, "0-7 on a stream pass")];
                if (f.Id("InventoryID") is not null) return [Named(modes, "0-7 on an inventory")];
                return [f.Id("CurrencyID") is null ? Unknown() : Numbered(modes, f.Choice("ActionType"))];
            case "InputActionModel":
                return [f.Choice("ActionType")?.Number switch
                {
                    0 or 1 or 2 when f.Choice("Mouse") is not null => Named(modes, "0-2, mouse button"),
                    0 => Named(modes, "0 Click, key"),
                    1 => Named(modes, "1 Press, key"),
                    2 => Named(modes, "2 Release, key"),
                    _ => Unknown(),
                }];
            case "StreamingSoftwareActionModel":
                return Software(modes, f);
            case "OverlayActionModel":
                return Overlay(modes, f);
            case "SoundActionModel" when f["ActionType"] is null:
                return [modes.First(m => m.Number == 0).Entry];   // from before this step could do anything but play a file
            case "TextToSpeechActionModel":
                return [Numbered(modes, f.Choice("ProviderType"))];
            case "WebRequestActionModel":
                return [Numbered(modes, f.Choice("ResponseType"))];
            default:
                return [modes is [{ Number: null } only] ? only.Entry : Numbered(modes, f.Choice("ActionType"))];
        }
    }

    public long? SoftwareTarget(SourceFields fields) =>
        fields.Choice("StreamingSoftwareType")?.Number is 0 ? _defaultSoftware : fields.Choice("StreamingSoftwareType")?.Number;

    private IReadOnlyList<ProfileDestinationEntry> Software(Mode[] modes, SourceFields f)
    {
        var mode = Numbered([.. modes.Where(m => m.Obs)], f.Choice("ActionType"));
        if (!mode.IsKnown || f.Choice("StreamingSoftwareType") is not { } program) return [Unknown()];
        if (program.Number == 0)
        {
            var defaultApp = Named(modes, "target:0:Default");
            if (_defaultSoftware is not > 0) return [defaultApp, Unknown()];
            return [defaultApp, .. ForTarget(modes, f, _defaultSoftware.Value, mode)];
        }
        return ForTarget(modes, f, program.Number, mode);
    }

    private IReadOnlyList<ProfileDestinationEntry> ForTarget(Mode[] modes, SourceFields f, long program, ProfileDestinationEntry mode)
    {
        if (program == 1) return [mode];
        var target = modes.FirstOrDefault(m => !m.Obs && m.Text.StartsWith($"target:{program.ToString(CultureInfo.InvariantCulture)}:", StringComparison.Ordinal))?.Entry ?? Unknown();
        return program switch
        {
            // The list has one rule for all of them. StepChecks knows what has no step there: position, pictures, media, screenshots.
            3 when f.Choice("ActionType")?.Number is 17 => [target, Unknown()],
            4 when f.Choice("ActionType")?.Number is not (0 or 1 or 5 or 6 or 9 or 13) => [Unknown()],
            _ => [target],
        };
    }

    /// <summary>What the settings of a step mean for the move.</summary>
    public IEnumerable<StepCheck> Checks(SourceStep step)
    {
        var checks = StepChecks.For(step, SoftwareTarget(step.Fields));
        if (step.Kind != "OverlayActionModel") return checks;
        if (Find(step).Count > 1)
            return [new(MoveOutcome.NeedsALook, "This step names several overlay items. Choose which one it should change.", true)];
        if (step.Fields.Id("WheelID") is not null || step.Fields.Id("WidgetID") is not null || OverlayStepPlan.Plays(step.Fields) || OverlayStepPlan.Temporary(step.Fields.Map("OverlayItemV3")))
            return checks.Concat(OverlayPlan(step.Fields).Checks);
        if (step.Fields.Id("PersistentTimerID") is not null && Timer(step.Fields) is null) checks = checks.Append(new(MoveOutcome.NeedsYou, "The timer of this step did not come over.", true));
        if (step.Fields.Id("GoalID") is not null && Goal(step.Fields) is null) checks = checks.Append(new(MoveOutcome.NeedsYou, "Cuebot counts this goal by itself, or it did not come over, so a step cannot add to it.", true));
        return checks;
    }

    /// <summary>The widget whose subathon timer an overlay step changes, or null.</summary>
    public SourceWidget? Timer(SourceFields step) => Widget(step, "PersistentTimerID", p => p.Timer is not null);

    /// <summary>The widget whose goal with points an overlay step changes, or null.</summary>
    public SourceWidget? Goal(SourceFields step) => Widget(step, "GoalID", p => p.Ladder is not null);

    private SourceWidget? Widget(SourceFields step, string field, Func<WidgetPlan, bool> fits) =>
        step.Id(field) is { } id && _widgets.FirstOrDefault(w => w.OwnId == id) is { } widget && fits(WidgetPlan.For(widget)) ? widget : null;

    private IReadOnlyList<ProfileDestinationEntry> Overlay(Mode[] modes, SourceFields f)
    {
        var found = new List<ProfileDestinationEntry>();
        if (f.Map("OverlayItemV3") is { Count: > 0 } item)
        {
            var number = item.Choice("Type")?.Number.ToString(CultureInfo.InvariantCulture);
            found.Add(modes.FirstOrDefault(m => m.Text.EndsWith($"({number})", StringComparison.Ordinal) || m.Text.EndsWith($"(item {number})", StringComparison.Ordinal))?.Entry ?? Unknown());
        }
        else if (f.Map("OverlayItem").Count > 0)
        {
            found.Add(_catalog.Lookup(DestinationArea.Setting, "SettingsV3Model.OverlayWidgets"));   // an item in the old form
        }
        if (f.Id("WidgetID") is not null) found.Add(Named(modes, "widget on/off"));
        if (f.Id("StreamBossID") is not null) found.Add(Named(modes, "stream boss damage/heal"));
        if (f.Id("GoalID") is not null) found.Add(Named(modes, "goal add"));
        if (f.Id("PersistentTimerID") is not null) found.Add(Named(modes, f["PauseUnpausePersistentTimer"]?.Flag is not null ? "timer pause/unpause" : "timer add time"));
        if (f.Id("EndCreditsID") is not null) found.Add(Named(modes, OverlayStepPlan.Plays(f) ? "end credits play" : "end credits add line"));
        if (f.Id("EventListID") is not null) found.Add(Named(modes, "event list add"));
        if (f.Id("WheelID") is not null) found.Add(Named(modes, "wheel spin"));
        if (f.Id("RunWidgetFunctionID") is not null) found.Add(Named(modes, "run widget function"));
        return found.Count > 0 ? found : [Unknown()];
    }

    private ProfileDestinationEntry Named(Mode[] modes, string text) => modes.FirstOrDefault(m => m.Text == text)?.Entry ?? Unknown();

    private ProfileDestinationEntry Numbered(Mode[] modes, SourceChoice? choice) =>
        choice is null ? Unknown() : modes.FirstOrDefault(m => m.Number == choice.Number)?.Entry ?? Unknown();

    private ProfileDestinationEntry Unknown() => _catalog.Lookup(DestinationArea.Action, "");
}
