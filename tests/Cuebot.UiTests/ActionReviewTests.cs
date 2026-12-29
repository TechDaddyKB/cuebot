using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.History;
using Cuebot.App.ViewModels.Home;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.VoiceControl.Wake;

namespace Cuebot.UiTests;

/// <summary>The lock of an imported action in the editor: badge, reasons, approving, and that copies cannot get around it.</summary>
public sealed class ActionReviewTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-review-").FullName;
    private readonly AppHost _host;

    public ActionReviewTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }

    private ProfileService Profile => _host.Get<ProfileService>();
    private ActionEngine Engine => _host.Get<ActionEngine>();

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters)
    {
        var step = new SubActionDefinition { Type = type };
        foreach (var (key, value) in parameters) step.Parameters[key] = value;
        return step;
    }

    /// <summary>A locked import with a file step and a web request, and an action that runs it.</summary>
    private (Window Window, ActionsViewModel Actions, ActionItemViewModel Item) Open(bool? sourceText = null)
    {
        Profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Imported", Review = new ActionReview(), SourceText = sourceText,
            SubActions = [Step("core.fileExists", ("path", "none.txt")), Step("core.setArgument", ("name", "v"), ("value", "1")), Step("core.httpRequest", ("url", "https://example.com"))],
        });
        Profile.Profile.Actions.Add(new ActionDefinition { Name = "Caller", SubActions = [Step("core.runAction", ("action", "Imported"))] });
        Profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Imported");
        Pump();
        return (window, actions, actions.SelectedAction);
    }

    private static void Approve(ActionItemViewModel item)
    {
        foreach (var step in item.Review.Steps) step.IsRead = true;
        item.Review.ApproveCommand.Execute(null);
        Pump();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static string Screenshots => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    [Fact]
    public void A_new_run_action_stores_only_the_options_that_are_set()
    {
        var item = new ActionItemViewModel(new ActionDefinition(), _host.Get<Registry>(), Profile);
        var step = item.AddStep(item.Registry.GetSubAction("core.runAction")!, item.DefaultInsertTarget());
        var settings = step.Definition.Parameters;
        Assert.Equal(["action", "wait"], settings.Keys);
        var values = step.Parameters.OfType<MultilineParameterViewModel>().Single();
        values.Value = "gift=hat";
        Assert.Equal("gift=hat", settings["arguments"]);
        values.Value = "";
        foreach (var option in step.Parameters.OfType<BoolParameterViewModel>().Where(p => p.Descriptor.Key != "wait"))
        {
            option.IsChecked = true;
            Assert.Equal("true", settings[option.Descriptor.Key]);
            option.IsChecked = false;
        }
        Assert.Equal(["action", "wait"], settings.Keys);
    }

    [AvaloniaFact]
    public void Only_the_marked_action_shows_the_note_about_dollar_codes()
    {
        var (window, actions, _) = Open(sourceText: true);
        var hint = Named<TextBlock>(window, "SourceTextHint");
        Assert.True(hint.IsEffectivelyVisible);
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Caller");
        Pump();
        Assert.False(hint.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Copies_and_undo_keep_the_marker_and_loose_steps_say_when_it_is_missing()
    {
        var (window, actions, imported) = Open(sourceText: true);
        imported.Definition.Review = null;
        imported.Definition.SubActions[1].Parameters["value"] = "$targetusername";
        actions.DuplicateActionCommand.Execute(null);
        Assert.True(actions.SelectedAction!.Definition.SourceText);
        var whole = await actions.CopySelectionAsync(wholeAction: true);
        Assert.True(actions.PasteClip(EditorClip.TryParse(whole!.ToJson())!));
        Assert.True(actions.SelectedAction.Definition.SourceText);
        Pump();
        actions.SelectedAction.Enabled = false;
        actions.UndoCommand.Execute(null);
        actions.UndoCommand.Execute(null);
        actions.RedoCommand.Execute(null);
        Pump();
        Assert.Equal(3, Profile.Profile.Actions.Count(a => a.SourceText == true));

        actions.SelectedAction = imported = actions.Actions.Single(a => a.Name == "Imported");
        imported.Selected = imported.Steps.Items[1];
        var steps = EditorClip.TryParse((await actions.CopySelectionAsync(wholeAction: false))!.ToJson())!;
        Assert.Equal(ClipKind.SubActions, steps.Kind);
        actions.PasteClip(steps);
        Assert.DoesNotContain("$codes", actions.EditStatus, StringComparison.Ordinal);
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Caller");
        actions.PasteClip(steps);
        Assert.Contains("does not understand old $codes", actions.EditStatus, StringComparison.Ordinal);
        Assert.Null(actions.SelectedAction.Definition.SourceText);
        // The other way round, a $ sign that was only a sign can become a code.
        steps.SourceText = null;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Imported");
        actions.PasteClip(steps);
        Assert.Contains("understands old $codes", actions.EditStatus, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public void The_review_names_old_codes_as_text_that_is_filled_in_later()
    {
        var (window, _, item) = Open(sourceText: true);
        item.Definition.SubActions[2].Parameters["url"] = "https://example.com/$targetusername?q=%message%";
        string Unseen()
        {
            item.Review.Refresh();
            return item.Review.Steps.Single(s => s.Step.Kind == StepApprovalKind.WebRequest).Unseen;
        }
        Assert.Contains("$targetusername, %message%", Unseen(), StringComparison.Ordinal);
        item.Definition.SourceText = null;
        item.Definition.SubActions[2].Parameters["url"] += "&x=1";
        Assert.DoesNotContain("$targetusername", Unseen(), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public void Review_explains_approval_and_fits_the_smallest_window()
    {
        var (window, _, item) = Open();
        TestApp.SaveFrame(window, Path.Combine(Screenshots, "action-review.png"));
        (window.Width, window.Height) = (960, 600);
        Pump();
        TestApp.SaveFrame(window, Path.Combine(Screenshots, "action-review-small.png"));
        var panel = Named<Border>(window, "ReviewPanel");
        var approve = Named<Button>(window, "ApproveButton");
        Assert.True(approve.TranslatePoint(new Point(0, approve.Bounds.Height), window)!.Value.Y <= 600);
        foreach (var step in item.Review.Steps)
        {
            Assert.Contains(panel.GetVisualDescendants().OfType<CheckBox>(), c => AutomationProperties.GetName(c) == step.ReadName);
            Assert.Contains(panel.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == step.ShowName);
        }
        item.Review.Steps[1].ShowCommand.Execute(null);
        Pump();
        Assert.False(approve.IsEffectivelyVisible);
        Assert.True(panel.Bounds.Height < 80);
        TestApp.SaveFrame(window, Path.Combine(Screenshots, "action-review-step-small.png"));
        var toggle = Named<Button>(window, "ToggleReview");
        Assert.Equal("Review", toggle.Content);
        toggle.Command!.Execute(null);
        Pump();
        Assert.True(approve.IsEffectivelyVisible);
        Assert.Contains("viewer", item.Review.Text);
        Assert.Contains("Approve", item.Review.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Layer_review_names_the_change_and_undo_and_copy_keep_the_miss_rule()
    {
        var (window, actions, _) = Open();
        try
        {
            var step = Step("overlays.layer", ("mode", "Hide"));
            step.AfterMiss = AfterMiss.EndList;
            Profile.Profile.Actions.Add(new ActionDefinition { Name = "Layers", Review = new ActionReview(), SubActions = [step] });
            Profile.NotifyChanged();
            Pump();
            var layer = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Layers");
            Assert.Equal("Hides an overlay layer.", Assert.Single(layer.Review.Steps).Reason);
            layer.Steps.Items[0].CarryOn = false;
            Assert.Null(layer.Definition.SubActions[0].AfterMiss);
            actions.UndoCommand.Execute(null);
            Assert.Equal(AfterMiss.EndList, actions.SelectedAction!.Definition.SubActions[0].AfterMiss);
            actions.RedoCommand.Execute(null);
            Assert.Null(actions.SelectedAction!.Definition.SubActions[0].AfterMiss);
            actions.UndoCommand.Execute(null);
            actions.DuplicateActionCommand.Execute(null);
            Assert.Equal(AfterMiss.EndList, actions.SelectedAction!.Definition.SubActions[0].AfterMiss);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_locked_action_shows_why_and_opens_after_each_risky_step_was_read()
    {
        var (window, actions, item) = Open();
        Assert.True(Named<Border>(window, "ReviewPanel").IsEffectivelyVisible);
        Assert.Equal(2, window.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "LockedBadge" && b.IsEffectivelyVisible));
        Assert.Equal([StepApproval.Reason(StepApprovalKind.File), StepApproval.Reason(StepApprovalKind.WebRequest)], item.Review.Steps.Select(s => s.Reason));

        await actions.RunActionCommand.ExecuteAsync(null);
        Assert.Contains("is locked", actions.LastRunResult);

        var approve = Named<Button>(window, "ApproveButton");
        Assert.False(approve.IsEffectivelyEnabled);
        item.Review.Steps[0].IsRead = true;
        Pump();
        Assert.False(approve.IsEffectivelyEnabled);
        item.Review.Steps[1].ShowCommand.Execute(null);
        Assert.Equal(item.Steps.Items[2], item.Selected);
        item.Review.ToggleCommand.Execute(null);
        item.Review.Steps[1].IsRead = true;
        Pump();
        Assert.True(approve.IsEffectivelyEnabled);
        approve.Command!.Execute(null);
        Pump();

        Assert.False(item.Review.IsBlocked);
        Assert.False(Named<Border>(window, "ReviewPanel").IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "LockedBadge" && b.IsEffectivelyVisible);
        Assert.Null(Engine.WhyBlocked(Profile.Snapshot.FindAction("Caller")!));
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void A_step_says_in_plain_words_what_cannot_be_read_off_it()
    {
        Profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Built from chat", Review = new ActionReview(),
            SubActions =
            [
                Step("core.runProgram", ("path", "%rawInput%"), ("arguments", "--to ~target~")),
                Step("core.httpRequest", ("url", "https://example.com/%message%"), ("body", "100% sure, 100% done")),
                Step("core.httpRequest", ("url", "https://example.com/a%20b%20c")),
                Step("core.readFile", ("path", "notes.txt")),
                Step("code.csharp", ("code", "var x = \"%rawInput%\";")),
            ],
        });
        Profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Built from chat");
        Pump();

        var notes = actions.SelectedAction.Review.Steps.Select(s => s.Unseen).ToArray();
        Assert.Equal(5, notes.Length);
        Assert.Contains("%rawInput%, ~target~", notes[0]);
        Assert.Contains("viewer", notes[0]);
        Assert.Contains("can change after you approve", notes[0]);
        Assert.Contains("%message%", notes[1]);
        Assert.DoesNotContain("sure", notes[1]);
        Assert.Equal("", notes[2]);
        Assert.Contains("can change after you approve", notes[3]);
        Assert.DoesNotContain("viewer", notes[3]);
        Assert.Equal("", notes[4]);   // code reads values itself; "runs script code" says it
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == notes[0] && t.IsEffectivelyVisible);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void An_action_that_runs_it_leads_to_the_one_to_approve()
    {
        var (window, actions, item) = Open();
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Caller");
        Pump();
        var review = actions.SelectedAction.Review;
        Assert.True(review.IsDependent);
        Assert.False(Named<Button>(window, "ApproveButton").IsEffectivelyVisible);
        Assert.Equal("Open 'Imported'", Named<Button>(window, "OpenLockedButton").Content);
        review.OpenLockedCommand.Execute(null);
        Assert.Same(item, actions.SelectedAction);
        window.Close();
    }

    [AvaloniaFact]
    public void An_edit_while_reviewing_clears_only_the_changed_tick()
    {
        var (window, _, item) = Open();
        foreach (var step in item.Review.Steps) step.IsRead = true;
        item.Steps.Items[2].Parameters.OfType<TextParameterViewModel>().Single(p => p.Descriptor.Key == "url").Value = "https://example.org";
        Pump();
        Assert.True(item.Review.Steps[0].IsRead);
        Assert.False(item.Review.Steps[1].IsRead);
        Assert.False(Named<Button>(window, "ApproveButton").IsEffectivelyEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_dashboard_counts_a_failure_even_when_later_steps_run()
    {
        var vm = new MainWindowViewModel(_host);
        var group = Step("core.group");
        group.Branch(Cuebot.Core.BuiltIn.GroupSubAction.Steps).Add(Step("core.runAction", ("action", "Missing")));
        var action = new ActionDefinition
        {
            Name = "Try", ContinueAfterFailure = true,
            SubActions = [group, Step("core.setArgument", ("name", "later"), ("value", "yes"))],
        };
        Assert.False(await Engine.RunAsync(action));
        Pump();
        Assert.Equal("yes", Assert.Single(Engine.History.Entries).ArgsAfterRun!["later"]);
        Assert.Equal((1, 1), (vm.Dashboard.RunsToday, vm.Dashboard.FailedToday));
    }

    [AvaloniaFact]
    public void Changing_a_risky_step_locks_it_again_and_undo_keeps_the_approval()
    {
        var (window, actions, item) = Open();
        item.Group = "before";
        Approve(item);
        Assert.False(item.Review.IsBlocked);

        item.Name = "Imported 2";
        Assert.False(item.Review.IsBlocked);
        actions.UndoCommand.Execute(null);
        actions.UndoCommand.Execute(null);   // back to before the approval
        Pump();
        item = actions.SelectedAction!;
        Assert.Equal(("Imported", ""), (item.Name, item.Group));
        Assert.False(item.Review.IsBlocked);

        item.Steps.Items[2].Parameters.OfType<TextParameterViewModel>().Single(p => p.Descriptor.Key == "url").Value = "https://example.org";
        Pump();
        Assert.True(item.Review.IsLocked);
        Assert.Equal("Locked: a step needs your approval", item.Review.Title);
        Assert.Equal("core.httpRequest", Assert.Single(item.Review.Steps).Step.Type);
        actions.UndoCommand.Execute(null);
        Pump();
        Assert.False(actions.SelectedAction!.Review.IsBlocked);   // what was approved is back
        window.Close();
    }

    [AvaloniaFact]
    public async Task Copies_keep_the_state_and_nothing_gets_around_it()
    {
        var (window, actions, item) = Open();
        string? clipboard = null;
        actions.WriteSystemClipboard = text => { clipboard = text; return Task.CompletedTask; };
        actions.ReadSystemClipboard = () => Task.FromResult(clipboard);

        actions.DuplicateActionCommand.Execute(null);
        Assert.True(actions.SelectedAction!.Review.IsLocked);

        // Its risky steps cannot be carried into an action without a lock; harmless ones can.
        actions.SelectedAction = item;
        item.Selected = item.Steps.Items[0];
        Assert.Null(await actions.CopySelectionAsync(wholeAction: false));
        Assert.Contains("Approve 'Imported' first", actions.EditStatus);
        Assert.Null(clipboard);
        item.Selected = item.Steps.Items[1];
        Assert.NotNull(await actions.CopySelectionAsync(wholeAction: false));

        actions.ExportToCodeCommand.Execute("csharp");
        Assert.True(actions.SelectedAction!.Review.IsLocked);

        actions.SelectedAction = item;
        Approve(item);
        await actions.CopySelectionAsync(wholeAction: true);
        await actions.PasteCommand.ExecuteAsync(null);
        Assert.False(actions.SelectedAction!.Review.IsBlocked);   // our own copy

        clipboard = clipboard!.Replace("\"Imported\"", "\"Forged\"", StringComparison.Ordinal);
        await actions.PasteCommand.ExecuteAsync(null);
        Assert.Equal("Forged", actions.SelectedAction!.Name);
        Assert.True(actions.SelectedAction!.Review.IsLocked);     // text from elsewhere

        actions.SelectedAction = item;
        actions.ExportToCodeCommand.Execute("csharp");
        Assert.False(actions.SelectedAction!.Review.IsBlocked);   // made from steps that were read
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_other_places_that_run_actions_say_it_is_locked()
    {
        Profile.Profile.Actions.Add(new ActionDefinition { Name = "Later locked", SubActions = [Step("core.setArgument", ("name", "v"), ("value", "1"))] });
        Profile.NotifyChanged();
        Assert.True(await Engine.RunByNameAsync("Later locked"));
        var run = Engine.History.Entries.First();
        Profile.Profile.Actions.Single(a => a.Name == "Later locked").Review = new ActionReview();
        Profile.NotifyChanged();

        var status = "";
        await new RerunPromptViewModel(Engine, text => status = text).StartAsync(run);
        Assert.Contains("is locked", status);

        var pins = new PinnedActionsViewModel(new DashboardMemory(), Engine, [], _host.Get<Cuebot.Core.Logging.AppLog>());
        pins.Pin(run.ActionId);
        Assert.Contains("is locked", Assert.Single(pins.Items).Reason);

        using var voice = new VoiceFunctions(Engine, _host.Get<Registry>(), _host.Get<EventBus>());
        Assert.Equal("Later locked is locked until you approve it in Cuebot.", voice.Run(Profile.Snapshot.FindAction("Later locked")!, "x").Text);
        Assert.Single(Engine.History.Entries);
    }
}
