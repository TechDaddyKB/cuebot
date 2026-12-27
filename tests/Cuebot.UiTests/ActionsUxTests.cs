using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Graph;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.History;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Events;

namespace Cuebot.UiTests;

/// <summary>
/// Actions editor copy/paste/duplicate and undo/redo, the History page (action history + trigger viewer) and the
/// grouped sidebar, against the real composition root. Screenshots go to tests/Cuebot.UiTests/screenshots.
/// </summary>
public sealed class ActionsUxTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-ux-").FullName;
    private readonly AppHost _host;

    public ActionsUxTests()
    {
        _host = AppHost.Create(new AppPaths(_dataDir));
        Directory.CreateDirectory(ScreenshotDir);
    }

    private ProfileService Profile => _host.Get<ProfileService>();
    private ActionEngine Engine => _host.Get<ActionEngine>();

    private (Window Window, MainWindowViewModel ViewModel) Open()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static T Page<T>(MainWindowViewModel vm) where T : PageViewModel => vm.Pages.OfType<T>().Single();

    /// <summary>R2 of the review follow-up: "Run current action" warns about edits and never picks an action by name.</summary>
    [AvaloniaFact]
    public async Task Running_a_past_run_again_asks_when_its_action_changed_or_was_deleted()
    {
        var action = new ActionDefinition { Name = "Alert", SubActions = [Step("core.setArgument", ("name", "v"), ("value", "1"))] };
        var other = new ActionDefinition { Name = "Other", SubActions = [Step("core.setArgument", ("name", "v"), ("value", "other"))] };
        Profile.Profile.Actions.AddRange([action, other]);
        Profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var history = Page<HistoryViewModel>(vm);
        var queues = Page<QueuesViewModel>(vm);
        Assert.True(await Engine.RunAsync(Profile.Snapshot.FindAction("Alert")!, new Dictionary<string, object?> { ["user"] = "Dana" }));
        await Until(() => history.Runs.Count == 1 && queues.History.Count == 1);

        foreach (var (page, rerun, command, title) in new (PageViewModel, RerunPromptViewModel, System.Windows.Input.ICommand, string)[]
                 {
                     (history, history.Rerun, history.RunAgainCommand, "history"), (queues, queues.Rerun, queues.RequeueCommand, "queues"),
                 })
        {
            vm.SelectedPage = page;
            Pump();
            if (page == queues) window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "RunTabs").SelectedIndex = 1;
            Pump();
            history.SelectedRun = history.Runs.Last();
            queues.SelectedHistory = queues.History.Last();
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == "Run current action with these variables");

            // Edited since: asks, and Cancel runs nothing.
            var runs = Engine.History.Entries.Count;
            Profile.Profile.Actions.Single(a => a.Id == action.Id).SubActions[0].Parameters["value"] = title;
            Profile.NotifyChanged();
            command.Execute(null);
            Pump();
            Assert.True(rerun.IsOpen);
            Assert.Contains("This action changed since that run", rerun.Message);
            Save(window, $"{title}-rerun-changed");
            rerun.CancelCommand.Execute(null);
            Assert.False(rerun.IsOpen);

            // Edited again while the question is open: asks again instead of running what was not shown.
            command.Execute(null);
            Profile.Profile.Actions.Single(a => a.Id == action.Id).SubActions[0].Parameters["value"] = title + "2";
            Profile.NotifyChanged();
            await rerun.ConfirmCommand.ExecuteAsync(null);
            Assert.True(rerun.IsOpen);
            Assert.Equal(runs, Engine.History.Entries.Count);
            await rerun.ConfirmCommand.ExecuteAsync(null);
            Assert.False(rerun.IsOpen);
            Assert.Equal(runs + 1, Engine.History.Entries.Count);
            Assert.Equal(title + "2", Engine.History.Entries[0].ArgsAfterRun!["v"]);
            Assert.Equal("Dana", Engine.History.Entries[0].ArgsWhenQueued["user"]);
            await Until(() => history.Runs.Count == runs + 1 && queues.History.Count == runs + 1);
        }

        // Deleted, and another action has its name now: nothing runs until one is picked.
        Profile.Profile.Actions.RemoveAll(a => a.Id == action.Id);
        Profile.Profile.Actions.Single(a => a.Id == other.Id).Name = "Alert";
        Profile.NotifyChanged();
        var before = Engine.History.Entries.Count;
        history.SelectedRun = history.Runs.Last();
        vm.SelectedPage = history;
        history.RunAgainCommand.Execute(null);
        Pump();
        Assert.True(history.Rerun.IsPicking);
        Assert.Null(history.Rerun.Choice);
        Assert.False(history.Rerun.ConfirmCommand.CanExecute(null));
        Assert.Contains("was deleted", history.Rerun.Message);
        Save(window, "history-rerun-deleted");
        Assert.Equal(before, Engine.History.Entries.Count);
        history.Rerun.Choice = history.Rerun.Choices.Single(c => c.Id == other.Id);
        Assert.True(history.Rerun.ConfirmCommand.CanExecute(null));
        await history.Rerun.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(other.Id, Engine.History.Entries[0].ActionId);
        Assert.Equal("Dana", Engine.History.Entries[0].ArgsWhenQueued["user"]);

        // Selecting another run drops a question about the first.
        await Until(() => history.Runs.Count == before + 1);
        history.SelectedRun = history.Runs.Last();
        history.RunAgainCommand.Execute(null);
        Assert.True(history.Rerun.IsOpen);
        history.SelectedRun = history.Runs[0];
        Assert.False(history.Rerun.IsOpen);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    /// <summary>R5 of the review follow-up: the dialog says that a test is real.</summary>
    [AvaloniaFact]
    public void The_test_dialog_says_that_it_runs_for_real()
    {
        Profile.Profile.Actions.Add(new ActionDefinition { Name = "Alert" });
        Profile.NotifyChanged();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Alert");
        actions.TestTriggerCommand.Execute(null);
        Pump();
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TestRunButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("Run for real with test values", button.Content);
        var note = window.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "TestRunsForReal");
        Assert.True(note.IsEffectivelyVisible);
        Assert.Equal("Run for real with test values really runs the action: chat messages are sent, OBS changes and every other effect happens.", note.Text);
        Save(window, "actions-test-for-real");
        window.Close();
    }

    /// <summary>
    /// Issue #5: actions the assistant (MCP/API) created were saved but never appeared on the Actions page until a
    /// restart, because the page only re-read the actions it already had. Same for timers.
    /// </summary>
    [AvaloniaFact]
    public async Task Actions_and_timers_changed_outside_the_page_show_up_at_once()
    {
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        var timers = Page<TimersViewModel>(vm);
        vm.SelectedPage = actions;   // the page on screen, so its bindings are live when the selected action goes away
        TestApp.BindingErrors.Clear();
        var api = new Cuebot.Server.Api.ApiOperations(_host.Get<Cuebot.Server.ServerServices>());
        var before = Profile.Snapshot.Actions.Count;

        await api.CreateActionAsync(System.Text.Json.Nodes.JsonNode.Parse("""
            { "name": "Pause alerts and TTS", "group": "Moderation",
              "subActions": [ { "type": "speech.pause", "parameters": { "mode": "Pause" } } ] }
            """));
        Pump();
        var created = Assert.Single(actions.Actions, a => a.Name == "Pause alerts and TTS");
        Assert.Equal(before + 1, actions.Actions.Count);
        Assert.Single(created.Definition.SubActions);

        actions.SelectedAction = created;
        await api.UpdateActionAsync("Pause alerts and TTS", System.Text.Json.Nodes.JsonNode.Parse("""{ "name": "Pause everything" }"""), merge: true);
        Pump();
        var updated = Assert.Single(actions.Actions, a => a.Name == "Pause everything");
        Assert.Same(updated, actions.SelectedAction); // the replaced action keeps the selection
        Assert.Same(Profile.Profile.Actions.Single(a => a.Name == "Pause everything"), updated.Definition); // edits reach the saved action
        Assert.Equal(before + 1, actions.Actions.Count);

        await api.DeleteActionAsync("Pause everything");
        Pump();
        Assert.DoesNotContain(actions.Actions, a => a.Name == "Pause everything");
        Assert.Null(actions.SelectedAction);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

        actions.NewActionCommand.Execute(null); // the page's own add still makes exactly one
        Pump();
        Assert.Equal(before + 1, actions.Actions.Count);

        await api.CreateTimerAsync(System.Text.Json.Nodes.JsonNode.Parse("""{ "name": "Socials", "intervalSeconds": 600 }"""));
        Pump();
        Assert.Single(timers.Timers, t => t.Definition.Name == "Socials");
        timers.AddTimerCommand.Execute(null);
        Pump();
        Assert.Equal(Profile.Profile.Timers.Count, timers.Timers.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Export_to_code_adds_a_script_copy_that_runs_the_same_and_switches_the_original_off()
    {
        var original = new ActionDefinition { Name = "Hype", Queue = "Alerts" };
        original.Triggers.Add(new TriggerDefinition { Type = "core.manual" });
        var fork = Step(ParallelSubAction.Id, ("lanes", "2"));
        fork.Branch(ParallelSubAction.Lane(1)).Add(Step("core.setArgument", ("name", "one"), ("value", "1")));
        fork.Branch(ParallelSubAction.Lane(2)).Add(Step("core.setArgument", ("name", "two"), ("value", "2")));
        original.SubActions.AddRange([Step("core.setArgument", ("name", "start"), ("value", "go")), fork,
            Step("core.setArgument", ("name", "done"), ("value", "%start% %one% %two%"))]);
        Profile.Profile.Actions.Add(original);
        Profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Hype");
        Pump();

        actions.ExportToCodeCommand.Execute("csharp");
        Pump();
        var csharp = actions.SelectedAction!;
        Assert.Equal("Hype (C#)", csharp.Name);
        Assert.False(original.Enabled);
        Assert.Contains("'Hype' is now off", actions.EditStatus);
        var step = Assert.Single(csharp.Definition.SubActions);
        Assert.Equal("code.csharp", step.Type);
        Assert.Equal("0", step.Parameters["timeoutSeconds"]);
        Assert.Contains("Cb.Together(", step.Parameters["code"]);
        Assert.Equal("Alerts", csharp.Definition.Queue);
        Assert.NotEqual(original.Triggers[0].Id, Assert.Single(csharp.Definition.Triggers).Id);

        Assert.True(await Engine.RunAsync(csharp.Definition));
        Assert.Equal("go 1 2", Engine.History.Entries.Last().ArgsAfterRun!["done"]);

        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Hype");
        actions.ExportToCodeCommand.Execute("python");
        Pump();
        var python = actions.SelectedAction!;
        Assert.Equal("Hype (Python)", python.Name);
        Assert.Equal("code.python", Assert.Single(python.Definition.SubActions).Type);
        Assert.Contains("cb.run_steps(", python.Definition.SubActions[0].Parameters["code"]);
        Assert.Contains("One note about it is at the top of the code.", actions.EditStatus);
        Assert.DoesNotContain("is now off", actions.EditStatus);
        AssertNoBindingErrors();
        window.Close();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string name)
    {
        Pump();
        TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, name + ".png"));
    }

    private static void AssertNoBindingErrors() =>
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

    private static async Task Until(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met");
            await Task.Delay(10);
            Pump();
        }
    }

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters)
    {
        var step = new SubActionDefinition { Type = type };
        foreach (var (k, v) in parameters) step.Parameters[k] = v;
        return step;
    }

    /// <summary>An action with a trigger, a plain step and a Group holding two children.</summary>
    [AvaloniaFact]
    public void Actions_page_has_folders_and_folds_the_trigger_pane_on_narrow_windows()
    {
        AddGroupedAction();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Grouped");
        Pump();

        // Groups are folders: the first action of each group carries the folder row and its count.
        var firsts = actions.Actions.Where(a => a.GroupHeader is not null).ToList();
        Assert.Equal(actions.Actions.Select(a => a.Group).Distinct(StringComparer.OrdinalIgnoreCase).Count(), firsts.Count);
        Assert.Equal(actions.Actions.Count, firsts.Sum(a => a.GroupCount));
        Assert.Contains("action", actions.ActionCount);

        // A selected trigger shows under the trigger list, a selected sub-action under the sub-action list.
        var item = actions.SelectedAction!;
        actions.SelectCommand.Execute(item.Triggers[0]);
        Assert.Same(item.Triggers[0], item.SelectedTrigger);
        Assert.Null(item.SelectedStep);
        actions.SelectCommand.Execute(item.Steps.Items[0]);
        Assert.Same(item.Steps.Items[0], item.SelectedStep);
        Assert.Null(item.SelectedTrigger);

        var view = window.GetVisualDescendants().OfType<ActionsView>().Single();
        var triggersTab = window.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "TriggersTab");
        Assert.False(view.TriggersFolded);
        Assert.False(triggersTab.IsVisible);
        Save(window, "actions-wide");

        window.Width = 1100;
        Pump();
        Assert.True(view.TriggersFolded);
        Assert.True(triggersTab.IsVisible);
        triggersTab.IsSelected = true;
        Save(window, "actions-narrow");
        window.Width = 1360;
        Pump();
        Assert.False(view.TriggersFolded);
        Assert.False(triggersTab.IsSelected);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Esc_or_leaving_the_page_closes_the_test_trigger_and_picker_dialogs()
    {
        AddGroupedAction();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Grouped");
        Pump();

        actions.TestTriggerCommand.Execute(null);
        Pump();
        Assert.True(actions.Test.IsOpen);
        window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "TestArguments").Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Pump();
        Assert.False(actions.Test.IsOpen);

        actions.AddStepCommand.Execute(null);
        Pump();
        Assert.True(actions.Picker.IsOpen);
        window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PickerSearch").Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Pump();
        Assert.False(actions.Picker.IsOpen);

        // Left open, a dialog would wait hidden and block the page's shortcuts on return.
        actions.TestTriggerCommand.Execute(null);
        Assert.True(actions.Test.IsOpen);
        vm.SelectedPage = vm.Dashboard;
        Assert.False(actions.Test.IsOpen);
        window.Close();
    }

    [Fact]
    public void Test_trigger_fills_in_the_triggers_own_variables()
    {
        static IReadOnlyDictionary<string, object?> Sample(string type, params (string Key, string Value)[] settings)
        {
            var text = TriggerSamples.Arguments(ActionHelp.Trigger(type)!.Variables, settings.ToDictionary(s => s.Key, s => s.Value));
            var args = TestTriggerViewModel.ParseArguments(text, out var error);
            Assert.Null(error);
            return args;
        }

        var cheer = Sample("twitch.cheer", ("minBits", "500"), ("maxBits", "0"));
        Assert.Equal((500L, "TestUser", false), (Convert.ToInt64(cheer["bits"]), cheer["user"], cheer["isAnonymous"]));   // raised to minBits
        Assert.Equal(100L, Convert.ToInt64(Sample("kick.kicksGifted", ("minKicks", "10"))["kicks"]));
        var superChat = Sample("youtube.superChat");
        Assert.Equal((5L, "USD", "$5.00"), (Convert.ToInt64(superChat["amount"]), superChat["currency"], superChat["amountText"]));
        Assert.Equal(TestTriggerViewModel.DefaultArguments, TriggerSamples.Arguments(new Dictionary<string, string>(), new Dictionary<string, string>()));
    }

    private ActionDefinition AddGroupedAction(string name = "Grouped")
    {
        var group = Step(GroupSubAction.Id, ("name", "Greeting"));
        group.Branch(GroupSubAction.Steps).AddRange([Step("core.setArgument", ("name", "a"), ("value", "1")),
            Step("core.setArgument", ("name", "b"), ("value", "2"))]);
        var trigger = new TriggerDefinition { Type = Profile.Snapshot.Actions.SelectMany(a => a.Triggers).First().Type };
        var action = new ActionDefinition
        {
            Name = name,
            Triggers = [trigger],
            SubActions = [Step("core.setArgument", ("name", "first"), ("value", "x")), group],
        };
        Profile.Profile.Actions.Add(action);
        Profile.NotifyChanged();
        return action;
    }

    private static IEnumerable<Guid> AllIds(ActionDefinition a) =>
        a.Triggers.Select(t => t.Id).Concat(Steps(a.SubActions).Select(s => s.Id)).Prepend(a.Id);

    private static IEnumerable<SubActionDefinition> Steps(IEnumerable<SubActionDefinition> list) =>
        list.SelectMany(s => Steps(s.Branches.Values.SelectMany(b => b)).Prepend(s));

    // ---- Copy / paste ----

    [AvaloniaFact]
    public async Task Copy_paste_gives_new_ids_and_copies_group_children()
    {
        AddGroupedAction();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        string? systemClipboard = null;
        actions.WriteSystemClipboard = text => { systemClipboard = text; return Task.CompletedTask; };
        actions.ReadSystemClipboard = () => Task.FromResult(systemClipboard);

        var item = actions.Actions.Single(a => a.Name == "Grouped");
        actions.SelectedAction = item;
        var group = item.Steps.Items.Single(s => s.IsGroup);
        item.Selected = group;

        // Sub-action (a group with children) → system clipboard JSON → paste after the selection.
        await actions.CopyItemCommand.ExecuteAsync(null);
        Assert.NotNull(systemClipboard);
        Assert.Equal(ClipKind.SubActions, EditorClip.TryParse(systemClipboard)!.Kind);
        await actions.PasteCommand.ExecuteAsync(null);
        Assert.Equal(3, item.Steps.Items.Count);
        var pasted = item.Steps.Items[2];
        Assert.True(pasted.IsGroup);
        Assert.Same(pasted, item.Selected);
        Assert.Equal(2, pasted.Branches[0].Steps.Items.Count);
        Assert.Equal(["a", "b"], pasted.Branches[0].Steps.Items.Select(s => s.Definition.Parameters["name"]));
        Assert.NotEqual(group.Definition.Id, pasted.Definition.Id);
        var ids = AllIds(item.Definition).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        // Saved to the profile the engine runs.
        Assert.Equal(3, Profile.Snapshot.FindAction(item.Definition.Id)!.SubActions.Count);

        // Pasting into a branch: select the pasted group's branch, paste the in-app clip there (no system clipboard).
        actions.ReadSystemClipboard = null;
        item.Selected = pasted.Branches[0];
        await actions.PasteCommand.ExecuteAsync(null);
        Assert.Equal(3, pasted.Branches[0].Steps.Items.Count);
        Assert.True(pasted.Branches[0].Steps.Items[2].IsGroup);

        // Trigger copy/paste and duplicate.
        var trigger = item.Triggers[0];
        item.Selected = trigger;
        await actions.CopyItemCommand.ExecuteAsync(null);
        await actions.PasteCommand.ExecuteAsync(null);
        actions.DuplicateItemCommand.Execute(null);
        Assert.Equal(3, item.Triggers.Count);
        Assert.Equal(3, item.Triggers.Select(t => t.Definition.Id).Distinct().Count());
        Assert.All(item.Triggers, t => Assert.Equal(trigger.Definition.Type, t.Definition.Type));

        // Whole action, as if pasted into another Cuebot from the system clipboard text.
        await actions.CopySelectionAsync(wholeAction: true);
        var json = systemClipboard!;
        var clip = EditorClip.TryParse(json)!;
        Assert.Equal(ClipKind.Actions, clip.Kind);
        actions.ReadSystemClipboard = () => Task.FromResult<string?>(json);
        await actions.PasteCommand.ExecuteAsync(null);
        var copy = actions.SelectedAction!;
        Assert.Equal("Grouped (copy)", copy.Name);
        Assert.NotEqual(item.Definition.Id, copy.Definition.Id);
        Assert.Empty(AllIds(copy.Definition).Intersect(AllIds(item.Definition)));
        Assert.Equal(Steps(item.Definition.SubActions).Count(), Steps(copy.Definition.SubActions).Count());
        Assert.NotNull(Profile.Snapshot.FindAction(copy.Definition.Id));

        // Random clipboard text is not pasted as actions.
        Assert.Null(EditorClip.TryParse("hello"));
        Assert.Null(EditorClip.TryParse("{\"name\":\"x\"}"));

        Save(window, "actions-paste");
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Keyboard_shortcuts_copy_paste_duplicate_and_undo_in_graph_and_list()
    {
        AddGroupedAction();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        var item = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Grouped");
        actions.IsGraphView = true;
        Pump();

        var graph = window.GetVisualDescendants().OfType<FlowGraphControl>().Single();
        graph.Focus();
        item.Selected = item.Steps.Items[0];
        window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d");
        Pump();
        Assert.Equal(3, item.Steps.Items.Count);
        Assert.Equal("first", item.Steps.Items[1].Definition.Parameters["name"]);
        Assert.NotEqual(item.Steps.Items[0].Definition.Id, item.Steps.Items[1].Definition.Id);

        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        Pump();
        item = actions.SelectedAction!;
        Assert.Equal(2, item.Steps.Items.Count);
        window.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
        Pump();
        item = actions.SelectedAction!;
        Assert.Equal(3, item.Steps.Items.Count);
        window.KeyPress(Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Pump();
        Assert.Equal(3, actions.SelectedAction!.Steps.Items.Count); // nothing left to redo

        // List view: Ctrl+C on a step then Ctrl+V pastes it after the selection.
        actions.IsGraphView = false;
        Pump();
        item = actions.SelectedAction!;
        var rowButton = window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == item.Steps.Items[0]);
        rowButton.Focus();
        item.Selected = item.Steps.Items[0];
        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        Pump();
        Assert.Equal(ClipKind.SubActions, actions.Clip!.Kind);
        window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
        Pump();
        Assert.Equal(4, actions.SelectedAction!.Steps.Items.Count);

        // In a text field the shortcuts belong to the text box.
        var name = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Text == item.Name);
        name.Focus();
        window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d");
        Pump();
        Assert.Equal(4, actions.SelectedAction!.Steps.Items.Count);

        // Ctrl+C with the action list focused copies the whole action.
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "ActionList");
        list.ContainerFromItem(actions.SelectedAction!)!.Focus();
        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        Pump();
        Assert.Equal(ClipKind.Actions, actions.Clip!.Kind);
        window.Close();
    }

    [AvaloniaFact]
    public void Delete_removes_a_trigger_ctrl_d_skips_branches_and_a_deleted_action_comes_back()
    {
        var definition = AddGroupedAction();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        var item = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Grouped");
        Pump();

        // Delete with a trigger selected (the trigger pane has the focus) removes the trigger.
        var trigger = item.Triggers.Single();
        var triggerRow = window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == trigger);
        triggerRow.Focus();
        item.Selected = trigger;
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Pump();
        Assert.Empty(actions.SelectedAction!.Triggers);
        Assert.Empty(definition.Triggers);

        // Ctrl+D on a branch line duplicates nothing (it used to copy the whole action).
        item = actions.SelectedAction!;
        var count = Profile.Profile.Actions.Count;
        var branch = item.Steps.Items[1].Branches.First();
        window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == branch).Focus();
        item.Selected = branch;
        window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d");
        Pump();
        Assert.Equal(count, Profile.Profile.Actions.Count);
        Assert.Equal(2, actions.SelectedAction!.Steps.Items.Count);

        // The bin deletes at once, and Undo delete (or Ctrl+Z with no action selected) brings it back, same id.
        Assert.Null(actions.DeletedNotice);
        actions.DeleteActionCommand.Execute(null);
        Pump();
        Assert.DoesNotContain(Profile.Profile.Actions, a => a.Id == definition.Id);
        Assert.Equal("Deleted 'Grouped'.", actions.DeletedNotice);
        var undoDelete = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Undo delete"));
        Assert.True(undoDelete.IsEffectivelyVisible);
        undoDelete.Focus();
        Pump();
        Assert.True(undoDelete.IsFocused);
        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        Pump();
        Assert.Contains(Profile.Profile.Actions, a => a.Id == definition.Id);
        Assert.Equal("Grouped", actions.SelectedAction!.Name);
        Assert.Null(actions.DeletedNotice);
        Assert.False(actions.RestoreDeletedCommand.CanExecute(null));
        window.Close();
    }

    // ---- Undo / redo ----

    [AvaloniaFact]
    public void Undo_redo_sequences_coalesce_typing_and_keep_history_per_action()
    {
        AddGroupedAction();
        AddGroupedAction("Other");
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        actions.Clock = () => now;

        var item = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Grouped");
        Assert.False(actions.CanUndo);
        Assert.False(actions.UndoCommand.CanExecute(null));

        // 1. Typing the name: rapid edits are one step.
        foreach (var name in new[] { "G", "Gr", "Gre", "Greet" })
        {
            item.Name = name;
            now = now.AddMilliseconds(200);
        }
        // 2. A toggle is its own step.
        now = now.AddSeconds(5);
        item.AlwaysRun = true;
        // 3. Typing in a parameter, then pausing, then typing again: two steps.
        now = now.AddSeconds(5);
        var param = (TextParameterViewModel)item.Steps.Items[0].Parameters.First(p => p.Descriptor.Key == "value");
        param.Value = "y";
        now = now.AddMilliseconds(300);
        param.Value = "yz";
        now = now.AddSeconds(3);
        param.Value = "yz!";
        // 4. A structural edit: delete the group.
        item.Selected = item.Steps.Items[1];
        item.DeleteSelected();
        Assert.True(actions.CanUndo);

        actions.UndoCommand.Execute(null); // group back
        item = actions.SelectedAction!;
        Assert.Equal(2, item.Steps.Items.Count);
        Assert.True(item.Steps.Items[1].IsGroup);
        Assert.Equal(2, item.Steps.Items[1].Branches[0].Steps.Items.Count);
        actions.UndoCommand.Execute(null); // "yz!" → "yz"
        Assert.Equal("yz", actions.SelectedAction!.Steps.Items[0].Definition.Parameters["value"]);
        actions.UndoCommand.Execute(null); // → "x"
        Assert.Equal("x", actions.SelectedAction!.Steps.Items[0].Definition.Parameters["value"]);
        actions.UndoCommand.Execute(null); // AlwaysRun off
        Assert.False(actions.SelectedAction!.AlwaysRun);
        Assert.Equal("Greet", actions.SelectedAction.Name);
        actions.UndoCommand.Execute(null); // name back
        Assert.Equal("Grouped", actions.SelectedAction!.Name);
        Assert.False(actions.CanUndo);
        // The profile the engine reads follows undo.
        Assert.Equal("Grouped", Profile.Snapshot.FindAction(item.Definition.Id)!.Name);

        actions.RedoCommand.Execute(null);
        actions.RedoCommand.Execute(null);
        Assert.Equal("Greet", actions.SelectedAction!.Name);
        Assert.True(actions.SelectedAction.AlwaysRun);
        Assert.True(actions.CanRedo);

        // History is kept per action: edit another action, come back, redo still works.
        var other = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Other");
        Assert.False(actions.CanUndo);
        other.Enabled = false;
        Assert.True(actions.CanUndo);
        actions.SelectedAction = actions.Actions.Single(a => a.Definition.Id == item.Definition.Id);
        Assert.True(actions.CanRedo);
        actions.RedoCommand.Execute(null);
        Assert.Equal("yz", actions.SelectedAction!.Steps.Items[0].Definition.Parameters["value"]);

        // A new edit clears redo.
        actions.SelectedAction.Group = "Changed";
        Assert.False(actions.CanRedo);

        // An outside change (the "Set action state" sub-action) is adopted, not an undo step: one undo still goes
        // back to before the group edit, and neither undo nor redo re-enables the action.
        Assert.True(Profile.SetActionEnabledAsync("Greet", false).IsCompleted);
        Pump();
        Assert.False(actions.SelectedAction!.Enabled);
        actions.UndoCommand.Execute(null);
        Assert.Equal("", actions.SelectedAction!.Group);
        Assert.Equal("yz", actions.SelectedAction.Steps.Items[0].Definition.Parameters["value"]);
        Assert.False(actions.SelectedAction.Enabled);
        actions.RedoCommand.Execute(null);
        Assert.Equal("Changed", actions.SelectedAction!.Group);
        Assert.False(actions.SelectedAction.Enabled);
        Assert.False(Profile.Snapshot.FindAction(item.Definition.Id)!.Enabled);

        Save(window, "actions-undo");
        AssertNoBindingErrors();
        window.Close();
    }

    [Fact]
    public void Edit_history_is_bounded_and_coalesces_by_key()
    {
        var history = new EditHistory("0");
        var t = DateTime.UtcNow;
        for (var i = 1; i <= EditHistory.MaxDepth + 20; i++) history.Record(i.ToString(), null, t);
        Assert.Equal(EditHistory.MaxDepth, history.UndoDepth);
        var undone = 0;
        while (history.Undo() is not null) undone++;
        Assert.Equal(EditHistory.MaxDepth, undone);
        Assert.Equal("20", history.Current);

        var h = new EditHistory("a");
        Assert.False(h.Record("a", "k", t));
        h.Record("ab", "k", t);
        h.Record("abc", "k", t.AddMilliseconds(500));
        h.Record("abcd", "other", t.AddMilliseconds(600));
        h.Record("abcde", "other", t.AddSeconds(5)); // window passed
        Assert.Equal(3, h.UndoDepth);
        Assert.Equal("abcd", h.Undo());
        Assert.Equal("abc", h.Undo());
        Assert.Equal("a", h.Undo());
        Assert.Null(h.Undo());
        Assert.Equal("abc", h.Redo());
    }

    // ---- History page ----

    [AvaloniaFact]
    public async Task History_page_shows_real_runs_inspects_args_and_runs_again()
    {
        var action = new ActionDefinition
        {
            Name = "Echo",
            SubActions = [Step("core.setArgument", ("name", "echo"), ("value", "%user%"))],
        };
        var failing = new ActionDefinition { Name = "Broken", SubActions = [Step("core.doesNotExist")] };
        Profile.Profile.Actions.AddRange([action, failing]);
        Profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var history = Page<HistoryViewModel>(vm);
        vm.SelectedPage = history;
        Assert.Equal(vm.NavGroups.Single(g => g.Name == "Home"), vm.GroupOf(history));

        Assert.True(await Engine.RunAsync(Profile.Snapshot.FindAction("Echo")!,
            new Dictionary<string, object?> { ["user"] = "Dana" }, source: "Twitch › Chat message"));
        await Engine.RunAsync(Profile.Snapshot.FindAction("Broken")!);
        await Until(() => history.Runs.Count == 2 && history.Runs.All(r => !r.IsActive));

        var echo = history.Runs.Single(r => r.ActionName == "Echo");
        history.SelectedRun = echo;
        Assert.Contains("Twitch › Chat message", history.SelectedDetails);
        Assert.Contains(history.ArgsWhenQueued, r => r is { Name: "user", Value: "Dana", Changed: false });
        Assert.True(history.HasArgsAfterRun);
        Assert.Contains(history.ArgsAfterRun, r => r is { Name: "echo", Value: "Dana", Changed: true });
        Assert.Contains(history.ArgsAfterRun, r => r is { Name: "user", Changed: false });
        Save(window, "history-page");

        // Search and state filter.
        history.Search = "dana";
        Assert.Same(echo, Assert.Single(history.Runs));
        history.Search = "";
        history.StateFilter = "Completed";
        Assert.All(history.Runs, r => Assert.True(r.IsDone));
        history.StateFilter = HistoryViewModel.StateFilters[0];
        Assert.Equal(2, history.Runs.Count);

        // Run the current action with the same args: a new "Requeue" run of Echo with user=Dana.
        history.SelectedRun = echo;
        await history.RunAgainCommand.ExecuteAsync(null);
        await Until(() => history.Runs.Count == 3 && history.Runs.All(r => !r.IsActive));
        var again = history.Runs.First(r => r.Source == "Requeue");
        Assert.Equal("Echo", again.ActionName);
        Assert.Equal("Dana", again.Entry.ArgsWhenQueued["user"]);

        // Pending work: a paused queue shows in the summary; Open Queues links to that page; cancel works here too.
        Profile.Profile.Queues.Add(new QueueDefinition { Name = "Hold", Blocking = true });
        Profile.Profile.Actions.Add(new ActionDefinition { Name = "Held", Queue = "Hold", SubActions = [Step(CommentSubAction.Id)] });
        Profile.NotifyChanged();
        Engine.Queues.Pause("Hold");
        var held = Engine.RunAsync(Profile.Snapshot.FindAction("Held")!);
        await Until(() => history.ActiveCount == 1);
        Assert.Contains("Hold: 0 running, 1 pending (paused)", history.PendingSummary);
        history.SelectedRun = history.Runs.First(r => r.IsActive);
        Assert.True(history.CanCancelSelected);
        history.CancelRunCommand.Execute(null);
        try { Assert.False(await held); } catch (OperationCanceledException) { }
        await Until(() => history.ActiveCount == 0);
        history.OpenQueuesCommand.Execute(null);
        Assert.IsType<QueuesViewModel>(vm.SelectedPage);
        Engine.Queues.Resume("Hold");

        // Open action jumps to the Actions page with it selected.
        vm.SelectedPage = history;
        history.SelectedRun = history.Runs.First(r => r.ActionName == "Echo");
        history.OpenActionCommand.Execute(null);
        var actions = Assert.IsType<ActionsViewModel>(vm.SelectedPage);
        Assert.Equal("Echo", actions.SelectedAction!.Name);

        vm.SelectedPage = history;
        vm.Settings.Theme = AppTheme.Light;
        history.SelectedRun = history.Runs.First(r => r.ActionName == "Broken");
        Assert.True(history.HasSelectedError);
        Save(window, "history-page-light");
        vm.Settings.Theme = AppTheme.Dark;
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Trigger_viewer_records_events_pauses_and_creates_an_action()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var history = Page<HistoryViewModel>(vm);
        vm.SelectedPage = history;
        history.SelectedTab = 1;
        var viewer = history.Triggers;
        viewer.ClearCommand.Execute(null);
        var registry = _host.Get<Registry>();
        // The trigger named after the event is offered first (not "Chat command", which also listens to chat).
        var chat = registry.Triggers.Single(t => t.TypeId == "twitch.chatMessage");
        var bus = _host.Get<EventBus>();

        bus.Publish(new BotEvent("twitch.chatMessage", new Dictionary<string, object?> { ["user"] = "Dana", ["message"] = "hello there" }));
        // Events from other threads are marshalled to the UI thread.
        await Task.Run(() => bus.Publish(new BotEvent("custom.somethingElse", new Dictionary<string, object?> { ["n"] = 5 })));
        int Ours() => viewer.Events.Count(e => e.Type is "twitch.chatMessage" or "custom.somethingElse");
        await Until(() => Ours() == 2);
        Assert.True(viewer.Events.ToList().FindIndex(e => e.Type == "custom.somethingElse") < viewer.Events.ToList().FindIndex(e => e.Type == "twitch.chatMessage")); // newest first

        viewer.SelectedEvent = viewer.Events.Single(e => e.Type == "twitch.chatMessage");
        Assert.Contains(viewer.Args, a => a.Name == "message" && a.Value == "hello there");
        Assert.True(viewer.HasTriggerOptions);
        Assert.Equal(chat, viewer.SelectedTrigger!.Type);
        Save(window, "history-trigger-viewer");
        vm.Settings.Theme = AppTheme.Light;
        Save(window, "history-trigger-viewer-light");
        vm.Settings.Theme = AppTheme.Dark;

        viewer.Search = "hello";
        Assert.Single(viewer.Events, e => e.Type == "twitch.chatMessage");
        viewer.Search = "";
        Assert.Equal(2, Ours());

        viewer.TogglePauseCommand.Execute(null);
        bus.Publish(new BotEvent("twitch.chatMessage"));
        Pump();
        Assert.Equal(2, Ours());
        Assert.True(viewer.IgnoredWhilePaused >= 1);
        viewer.TogglePauseCommand.Execute(null);
        bus.Publish(new BotEvent("twitch.chatMessage"));
        Pump();
        Assert.Equal(3, Ours());

        // "Create action from this trigger" opens the new action on the Actions page.
        viewer.SelectedEvent = viewer.Events.Last(e => e.Type == "twitch.chatMessage");
        viewer.CreateActionCommand.Execute(null);
        var actions = Assert.IsType<ActionsViewModel>(vm.SelectedPage);
        var created = actions.SelectedAction!;
        Assert.Equal(chat.DisplayName, created.Name);
        Assert.Equal(chat.TypeId, Assert.Single(created.Definition.Triggers).Type);
        Assert.NotNull(Profile.Snapshot.FindAction(created.Definition.Id));

        viewer.ClearCommand.Execute(null);
        Assert.Empty(viewer.Events);
        Assert.False(viewer.HasSelection);
        AssertNoBindingErrors();
        window.Close();
    }

    // ---- Navigation ----

    [AvaloniaFact]
    public void Rail_and_section_list_navigate_and_fit_at_860()
    {
        TestApp.BindingErrors.Clear();
        var app = Avalonia.Application.Current!;
        var original = app.RequestedThemeVariant;
        var (window, vm) = Open();
        try
        {
            Assert.Equal(["Home", "Connect", "Chat", "Automation", "On stream", "Audio", "Community", "Buttons & Keys", "Settings"],
                vm.NavGroups.Select(g => g.Name));
            Assert.Equal(["Settings"], vm.RailBottom.Select(g => g.Name));
            Assert.Equal(["Dashboard", "History", "Assistant"], vm.NavGroups[0].Pages.Select(p => p.Title));
            // Every page is in exactly one section.
            var grouped = vm.NavGroups.SelectMany(g => g.Pages).ToList();
            Assert.Equal(vm.Pages.Count, grouped.Count);
            Assert.Equal(vm.Pages.ToHashSet(), grouped.ToHashSet());
            Assert.All(vm.Pages, p => Assert.True(MainWindowViewModel.PageDescriptions.ContainsKey(p.Title), p.Title));

            // The rail fits at 860 px without scrolling.
            var rail = window.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Rail");
            var scroll = rail.FindAncestorOfType<ScrollViewer>()!;
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"Rail needs {scroll.Extent.Height} px but has {scroll.Viewport.Height}");
            foreach (var (theme, suffix) in new[] { (AppTheme.Dark, ""), (AppTheme.Light, "-light") })
            {
                vm.Settings.Theme = theme;
                Save(window, $"shell{suffix}");
            }

            // A rail click opens the section's first page, then the page last visited there.
            var automation = vm.NavGroups.Single(g => g.Name == "Automation");
            vm.SelectGroupCommand.Execute(automation);
            Assert.Same(automation.Pages[0], vm.SelectedPage);
            Assert.Same(automation, vm.CurrentGroup);
            Assert.True(automation.IsCurrent);
            Assert.All(vm.NavGroups.Where(g => g != automation), g => Assert.False(g.IsCurrent));
            automation.Selected = automation.Pages[2];
            Assert.Same(automation.Pages[2], vm.SelectedPage);
            vm.SelectGroupCommand.Execute(vm.NavGroups[0]);
            vm.SelectGroupCommand.Execute(automation);
            Assert.Same(automation.Pages[2], vm.SelectedPage);
            Pump();
            Assert.Equal(automation.Pages[2].Title, window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PageTitle").Text);
            Assert.Equal(MainWindowViewModel.PageDescriptions[automation.Pages[2].Title], vm.PageDescription);

            // The section list shows only the current section; it can be closed (remembered) and opened again.
            var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SectionPages");
            Assert.Equal(automation.ShownPages.Count, list.ItemCount);   // SimpleViewTests: which ones these are
            vm.ToggleSectionListCommand.Execute(null);
            Pump();
            Assert.False(list.IsEffectivelyVisible);
            Assert.True(_host.Settings.Settings.General.CollapseSectionList);
            Save(window, "shell-rail-only");
            vm.ToggleSectionListCommand.Execute(null);
            Assert.False(_host.Settings.Settings.General.CollapseSectionList);

            // Jump to a page by name (Ctrl+K box).
            Assert.True(vm.JumpTo("twitch"));
            Assert.Equal("Twitch", vm.SelectedPage.Title);
            Assert.Equal("Connect", vm.CurrentGroup!.Name);
            Assert.True(vm.JumpTo("twit"));   // Enter with part of a name opens the first page listed
            Assert.Equal("Twitch", vm.SelectedPage.Title);
            Assert.False(vm.JumpTo("no such page"));
            Assert.False(vm.JumpTo("  "));
            // One Enter in the box jumps, even while its list is open (the box would otherwise take that Enter).
            vm.Navigate(automation.Pages[0]);
            var jump = window.GetVisualDescendants().OfType<AutoCompleteBox>().Single(b => b.Name == "Jump");
            jump.Focus();
            jump.Text = "twit";
            jump.IsDropDownOpen = true;
            Pump();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Assert.Equal("Twitch", vm.SelectedPage.Title);
            Assert.Equal("", jump.Text);
            Assert.Contains(AppShortcuts.Window, s => s.Id == "jump" && s.Gesture == "Ctrl+K");

            // The status bar counts actions and triggers.
            Assert.StartsWith("Actions ", vm.Status.Counts);
            Assert.Equal("Nothing connected", vm.Status.Connections);
        }
        finally
        {
            vm.Settings.Theme = AppTheme.Dark;
            app.RequestedThemeVariant = original;
        }
        AssertNoBindingErrors();
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
