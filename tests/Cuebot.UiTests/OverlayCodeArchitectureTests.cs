using System.Reflection;
using Cuebot.App;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Server.Overlays;

namespace Cuebot.UiTests;

/// <summary>
/// Proof from the compiled code that nothing new can hand out, change or approve a widget's code without somebody
/// deciding how the approval of imported code applies to it. A new caller fails here until it is listed with that decision.
/// </summary>
public sealed class OverlayCodeArchitectureTests
{
    private static bool TouchesCode(MethodBase called)
    {
        var owner = called.DeclaringType;
        if (owner == typeof(WidgetCodeStore)) return called.Name is "Read" or "Write" or "get_Folder";
        if (owner == typeof(LayerCodeReview)) return called.Name is "Read" or "CodeToRun" or "Approve" or "SaveOwn";
        if (owner == typeof(WidgetLibrary)) return called.Name is "CodeToRun";
        // The two that turn code into something a page runs.
        return owner?.FullName == typeof(OverlayServer).Namespace + ".OverlayWidgetHost" && called.Name is "Document" or "Settings" && owner.Name == "OverlayWidgetHost";
    }

    /// <summary>
    /// Who may, and why that is safe. "Gate": it gets the code from CodeToRun, or asks MayRun first. "Text": the code
    /// never reaches a page that runs it. "Write": it goes past the approval, so reviewed code waits again after it.
    /// </summary>
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        // The check itself.
        ["Cuebot.Core.Overlays.Widgets.LayerCodeReview -> LayerCodeReview.Read"] = "the check",
        ["Cuebot.Core.Overlays.Widgets.LayerCodeReview -> LayerCodeReview.CodeToRun"] = "the check: MayRun",
        ["Cuebot.Core.Overlays.Widgets.LayerCodeReview -> WidgetCodeStore.Read"] = "the check",
        ["Cuebot.Core.Overlays.Widgets.LayerCodeReview -> WidgetCodeStore.Write"] = "the streamer's own save",
        ["Cuebot.Core.Overlays.Widgets.WidgetLibrary -> LayerCodeReview.CodeToRun"] = "gate: passes it on",

        // Code on its way to a page that runs it.
        ["Cuebot.Server.Overlays.OverlayServer -> WidgetLibrary.CodeToRun"] = "gate: overlay page, layer data and widget document",
        ["Cuebot.Server.Overlays.OverlayServer -> OverlayWidgetHost.Settings"] = "gate: only with code from CodeToRun",
        ["Cuebot.Server.Overlays.OverlayServer -> OverlayWidgetHost.Document"] = "gate: only with code from CodeToRun",
        ["Cuebot.Server.Overlays.OverlayEditor -> OverlayWidgetHost.Settings"] = "gate: imported previews use only the approved snapshot",
        ["Cuebot.Server.Overlays.OverlayEditor -> OverlayWidgetHost.Document"] = "gate: imported previews use only the approved snapshot",

        // The editor, the only place that approves.
        ["Cuebot.Server.Overlays.OverlayEditor -> LayerCodeReview.Read"] = "code panes as text and the approved preview snapshot",
        ["Cuebot.Server.Overlays.OverlayEditor -> LayerCodeReview.Approve"] = "the Approve button",
        ["Cuebot.Server.Overlays.OverlayEditor -> LayerCodeReview.SaveOwn"] = "the Save button",

        // Everything else.
        ["Cuebot.Core.Overlays.Widgets.WidgetLibrary -> WidgetCodeStore.Read"] = "text: Duplicate, whose copy needs its own approval",
        ["Cuebot.Core.Overlays.Widgets.WidgetLibrary -> WidgetCodeStore.Write"] = "write: new library items, marked by the caller",
        ["Cuebot.Core.Overlays.Sharing.OverlayPackages -> WidgetCodeStore.Read"] = "text: goes into a file with needsApproval",
        ["Cuebot.Core.Transfer.Profile.Import.OverlayImportStore -> WidgetCodeStore.Read"] = "text: compares and undoes",
        ["Cuebot.Core.Transfer.Profile.Import.OverlayImportStore -> WidgetCodeStore.Write"] = "write: imported code, with its review",
        ["Cuebot.Server.Api.ApiOperations -> WidgetCodeStore.Read"] = "text: the API and MCP, with needsApproval",
        ["Cuebot.Server.Api.ApiOperations -> WidgetCodeStore.Write"] = "write",
        ["Cuebot.Portal.Overlays.PortalOverlays -> WidgetCodeStore.Read"] = "text: only the settings leave it, never the code",
        ["Cuebot.Portal.Overlays.WidgetArea -> WidgetCodeStore.Read"] = "text: only the settings",
        ["Cuebot.Portal.Overlays.WidgetArea -> WidgetCodeStore.Write"] = "write",
        ["Cuebot.Portal.Overlays.OverlayArea -> WidgetCodeStore.Write"] = "write: Cuebot's own widgets",
    };

    private static IEnumerable<Assembly> Ours()
    {
        var seen = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        var queue = new Queue<Assembly>([typeof(AppHost).Assembly]);
        while (queue.TryDequeue(out var assembly))
        {
            if (!seen.TryAdd(assembly.GetName().Name!, assembly)) continue;
            foreach (var reference in assembly.GetReferencedAssemblies().Where(n => n.Name!.StartsWith("Cuebot", StringComparison.Ordinal)))
                queue.Enqueue(Assembly.Load(reference));
        }
        return seen.Values;
    }

    [Fact]
    public void Every_caller_that_reads_writes_serves_or_approves_widget_code_is_accounted_for()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var assembly in Ours())
        foreach (var type in assembly.GetTypes().Where(t => !t.IsNested))
        foreach (var method in IlScan.Methods(type))
        foreach (var (_, member) in IlScan.References(method))
            if (member is MethodBase called && TouchesCode(called) && !(called.DeclaringType == type && called.DeclaringType == typeof(WidgetCodeStore)))
                found.Add($"{type.FullName} -> {called.DeclaringType!.Name}.{called.Name}");

        var added = found.Except(Allowed.Keys, StringComparer.Ordinal).ToArray();
        var gone = Allowed.Keys.Except(found, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        Assert.True(added.Length == 0 && gone.Length == 0,
            "Callers to account for (say how the approval of imported code applies, and test it):\n" + string.Join('\n', added)
            + "\nListed but gone:\n" + string.Join('\n', gone));
    }
}
