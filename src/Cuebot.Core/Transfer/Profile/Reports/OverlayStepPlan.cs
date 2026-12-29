using System.Globalization;
using Cuebot.Core.Media;
using Cuebot.Core.Overlays;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>The report and the translator use the same placement, media and animation decisions.</summary>
internal sealed class OverlayStepPlan
{
    private readonly List<(string Key, string Value)> _settings = [];
    private readonly HashSet<string> _generated = [];
    public List<StepCheck> Checks { get; } = [];
    public SourceWidget? Widget { get; private set; }
    public Guid Page { get; private set; }

    private void Block(string reason) => Checks.Add(new(MoveOutcome.StaysOff, reason, true));
    private void Note(string reason) => Checks.Add(new(MoveOutcome.Differs, reason, false));
    public const string PickFile = "Choose the picture, video or sound again on this computer.";

    public static bool Temporary(SourceFields item) => item.Choice("Type")?.Number is 0 or 1 or 2 or 3 or 7;

    /// <summary>A step that starts the end credits. One that adds a line to them names a section too.</summary>
    public static bool Plays(SourceFields step) => step.Id("EndCreditsID") is not null && step.Id("EndCreditsSectionID") is null;

    public static OverlayStepPlan For(SourceFields step, IReadOnlyList<SourceWidget> widgets, IReadOnlyList<SourceOverlayPage> pages)
    {
        var plan = new OverlayStepPlan();
        if (step.Id("WheelID") is { } wheel)
        {
            var found = widgets.Where(w => w.Id.Section == SourceSection.Widgets && w.OwnId == wheel).Take(2).ToArray();
            if (found.Length != 1 || WidgetPlan.For(found[0]).PrizeWheel is null)
                plan.Block("This spin has no single matching wheel. Choose a wheel in Cuebot.");
            else
            {
                plan.Widget = found[0];
                plan.Page = found[0].PageId ?? Guid.Empty;
            }
        }
        else if (Plays(step))
        {
            var found = widgets.Where(w => w.Id.Section == SourceSection.Widgets && w.OwnId == step.Id("EndCreditsID")).Take(2).ToArray();
            if (found.Length != 1 || WidgetPlan.For(found[0]).Target != "credits")
                plan.Block("This step has no single matching credits roll. Choose one in Cuebot.");
            else
            {
                plan.Widget = found[0];
                plan.Page = found[0].PageId ?? Guid.Empty;
            }
        }
        else if (step.Id("WidgetID") is { } id)
        {
            var found = widgets.Where(w => w.Id.Section == SourceSection.Widgets && w.OwnId == id).Take(2).ToList();
            if (found.Count != 1 || WidgetPlan.For(found[0]).Target == "")
                plan.Block("This widget has no single matching layer.");
            else if (step["ShowWidget"]?.Flag is not { } show) plan.Block("The step does not say whether to show or hide the widget.");
            else
            {
                plan.Widget = found[0];
                plan.Page = found[0].PageId ?? Guid.Empty;
                plan._settings.Add(("mode", show ? "Show" : "Hide"));
            }
        }
        else if (step.Map("OverlayItemV3") is { } item && Temporary(item))
        {
            plan.Page = item.PageId("OverlayEndpointID") ?? Guid.Empty;
            if (item.Text("OverlayEndpointID") is { Length: > 0 } && item.PageId("OverlayEndpointID") is null ||
                plan.Page != Guid.Empty && !pages.Any(p => p.OwnId == plan.Page) && !widgets.Any(w => w.PageId == plan.Page))
                plan.Block("The overlay page for this step is missing.");
            plan.Once(step, item);
        }
        if (pages.Count(p => p.OwnId == plan.Page) > 1) plan.Block("More than one overlay page has this ID.");
        return plan;
    }

