using System.Reflection;
using Cuebot.App;
using Cuebot.Core.Actions;
using Cuebot.Scripting;

namespace Cuebot.UiTests;

/// <summary>
/// Proof from the compiled code that nothing new can start an action or run a step without somebody deciding how the lock
/// of an imported action applies to it. A new caller fails here until it is listed with that decision.
/// </summary>
public sealed class ActionLockArchitectureTests
{
    /// <summary>The members that start an action, run a step, or run code an action holds.</summary>
    private static readonly string[] EngineRuns =
    [
        "Dispatch", "RunAsync", "RunByNameAsync", "TestTriggerAsync", "RequeueAsync", "RequeueAsAsync", "RunNestedAsync",
        "RunSingleStepAsync", "RunStepsAsync", "RunTogetherAsync", "RunChainAsync", "RunRandomAsync", "RunConcurrentlyAsync", "RunLanesAsync",
    ];

    private static bool StartsSomething(MethodBase called)
    {
        var owner = called.DeclaringType;
        if (owner is null) return false;
        if (owner == typeof(ActionEngine)) return EngineRuns.Contains(called.Name);
        if (called.Name == "ExecuteAsync" && typeof(ISubActionHandler).IsAssignableFrom(owner)) return true;
        if (called.Name == "Precompile" && owner.Assembly == typeof(CSharpPrecompiler).Assembly) return true;
        return owner.Name == "InlineCodeFinder" && called.Name == "Find";
    }

    /// <summary>
    /// Who may, and why that is safe. "Gate": the call itself refuses a locked action (ActionEngine.RunAsync,
    /// RunNestedAsync, Dispatch), or the caller asks first. "Inside": it only continues a run that already passed the gate.
    /// </summary>
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        // The engine itself. Every start goes through RunAsync, RunNestedAsync or Dispatch, which refuse a locked action.
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.Dispatch"] = "gate: event triggers skip blocked actions",
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.RunAsync"] = "gate: refuses at depth 0",
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.RequeueAsync"] = "gate: ends in RunAsync",
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.RunChainAsync"] = "inside",
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.RunConcurrentlyAsync"] = "inside",
        ["Cuebot.Core.Actions.ActionEngine -> ActionEngine.RunRandomAsync"] = "inside",
        ["Cuebot.Core.Actions.ActionEngine -> ISubActionHandler.ExecuteAsync"] = "inside: the engine running the steps",
        ["Cuebot.Core.Actions.FlowStep -> ActionEngine.RunChainAsync"] = "inside: a branch of the running action",
        ["Cuebot.Core.Actions.FlowStep -> ActionEngine.RunConcurrentlyAsync"] = "inside",
        ["Cuebot.Core.Actions.FlowStep -> ActionEngine.RunLanesAsync"] = "inside",
        ["Cuebot.Core.Actions.FlowStep -> ActionEngine.RunRandomAsync"] = "inside",

        // Starts from outside a run.
        ["Cuebot.App.ViewModels.Actions.ActionsViewModel -> ActionEngine.RunAsync"] = "gate, asked first to show why",
        ["Cuebot.App.ViewModels.Actions.ActionsViewModel -> ActionEngine.TestTriggerAsync"] = "gate, asked first",
        ["Cuebot.App.ViewModels.ChatViewModel -> ActionEngine.RunByNameAsync"] = "gate: /action and quick actions say it did not complete",
        ["Cuebot.App.ViewModels.History.RerunPromptViewModel -> ActionEngine.RequeueAsAsync"] = "gate, asked first",
        ["Cuebot.App.ViewModels.History.RerunPromptViewModel -> ActionEngine.RequeueAsync"] = "gate, asked first",
        ["Cuebot.App.ViewModels.Home.PinnedActionsViewModel -> ActionEngine.RunAsync"] = "gate, the button shows why",
        ["Cuebot.Core.Actions.TimerService -> ActionEngine.RunAsync"] = "gate: a timer group member takes its turn, nothing runs",
        ["Cuebot.Core.Chat.AutoModeration.AutoModService -> ActionEngine.RunAsync"] = "gate, asked first to write it in the log",
        ["Cuebot.Core.ChatGames.RoundCoordinator -> ActionEngine.RunAsync"] = "gate, checks readiness before running a result action",
        ["Cuebot.Core.Decks.DeckService -> ActionEngine.RunAsync"] = "gate, asked before the button toggles",
        ["Cuebot.Core.Desktop.DesktopFeatures -> ActionEngine.RunByNameAsync"] = "gate: global hotkeys",
        ["Cuebot.Core.Overlays.Wheels.WheelService -> ActionEngine.RunAsync"] = "gate, checks the prize action at the start and again at landing",
        ["Cuebot.Core.Profiles.ProfileSwitcher -> ActionEngine.Dispatch"] = "gate",
        ["Cuebot.Portal.PortalApi -> ActionEngine.RunAsync"] = "gate, asked first to refuse the mod",
        ["Cuebot.Server.Api.ApiOperations -> ActionEngine.RunAsync"] = "gate, asked first to answer 409",
        ["Cuebot.Server.Api.ApiOperations -> ActionEngine.TestTriggerAsync"] = "gate, asked first",
        ["Cuebot.Server.StreamerBot.StreamerBotRequests -> ActionEngine.RunAsync"] = "gate, asked first (DoAction over HTTP, WebSocket, UDP)",
        ["Cuebot.VoiceControl.Wake.VoiceFunctions -> ActionEngine.RunAsync"] = "gate, asked first to say it",

