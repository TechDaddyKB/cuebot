using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.History;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;

namespace Cuebot.UiTests;

/// <summary>F3 and F4 of the review follow-up: why an action did (not) run, and the run inspector, in the real app.</summary>
public sealed class RunDiagnosticsTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-diag-").FullName;
    private readonly AppHost _host;

    public RunDiagnosticsTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private ProfileService Profile => _host.Get<ProfileService>();
    private ActionEngine Engine => _host.Get<ActionEngine>();

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
            Pump();
        }
        Assert.True(condition());
    }

    private (Window Window, MainWindowViewModel ViewModel) Open()
    {
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static T Page<T>(MainWindowViewModel vm) where T : PageViewModel => vm.Pages.OfType<T>().Single();

    private static void Save(Window window, string name)
    {
        Pump();
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
        Directory.CreateDirectory(dir);
        window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters)
    {
        var step = new SubActionDefinition { Type = type };
        foreach (var (k, v) in parameters) step.Parameters[k] = v;
        return step;
    }

    private static SubActionDefinition Group(string name, params SubActionDefinition[] steps)
    {
        var group = Step("core.group", ("name", name));
        group.Branch("Steps").AddRange(steps);
        return group;
    }

    private ActionDefinition Add(ActionDefinition action)
    {
        Profile.Profile.Actions.Add(action);
        Profile.NotifyChanged();
        return Profile.Snapshot.FindAction(action.Id)!;
    }

    private ActionDefinition AddRaid(string minViewers = "10") => Add(new ActionDefinition
    {
        Name = "Welcome raiders",
        Triggers = [new TriggerDefinition { Type = "twitch.raid", Settings = { ["minViewers"] = minViewers } }],
        SubActions = [Step("core.setArgument", ("name", "v"), ("value", "1"))],
    });

    /// <summary>The acceptance example of F3, with the real Twitch raid trigger.</summary>
    [AvaloniaFact]
    public void A_raid_with_3_viewers_against_a_minimum_of_10_reports_exactly_that()
    {
        var action = AddRaid();
        var e = new BotEvent("twitch.raid", new Dictionary<string, object?> { ["user"] = "Ann", ["viewers"] = 3L });

        Assert.Empty(Engine.Dispatch(e));
        var record = Engine.Decisions.Find(e)!;
        Assert.Equal(["Minimum viewers is 10, but this event has viewers = 3."], record.Explain(Assert.Single(record.Decisions)));

        var check = Assert.Single(Engine.ExplainTest(action, action.Triggers[0], new Dictionary<string, object?> { ["viewers"] = 3L }).Triggers);
        Assert.Equal("Minimum viewers is 10, but this event has viewers = 3.", Assert.Single(check.Checks, c => c.Passed == false).Text);
        Assert.Equal(DispatchOutcome.WrongEvent, Assert.Single(Engine.Explain(new BotEvent("kick.follow"), action).Triggers).Outcome);
    }

    [AvaloniaFact]
    public async Task Check_trigger_match_explains_with_the_test_values_and_runs_nothing()
    {
        var action = AddRaid();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == action.Name);
        actions.TestTriggerCommand.Execute(null);
        Pump();
        var published = 0;
        using var sub = _host.Get<EventBus>().Subscribe(e => published += e.Type == "twitch.raid" ? 1 : 0);

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TestCheckButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("Check trigger match", button.Content);
        actions.Test.Arguments = "user=Ann\nviewers=3";
        button.Command!.Execute(null);
        await Until(() => actions.Test.CheckSummary.Length > 0);
        Assert.Equal("It would not run.", actions.Test.CheckSummary);
        Assert.Contains(actions.Test.Checks, c => c is { Passed: false, Text: "Minimum viewers is 10, but this event has viewers = 3." });
        Save(window, "actions-check-trigger-match");

        actions.Test.Arguments = "user=Ann\nviewers=12";
        Assert.Empty(actions.Test.CheckSummary);   // the old answer was about other values
        await actions.Test.CheckCommand.ExecuteAsync(null);
        Assert.Equal("It would run.", actions.Test.CheckSummary);
        Assert.DoesNotContain(actions.Test.Checks, c => c.IsBad);

        Assert.True(actions.Test.IsOpen);
        Assert.Equal(0, published);
        Assert.DoesNotContain(Engine.History.Entries, r => r.ActionId == action.Id);

        actions.Test.Selected = actions.Test.Options.Single(o => o.Trigger is null);
        Assert.False(actions.Test.CheckCommand.CanExecute(null));   // custom arguments have no trigger to check
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_trigger_viewer_shows_what_ran_and_why_the_rest_did_not()
    {
        AddRaid();
        var ran = Add(new ActionDefinition
        {
            Name = "Any raid",
            Triggers = [new TriggerDefinition { Type = "twitch.raid", Settings = { ["minViewers"] = "0" } }],
            SubActions = [Step("core.setArgument", ("name", "v"), ("value", "1"))],
        });
        var unrelated = Add(new ActionDefinition { Name = "Follow thanks", Triggers = [new TriggerDefinition { Type = "twitch.follow" }] });
        var (window, vm) = Open();
        Engine.Start();
        var history = Page<HistoryViewModel>(vm);
        vm.SelectedPage = history;
        history.SelectedTab = 1;
        var viewer = history.Triggers;

        _host.Get<EventBus>().Publish(new BotEvent("twitch.raid", new Dictionary<string, object?> { ["user"] = "Ann", ["viewers"] = 3L }));
        await Until(() => viewer.Events.Any(e => e.Type == "twitch.raid") && Engine.History.Entries.Any(r => r.State == ActionRunState.Completed));
        viewer.SelectedEvent = viewer.Events.First(e => e.Type == "twitch.raid");
        await viewer.Explaining;
        Pump();

        Assert.Equal("This event started 1 action.", viewer.DecisionsSummary);
        Assert.Equal([("Any raid", "Ran", "Completed"), ("Welcome raiders", "Did not run", "Minimum viewers is 10, but this event has viewers = 3.")],
            viewer.Decisions.Select(d => (d.ActionName, d.Outcome, d.Detail)));
        Save(window, "history-why-did-it-run");

        // Any action can be checked, also one that does not listen for the event.
        viewer.CheckedAction = viewer.ActionChoices.Single(a => a.Id == unrelated.Id);
        await viewer.Explaining;
        Assert.Equal("It would not run.", viewer.CheckSummary);
        Assert.Equal("It listens for twitch.follow; this event is twitch.raid.", Assert.Single(viewer.Checks).Text);

        viewer.ShowDecisionRunCommand.Execute(viewer.Decisions[0]);
        Assert.Equal((0, ran.Id), (history.SelectedTab, history.SelectedRun!.Entry.ActionId));
        viewer.OpenDecisionActionCommand.Execute(viewer.Decisions[1]);
        Assert.Equal("Welcome raiders", Assert.IsType<ActionsViewModel>(vm.SelectedPage).SelectedAction!.Name);

        viewer.Add(new BotEvent(CommandService.CooldownEvent, new Dictionary<string, object?> { ["remaining"] = 8 }));
        viewer.SelectedEvent = viewer.Events.First(e => e.Type == CommandService.CooldownEvent);
        Assert.Equal("No action has a trigger for this event. The command was on cooldown (8 s left), so \"Command triggered\" actions did not run.",
            viewer.DecisionsSummary);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task History_shows_the_steps_and_opens_the_failed_one_in_the_editor()
    {
        var bad = Step("core.runAction", ("action", "No such action"));
        Add(new ActionDefinition { Name = "Child", SubActions = [Step("core.setArgument", ("name", "v"), ("value", "1"))] });
        Add(new ActionDefinition
        {
            Name = "Alert",
            SubActions = [Step("core.runAction", ("action", "Child")), Group("Scene", bad), Step("core.setArgument", ("name", "v"), ("value", "2"))],
        });
        var (window, vm) = Open();
        var history = Page<HistoryViewModel>(vm);
        vm.SelectedPage = history;
        Assert.False(await Engine.RunAsync(Profile.Snapshot.FindAction("Alert")!));
        await Until(() => history.Runs.Count == 2 && history.Runs.All(r => !r.IsActive));

        var run = history.Runs.Single(r => r.ActionName == "Alert");
        history.SelectedRun = run;
        Pump();
        Assert.Equal([("Run action", 0, "Passed"), ("Scene", 0, "Failed"), ("Run action", 1, "Failed"), ("Set variable", 0, "Skipped")],
            history.Steps.Select(s => (s.Name, s.Depth, s.StateText)));
        Assert.Contains("No action named 'No such action'", history.Steps[2].Error);
        Assert.Equal("Not reached", history.Steps[3].Detail);
        Assert.True(history.HasFailedStep);
        var list = window.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "StepList");
        Assert.Equal(4, list.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("row")));
        Save(window, "history-run-inspector");

        // A refresh keeps the rows (no flicker).
        var first = history.Steps[0];
        history.Refresh();
        Assert.Same(first, history.Steps[0]);

        // The nested run and back.
        history.OpenChildRunCommand.Execute(history.Steps[0]);
        Assert.Equal("Child", history.SelectedRun!.ActionName);
        Assert.True(history.HasParentRun);
        Assert.False(history.HasFailedStep);
        history.OpenParentRunCommand.Execute(null);
        Assert.Same(run, history.SelectedRun);

        Pump();

        // Clicking a row opens its step.
        list.GetVisualDescendants().OfType<Button>().Last(b => b.Classes.Contains("row"))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Pump();
        Assert.Equal("core.setArgument", Assert.IsType<SubActionItemViewModel>(Page<ActionsViewModel>(vm).SelectedAction!.Selected).Definition.Type);
        vm.SelectedPage = history;

        history.OpenFailedStepCommand.Execute(null);
        Pump();
        var actions = Assert.IsType<ActionsViewModel>(vm.SelectedPage);
        Assert.Equal("Alert", actions.SelectedAction!.Name);
        Assert.Equal(bad.Id, Assert.IsType<SubActionItemViewModel>(actions.SelectedAction.Selected).Definition.Id);

        // A step that was deleted since falls back to the group around it, then to the action.
        actions.DeleteItemCommand.Execute(null);
        Pump();
        vm.SelectedPage = history;
        history.OpenFailedStepCommand.Execute(null);
        Pump();
        Assert.Equal("core.group", Assert.IsType<SubActionItemViewModel>(actions.SelectedAction!.Selected).Definition.Type);
        Assert.False(actions.ShowStep(Guid.NewGuid(), []));
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Copied_details_leave_out_secrets_and_names()
    {
        Add(new ActionDefinition { Name = "Copy me", SubActions = [Step("core.runAction", ("action", "%obsPassword% for %user%"))] });
        await Engine.RunAsync(Profile.Snapshot.FindAction("Copy me")!, new Dictionary<string, object?>
        {
            ["obsPassword"] = "hunter2!", ["apiToken"] = "abcd", ["user"] = "DanaStreams", ["userId"] = "77001", ["mail"] = "dana@example.com",
            ["message"] = "hello, my token=zzz999", ["viewers"] = 3,
        });
        var run = Engine.History.Entries.Single();
        Assert.Contains("hunter2!", run.Steps[0].Error);   // it is in the error, so only the copy must drop it

        var text = RunReport.Text(run);

        foreach (var hidden in new[] { "hunter2!", "abcd", "DanaStreams", "77001", "dana@example.com", "zzz999" }) Assert.DoesNotContain(hidden, text);
        Assert.Contains("1. Run action: Failed", text);
        Assert.Contains("viewers = 3", text);
        Assert.Contains("obsPassword = [redacted]", text);
        Assert.Contains("user = [account]", text);
    }

    /// <summary>
    /// Explaining calls a trigger's filter many times, so a type that keeps state must be asked without committing:
    /// every type with state of its own implements <see cref="IStatefulTriggerType"/>.
    /// </summary>
    [AvaloniaFact]
    public void Trigger_types_that_remember_something_can_be_asked_without_committing()
    {
        var mutable = new[] { "Dictionary", "List", "HashSet", "Cooldown", "Queue" };
        foreach (var type in _host.Get<Registry>().Triggers.Where(t => t is not IStatefulTriggerType))
        {
            var fields = type.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(f => !f.FieldType.Name.StartsWith("IReadOnly", StringComparison.Ordinal) && mutable.Any(m => f.FieldType.Name.Contains(m, StringComparison.Ordinal)));
            Assert.True(!fields.Any(), $"{type.TypeId} keeps state; implement IStatefulTriggerType");
        }
        Assert.Equal(["hyperate", "pulsoid", "rumble", "twitch"], _host.Get<Registry>().Triggers.Where(t => t is IStatefulTriggerType)
            .Select(t => t.TypeId.Split('.')[0]).Distinct().Order());
    }

    /// <summary>Every registered trigger can be explained, and asking first does not change what a real event does.</summary>
    [AvaloniaFact]
    public void Every_trigger_can_be_explained_without_changing_the_outcome()
    {
        foreach (var type in _host.Get<Registry>().Triggers)
        {
            var trigger = new TriggerDefinition { Type = type.TypeId };
            foreach (var p in type.Parameters)
                trigger.Settings[p.Key] = p.Kind switch { ParameterKind.Number => "7", ParameterKind.Choice => p.Choices[^1], ParameterKind.Boolean => "true", _ => "something" };
            var action = new ActionDefinition { Name = type.TypeId, Triggers = [trigger] };
            var e = new BotEvent(type.EventTypes.First(), new Dictionary<string, object?> { ["message"] = "something", ["user"] = "Ann", ["heartRate"] = 150 });

            var first = Engine.Explain(e, action);
            var second = Engine.Explain(e, action);
            Assert.Null(first.Error);
            Assert.Equal(first.Triggers[0].Outcome, second.Triggers[0].Outcome);
            Assert.True(first.WouldRun || first.Triggers[0].Checks.Any(c => c.Passed == false), type.TypeId);

            var settings = ParameterValues.From(type.Parameters, trigger.Settings);
            bool real;
            try { real = type.Matches(e, trigger, settings, new Dictionary<string, object?>(e.Args, StringComparer.OrdinalIgnoreCase)); }
            catch (Exception) { real = false; }
            Assert.True(real == first.WouldRun, type.TypeId);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