    public IReadOnlyList<(string Key, string Value)> Settings(SourceStepContext context)
    {
        if (Page == Guid.Empty) context.Builder.UsesDefaultOverlay = true;
        var page = OverlayImport.PageSource(context.Builder.Source, Page);
        var id = context.Builder.IdOf(page, OverlayImport.PageRole);
        if (context.Builder.Options.Leave.Contains(page) || Widget is not null && context.Builder.Options.Leave.Contains(Widget.Id))
            context.Item.KeepOff("You left out the overlay or widget this step uses.");
        if (Widget?.Type?.Number == 17 && _settings.Count == 0)
            return [("wheel", context.Builder.IdOf(Widget.Id, OverlayImport.WidgetRole).ToString("D"))];
        var role = Widget is not null && WidgetPlan.For(Widget).Target == WidgetPlan.Code ? OverlayImport.CodeRole : OverlayImport.WidgetRole;
        var target = Widget is null ? ("overlay", id.ToString("D")) :
            ("layer", OverlayLive.Target(id, context.Builder.IdOf(Widget.Id, role), OverlayImport.LayerName(Widget)));
        return [target, .. _settings.Select(p => (p.Key, p.Key is "text" or "youtube" or "start" or "seconds" or "x" or "y" &&
            !_generated.Contains(p.Key) ? context.Text(p.Value) : p.Value))];
    }