        // Script code of a run that already started: whole actions are asked again, single steps are the script's own.
        ["Cuebot.Core.BuiltIn.RunActionSubAction -> ActionEngine.RunNestedAsync"] = "gate: throws for a locked target",
        ["Cuebot.Core.BuiltIn.CoreScriptFunctions -> ActionEngine.RunNestedAsync"] = "gate: actions.run",
        ["Cuebot.Core.BuiltIn.CoreScriptFunctions -> ActionEngine.RunSingleStepAsync"] = "inside: steps.run, part of the approved script",
        ["Cuebot.Core.BuiltIn.CoreScriptFunctions -> ActionEngine.RunStepsAsync"] = "inside: steps.runList",
        ["Cuebot.Scripting.CuebotHelpers -> ActionEngine.RunTogetherAsync"] = "inside",
        ["Cuebot.Scripting.Compat.CphProxy -> ActionEngine.RunAsync"] = "gate, asked first: CPH.RunAction answers false",
        ["Cuebot.Scripting.Compat.CphProxy -> ISubActionHandler.ExecuteAsync"] = "inside: CPH's sound calls",

        // Fixed built-in steps with the caller's own settings; no action is involved.
        ["Cuebot.VoiceControl.Wake.VoiceFunctions -> ISubActionHandler.ExecuteAsync"] = "no action: spoken commands for built-in steps",

        // An action's code, reached without starting the action.
        ["Cuebot.Scripting.CSharpPrecompiler -> CSharpScriptEngine.Precompile"] = "gate: locked actions are left out",
        ["Cuebot.Scripting.CSharpScriptEngine -> CphInlineHost.Precompile"] = "inside Precompile, whose only caller is the precompiler",
        ["Cuebot.Scripting.CSharpScriptEngine -> InlineCodeFinder.Find"] = "gate: code of locked actions is not found",
        ["Cuebot.Scripting.Compat.CphProxy -> InlineCodeFinder.Find"] = "gate: code of locked actions is not found",
        ["Cuebot.Scripting.Compat.InlineCodeFinder -> InlineCodeFinder.Find"] = "gate: the finder's own overload",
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
    public void Every_caller_that_can_start_an_action_or_run_a_step_is_accounted_for()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var assembly in Ours())
        foreach (var type in assembly.GetTypes().Where(t => !t.IsNested))
        foreach (var method in IlScan.Methods(type))
        foreach (var (_, member) in IlScan.References(method))
            if (member is MethodBase called && StartsSomething(called))
                found.Add($"{type.FullName} -> {called.DeclaringType!.Name}.{called.Name}");

        var added = found.Except(Allowed.Keys, StringComparer.Ordinal).ToArray();
        var gone = Allowed.Keys.Except(found, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        Assert.True(added.Length == 0 && gone.Length == 0,
            "Callers to account for (say how the action lock applies, and test it):\n" + string.Join('\n', added)
            + "\nListed but gone:\n" + string.Join('\n', gone));
    }
}
