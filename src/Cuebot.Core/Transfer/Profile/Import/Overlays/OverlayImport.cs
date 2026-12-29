using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Subathon;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Overlay pages become overlays, and the widgets on them layers. A widget without an equal in Cuebot says why it stays
/// behind. The streamer's own code is kept as a hidden layer that does not run until they approve it.
/// </summary>
internal sealed class OverlayImport(OverlayStore overlays, SubathonService subathon) : IProfileImportPart
{
    internal const string PageRole = "overlay", WidgetRole = "layer", CodeRole = "code", TimerRole = "subathon";

    public int Order => 40;

    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<IProfileImportPart>(sp => new OverlayImport(sp.GetRequiredService<OverlayStore>(), sp.GetRequiredService<SubathonService>()));
        // Timers and goals first: the widgets show them.
        services.AddSingleton<IImportStore>(sp => new SubathonImportStore(sp.GetRequiredService<SubathonService>));
        services.AddSingleton<IImportStore>(sp => new OverlayImportStore(sp.GetRequiredService<OverlayStore>, sp.GetRequiredService<ElementStore>,
            sp.GetRequiredService<WidgetCodeStore>, sp.GetRequiredService<WidgetLibrary>));
    }

    /// <summary>What the steps of actions call an imported timer or goal: its id, which stays the same when it gets another name.</summary>
    public static string TimerId(ProfileImportBuilder builder, SourceWidget widget) => builder.IdOf(widget.Id, TimerRole).ToString("N");

    internal static SourceId PageSource(SourceProfile source, Guid id) =>
        source.OverlayPages.FirstOrDefault(p => p.OwnId == id)?.Id ?? SourceId.Of(SourceSection.OverlayPages, id);

    internal static string LayerName(SourceWidget widget) => MoveTexts.Line(widget.Name) is { Length: > 0 } line ? line : "Widget";

    public void Plan(ProfileImportBuilder builder)
    {
        var pages = new Dictionary<Guid, (Guid Overlay, string? Problem)>();
        foreach (var page in builder.Source.OverlayPages) pages.TryAdd(page.OwnId, Page(builder, page.Id, page.Name, page.Fields));
        // A profile can use the default page for temporary items without any saved widgets.
        if (builder.UsesDefaultOverlay && !pages.ContainsKey(Guid.Empty))
            pages[Guid.Empty] = Page(builder, PageSource(builder.Source, Guid.Empty), "", SourceFields.Empty);
        var timerNames = subathon.Timers().ToDictionary(t => t.Id, t => t.Name);
        var goalNames = subathon.Goals().ToDictionary(g => g.Id, g => g.Name);
        // Lower layers first, as the overlay draws them.
        foreach (var widget in builder.Source.Widgets.Where(w => w.Id.Section == SourceSection.Widgets).OrderBy(w => w.Fields.Map("Item").Number("Layer")))
        {
            using var reads = builder.Reads.Follow(widget.Id);
            var plan = WidgetPlan.For(widget);
            var item = builder.Item(widget.Id);
            if (plan.Target.Length == 0)
            {
                item.Skip(plan.Problem ?? Reason(widget));
                continue;
            }
            if (!builder.IsFirst(widget.Id, WidgetRole))
            {
                item.Skip("Another widget has the same ID.");
                continue;
            }
            var pageId = widget.PageId ?? Guid.Empty;
            if (!pages.TryGetValue(pageId, out var page))
                pages[pageId] = page = Page(builder, SourceId.Of(SourceSection.OverlayPages, pageId), "", SourceFields.Empty);
            if (page.Problem is { } problem) item.LeaveOut(problem);
            else Widget(builder, widget, plan, item, page.Overlay, timerNames, goalNames);
        }
        foreach (var widget in builder.Source.Widgets.Where(w => w.Id.Section == SourceSection.OldWidgets)) builder.Item(widget.Id).Skip("It is a widget of an old kind that the other bot no longer uses. Make it again in Cuebot.");
    }

    private (Guid Overlay, string? Problem) Page(ProfileImportBuilder builder, SourceId id, string name, SourceFields fields)
    {
        using var reads = builder.Reads.Follow(id);
        var item = builder.Item(id, "Overlay", MoveGroup.Overlays, "Overlay page");
        var overlay = builder.IdOf(id, PageRole);
        name = MoveTexts.Line(name) is { Length: > 0 } line ? line : "Overlay";
        foreach (var note in WidgetPlan.PageNotes(fields)) item.Note(note);
        item.Put(OverlayImportStore.Id, PageRole, new ImportedOverlay(name, WidgetPlace.CanvasWidth, WidgetPlace.CanvasHeight), key: OverlayImportStore.PageKey(overlay));
        if (WidgetPlan.HasPageCode(fields))
        {
            var code = builder.IdOf(id, CodeRole);
            var title = name + " (your code)";
            var panes = Panes(fields, fields.Text("Head"), []);
            var element = OverlayImportStore.CodeId(code, panes);
            var layer = new OverlayLayer { Id = code, Name = title, Type = OverlayLayerTypes.Custom, ElementId = element, Visible = false, CodeNeedsApproval = true, Width = WidgetPlace.CanvasWidth, Height = WidgetPlace.CanvasHeight };
            item.Put(OverlayImportStore.Id, CodeRole, new ImportedLayer(overlay, layer, Element(element, title, needsApproval: true), panes), key: OverlayImportStore.LayerKey(code));
        }
        if (builder.Options.Leave.Contains(id)) return (overlay, "You left out its overlay.");
        var gone = builder.IsKnown(id, PageRole) && overlays.Get(overlay) is null && !builder.Options.TakeBackupVersion.Contains(id);
        return (overlay, gone ? "You deleted its overlay in Cuebot." : null);
    }

    private void Widget(ProfileImportBuilder builder, SourceWidget widget, WidgetPlan plan, ProfileImportDraft item, Guid overlay,
        Dictionary<string, string> timerNames, Dictionary<string, string> goalNames)
    {
        var name = LayerName(widget);
        var wheel = plan.BindWheel(builder.Source, c => builder.Options.Leave.Contains(c.Id) ? null : builder.IdOf(c.Id, CommandImport.ActionRole));
        var place = WidgetPlace.For(widget.Fields.Map("Item"), plan.Target);
        foreach (var (outcome, text) in plan.Notes)
            if (outcome == MoveOutcome.NeedsYou) item.KeepOff(text);
            else item.Note(text);
        if (place.Note is { } note) item.Note(note);

        if (plan.Timer is not null || plan.Ladder is not null)
        {
            var id = TimerId(builder, widget);
            if (plan.Timer is { } timer)
            {
                (timer.Id, timer.Name) = (id, Free(timerNames, id, name));
                plan.Settings["timer"] = timer.Name;
            }
            if (plan.Ladder is { } ladder)
            {
                (ladder.Id, ladder.Name) = (id, Free(goalNames, id, name));
                plan.Settings["goal"] = ladder.Name;
            }
            item.Put(SubathonImportStore.Id, TimerRole, new ImportedSubathon(plan.Timer, plan.Ladder), key: id);
        }

        if (plan.Target != WidgetPlan.Code)
        {
            var on = widget.Enabled && item.KeptOff.Count == 0;
            Put(WidgetRole, name, on, OverlayLayerTypes.Static.Contains(plan.Target) ? null : BuiltIn(plan.Target, plan.Settings), widget.Enabled);
        }
        if (plan.HasOwnCode) Put(CodeRole, plan.Target == WidgetPlan.Code ? name : name + " (your code)", false, Panes(widget.Fields.Map("Item"), null, plan.OwnValues()), plan.Target == WidgetPlan.Code && widget.Enabled);

        void Put(string role, string title, bool visible, WidgetCode? made, bool wasOn)
        {
            var id = builder.IdOf(widget.Id, role);
            var whole = role == CodeRole;
            var element = whole ? OverlayImportStore.CodeId(id, made!) : id;
            var layer = new OverlayLayer
            {
                Id = id, Name = title, Type = made is null ? plan.Target : OverlayLayerTypes.Custom, ElementId = made is null ? null : element, Visible = visible, CodeNeedsApproval = whole,
                X = whole ? 0 : place.X, Y = whole ? 0 : place.Y, Width = whole ? WidgetPlace.CanvasWidth : place.Width, Height = whole ? WidgetPlace.CanvasHeight : place.Height,
                Settings = made is null ? plan.Settings : null,
            };
            var library = made is null ? null : Element(element, title, whole || plan.Target == "chatbox" ? null : plan.Target, needsApproval: whole);
            if (!whole && wheel is not null) library!.Settings["wheel"] = wheel.Settings();
            item.Put(OverlayImportStore.Id, role, new ImportedLayer(overlay, layer, library, made), key: OverlayImportStore.LayerKey(id), wasOn: wasOn);
        }
    }

    private static WidgetCode BuiltIn(string kind, JsonObject settings) =>
        (kind == "chatbox" ? BuiltInWidgets.ChatBox() : BuiltInWidgets.For(kind)!) with { Data = settings.ToJsonString() };

    private static OverlayElement Element(Guid id, string name, string? builtIn = null, bool needsApproval = false) => new()
    {
        Id = id, Name = name, Type = OverlayLayerTypes.Custom, Settings = builtIn is null ? [] : new JsonObject { ["builtIn"] = builtIn }, Created = default, Modified = default,
        Review = needsApproval ? new CodeReview() : null,
    };

    /// <summary>Code of the streamer, already without logins and keys.</summary>
    private static WidgetCode Panes(SourceFields from, string? head, JsonObject values) => new(
        string.Join('\n', new[] { head, from.Text("HTML") }.Where(p => !string.IsNullOrWhiteSpace(p))), from.Text("CSS") ?? "", from.Text("Javascript") ?? "", "{}", values.ToJsonString());

    /// <summary>A name that no other timer has: steps find timers by name too.</summary>
    private static string Free(Dictionary<string, string> names, string id, string wanted)
    {
        if (names.TryGetValue(id, out var own) && own.StartsWith(wanted, StringComparison.Ordinal)) return own;
        names.Remove(id);
        return names[id] = BundleImporter.UniqueName(wanted, names.Values.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private static string Reason(SourceWidget widget)
    {
        var catalog = Destinations.ProfileDestinationCatalog.Default;
        return widget.IsKnown && widget.Type is { Number: >= 0 and <= int.MaxValue } type && catalog.LookupOverlayWidget((int)type.Number) is { IsKnown: true } entry
            ? catalog.FormatReason(entry) : "Cuebot does not know this kind of widget.";
    }
}
