using Avalonia;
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
using Cuebot.App.Views.History;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;

namespace Cuebot.UiTests;

/// <summary>F8 in the app: "Preview effects" in the test dialog and "Preview with these variables" in History.</summary>
public sealed class PreviewEffectsTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-preview-ui-").FullName;
    private readonly AppHost _host;

    public PreviewEffectsTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }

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
#pragma warning disable CS0618
        window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters)
    {
        var step = new SubActionDefinition { Type = type };
        foreach (var (k, v) in parameters) step.Parameters[k] = v;
        return step;
    }

    private ActionDefinition AddRaid(bool code = true)
    {
        var big = Step("core.if", ("left", "%viewers%"), ("operator", "at least"), ("right", "10"));
        big.Branch("True").Add(Step("obs.setScene", ("scene", "Raid")));
        big.Branch("False").Add(Step("core.stop"));
        var action = new ActionDefinition
        {
            Name = "Welcome raiders",
            Triggers = [new TriggerDefinition { Type = "twitch.raid" }],
            SubActions = [Step("twitch.sendMessage", ("message", "Welcome %user%! (%triggerName%, test: %isTest%)")), big],
        };
        if (code)
        {
            action.SubActions.Add(Step("code.csharp", ("code", "System.IO.File.Delete(\"x\");")));
            action.SubActions.Add(Step("twitch.sendMessage", ("message", "Bye %user%")));
        }
        Profile.Profile.Actions.Add(action);
        Profile.NotifyChanged();
        return Profile.Snapshot.FindAction(action.Id)!;
    }

    [AvaloniaFact]
    public async Task The_test_dialog_previews_effects_and_runs_nothing()
    {
        var action = AddRaid();
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        vm.SelectedPage = actions;
        actions.SelectedAction = actions.Actions.Single(a => a.Name == action.Name);
        actions.TestTriggerCommand.Execute(null);
        Pump();
        var started = 0;
        Engine.RunStarted += _ => started++;

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TestPreviewButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("Preview effects", button.Content);
        var preview = actions.Test.Preview;
        Assert.False(preview.IsOpen);
        actions.Test.Arguments = "user=Ann\nviewers=12";
        button.Command!.Execute(null);
        await Until(() => preview.IsOpen);

        var view = window.GetVisualDescendants().OfType<EffectPreviewView>().Single(v => v.DataContext == preview);
        Assert.True(view.IsEffectivelyVisible);
        Assert.Equal("Preview, nothing ran", view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PreviewHeading").Text);
        Assert.Equal("Send to Twitch chat: \"Welcome Ann! (Raid, test: false)\"", preview.Steps[0].Text);
        Assert.Equal(("Send chat message", "Would do"), (preview.Steps[0].Name, preview.Steps[0].StateText));
        Assert.Contains("takes True", preview.Steps[1].Detail);
        Assert.Equal("OBS: switch to scene \"Raid\"", preview.Steps[2].Text);
        Assert.Equal("Not previewed", preview.Steps.Single(s => s.IsNotPreviewed).StateText);
        Assert.Equal("", preview.Steps.Single(s => s.IsNotPreviewed).Text);
        Assert.Equal(("Send to Twitch chat: \"Bye [%user%: set by a step that is not previewed]\"", "Might do"), (preview.Steps[^1].Text, preview.Steps[^1].StateText));
        Assert.Contains("cannot be previewed", preview.Summary);
        Save(window, "actions-preview-effects");

        // The smallest window still shows the buttons.
        (window.Width, window.Height) = (960, 600);
        Pump();
        var run = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TestRunButton");
        Assert.True(run.TranslatePoint(new Point(0, run.Bounds.Height), window)!.Value.Y <= 600);
        Save(window, "actions-preview-effects-small");
        (window.Width, window.Height) = (1360, 860);

        actions.Test.Arguments = "user=Ann\nviewers=2";
        Assert.False(preview.IsOpen);   // the old answer was about other values
        await actions.Test.PreviewEffectsCommand.ExecuteAsync(null);
        Assert.Contains("takes False", preview.Steps[1].Detail);
        Assert.Equal("Skipped", preview.Steps[^1].StateText);

        actions.Test.Arguments = "no equals sign";
        await actions.Test.PreviewEffectsCommand.ExecuteAsync(null);
        Assert.False(preview.IsOpen);
        Assert.NotEmpty(actions.Test.Error);

        Assert.True(actions.Test.IsOpen);
        Assert.Equal(0, started);
        Assert.Empty(Engine.History.Entries);
        actions.Test.Arguments = "user=Ann\nviewers=12";
        await actions.Test.PreviewEffectsCommand.ExecuteAsync(null);
        preview.OpenStepCommand.Execute(preview.Steps[2]);
        Assert.False(actions.Test.IsOpen);
        Assert.False(preview.IsOpen);
        Assert.Equal(action.SubActions[1].Branches["True"][0].Id, Assert.IsType<SubActionItemViewModel>(actions.SelectedAction!.SelectedStep).Definition.Id);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Custom_arguments_can_be_previewed_too()
    {
        AddRaid(code: false);
        var (window, vm) = Open();
        var actions = Page<ActionsViewModel>(vm);
        actions.SelectedAction = actions.Actions.Single(a => a.Name == "Welcome raiders");
        actions.TestTriggerCommand.Execute(null);
        actions.Test.Selected = actions.Test.Options.Single(o => o.Trigger is null);
        actions.Test.Arguments = "user=Bo";
        await actions.Test.PreviewEffectsCommand.ExecuteAsync(null);
        Assert.Contains("Welcome Bo! (%triggerName%", actions.Test.Preview.Steps[0].Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task History_previews_a_runs_action_with_its_variables()
    {
        var action = new ActionDefinition { Name = "Count", SubActions = [Step("core.setArgument", ("name", "x"), ("value", "%user%!"))] };
        Profile.Profile.Actions.Add(action);
        Profile.NotifyChanged();
        await Engine.RunAsync(Profile.Snapshot.FindAction(action.Id)!, new Dictionary<string, object?> { ["user"] = "Ann" });
        var (window, vm) = Open();
        var history = Page<HistoryViewModel>(vm);
        vm.SelectedPage = history;
        history.SelectedRun = history.Runs.Single();
        Pump();
        var log = LogCount();

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PreviewRunButton");
        Assert.Equal("Preview with these variables", button.Content);
        button.Command!.Execute(null);
        await Until(() => history.Preview.IsOpen);
        Assert.Equal("%x% = \"Ann!\"", Assert.Single(history.Preview.Steps).Text);
        Assert.DoesNotContain("changed since", history.Preview.Summary);
        Save(window, "history-preview");

        // The action changed: the preview is about the action as it is now, and says so.
        action.SubActions.Add(Step("core.comment", ("text", "new")));
        Profile.NotifyChanged();
        await history.PreviewRunCommand.ExecuteAsync(null);
        Assert.Equal(2, history.Preview.Steps.Count);
        Assert.Contains("changed since that run", history.Preview.Summary);

        history.Preview.CloseCommand.Execute(null);
        Assert.Empty(history.Preview.Steps);
        Profile.Profile.Actions.Remove(action);
        Profile.NotifyChanged();
        await history.PreviewRunCommand.ExecuteAsync(null);
        Assert.False(history.Preview.IsOpen);
        Assert.Contains("deleted", history.Status);

        Assert.Single(Engine.History.Entries);
        Assert.Equal(log, LogCount());

        // Opening the window also loads emotes in the background, which may fail (and say so) at any time.
        int LogCount() => _host.Get<Cuebot.Core.Logging.AppLog>().Recent().Count(e => e.Source != "Emotes");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_preview_that_breaks_says_so_and_a_closed_one_stays_closed()
    {
        var vm = new EffectPreviewViewModel(null);
        await vm.ShowAsync(() => throw new InvalidOperationException("broken"));
        Assert.Equal("The preview could not be made: broken", vm.Problem);
        var showing = vm.ShowAsync(() => new PreviewRequest { Action = new ActionDefinition { SubActions = [Step("core.comment")] } });
        vm.Close();
        await showing;
        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Steps);
    }
}