    private void Once(SourceFields step, SourceFields item)
    {
        var kind = item.Choice("Type")!.Name;
        if (kind is not ("Text" or "Image" or "Video" or "Sound" or "YouTube") || item.Kind != $"Overlay{kind}V3Model")
        {
            Block("The overlay item type is missing or does not match its settings.");
            return;
        }
        if (new[] { "HTML", "CSS", "Javascript" }.Any(k => item.Text(k) is { Length: > 0 }))
            Note("Temporary items use Cuebot's player. Their page code stays behind.");
        _settings.Add(("kind", kind));
        var duration = StepChecks.Words(step, "Duration").Trim();
        if (duration.Length == 0) duration = "0";
        if (!Valid(duration, 0, 600) || StepTexts.TryNumber(duration, out var seconds) && seconds < .01m && (seconds != 0 || kind is "Text" or "Image"))
            Block("Choose a time up to 600 seconds. Only video and sound can use their own length.");
        _settings.Add(("seconds", duration));
        if (kind == "Text")
        {
            var text = item.Text("Text") ?? "";
            if (text.Length > 4096) Block("This text is longer than 4,096 characters.");
            _settings.Add(("text", text));
            var color = item.Text("FontColor")?.Trim();
            if (color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit)) _settings.Add(("color", color));
            else if (!string.IsNullOrEmpty(color)) Note("Use a six-digit text colour. This text starts in white.");
            if (item.Number("FontSize") is >= 1 and <= 500) _settings.Add(("fontSize", StepChecks.Words(item, "FontSize")));
            else if (item.Number("FontSize") != 0) Note("This text starts at 48 pixels because its size was outside the range.");
            Note("Temporary text uses Cuebot's bold, centred type. The font, other styles and shadow can look different.");
        }
        else if (kind == "YouTube")
        {
            var video = item.Text("VideoID") ?? "";
            if (video.Length > 2048 || !WidgetPlan.HasTextCodes(video) && MediaRequests.VideoId(video) is null)
                Block("The YouTube video needs a valid link or ID.");
            _settings.Add(("youtube", video));
        }
        else
        {
            var link = Remote(item);
            if (link is null) Checks.Add(new(MoveOutcome.NeedsYou, PickFile, false, MoveTaskKind.PickFile));
            _settings.Add(("media", link ?? ""));
        }
        if (kind is "Video" or "Sound" or "YouTube")
        {
            var max = kind == "YouTube" ? 100 : 1;
            if (!StepTexts.TryNumber(StepChecks.Words(item, "Volume"), out var volume) || volume < 0 || volume > max)
                Block("Check the volume of this overlay item.");
            else _settings.Add(("volume", StepTexts.Text(max == 1 ? volume * 100 : volume)));
            var start = StepChecks.Words(item, "StartTime");
            if (start.Length > 0)
            {
                if (!Valid(start, 0, 86400)) Block("Choose a start time in seconds.");
                _settings.Add(("start", start));
            }
            if (item.Flag("Loop"))
            {
                if (StepTexts.TryNumber(duration, out var limit) && limit == 0) Block("Choose a time limit for a repeating video.");
                _settings.Add(("loop", "true"));
            }
        }
        if (kind != "Sound") Position(item, kind == "YouTube");
        Animation(step.Map("EntranceAnimation"), "enter", OverlayLayerTypes.EnterAnimations);
        Animation(step.Map("ExitAnimation"), "exit", OverlayLayerTypes.ExitAnimations);
        if (step.List("CustomAnimations").Count > 0) Note("Extra animations during the item stay behind.");
    }

    private static string? Remote(SourceFields item)
    {
        var file = item.Text("FilePath")?.Trim();
        return file is { Length: > 0 and <= 2048 } && !file.Contains('|') && !WidgetPlan.HasTextCodes(file) &&
            OverlayInputs.WebLink(file) is { } link ? link : null;
    }

    private static bool Valid(string value, decimal min, decimal max) =>
        StepTexts.TryNumber(value, out var n) ? n >= min && n <= max : WidgetPlan.HasTextCodes(value);

    private void Position(SourceFields item, bool youtube)
    {
        var type = item.Choice("PositionType")?.Number ?? 0;
        if (item["PositionType"] is { Choice: null } || new[] { "XPosition", "YPosition", "Width", "Height", "XMaximum", "YMaximum" }
            .Any(key => item[key] is { Integer: null, Kind: not SourceValueKind.None }))
            Block("Use whole numbers for the overlay position and size.");
        if (type is < 0 or > 3) Block("Choose a known overlay position.");
        _settings.Add(("position", type < 2 ? "Percent" : "Pixels"));
        foreach (var axis in new[] { "X", "Y" })
        {
            var low = Value(axis + "Position");
            if (type == 3)
            {
                var high = Value(axis + "Maximum");
                if (!int.TryParse(low, CultureInfo.InvariantCulture, out var a) || !int.TryParse(high, CultureInfo.InvariantCulture, out var b)
                    || a < -16000 || b > 16000 || a > b) Block("Set fixed, ordered limits for the random overlay position.");
                else if (a != b)
                {
                    low = FormattableString.Invariant($"$math(rUnid({a},{b - 1}))$");
                    _generated.Add(axis.ToLowerInvariant());
                }
            }
            else if (!Valid(low, type < 2 ? 0 : -16000, type < 2 ? 100 : 16000)) Block("This overlay position is outside the canvas limits.");
            _settings.Add((axis.ToLowerInvariant(), low));
        }
        foreach (var field in new[] { "Width", "Height" })
        {
            var size = item.Integer(field);
            if (size < 0 || size > OverlayStore.MaxSize || youtube && size == 0) Block("Check the size. YouTube needs both width and height.");
            _settings.Add((field.ToLowerInvariant(), size.ToString(CultureInfo.InvariantCulture)));
        }

        string Value(string field) => type != 0 && item.Text(field + "Expression") is { Length: > 0 } text
            ? text : item.Integer(field).ToString(CultureInfo.InvariantCulture);
    }

    private void Animation(SourceFields fields, string key, IReadOnlyList<string> choices)
    {
        var name = fields.Choice("AnimateCSSAnimation")?.Name;
        if (fields.Integer("AnimateCSSAnimation") == 0 && fields.Integer("WoahCSSAnimation") == 0) return;
        if (fields.Number("StartTime") != 0) Note("Entrance and exit run at the edges of the item. Animation time offsets stay behind.");
        if (fields.Integer("WoahCSSAnimation") == 0 && choices.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } choice && choice != "none")
            _settings.Add((key, choice));
        else Note($"The {(key == "enter" ? "entrance" : "exit")} animation is unavailable. Choose a new one.");
    }
}
