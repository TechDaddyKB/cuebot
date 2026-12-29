using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Graph;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;

namespace Cuebot.UiTests;

/// <summary>
/// Making a first action from nothing with only what is on the screen: every step is a real click on a button that says
/// what it does, in the list and on the flowchart, at a normal and at the smallest window.
/// </summary>
public sealed class ActionFromNothingTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-nothing-").FullName;
    private readonly AppHost _host;

    public ActionFromNothingTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private (MainWindow Window, ActionsViewModel Actions) Open(double width = 1360, double height = 860)
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;
        CardPump.Pump();
        return (window, actions);
    }

    /// <summary>Clicks the middle of a control, which must be what is really there.</summary>
    private static void Click(Window window, Control control)
    {
        Assert.True(control.IsEffectivelyVisible && control.IsEffectivelyEnabled, $"{control} cannot be clicked");
        control.BringIntoView();
        CardPump.Pump();
        var (at, hit) = Middle();
        // A hit is looked up in the last drawn frame, and the layout can be newer than that. What really covers it, stays.
        for (var i = 0; i < 5 && !IsHit(); i++)
        {
            CardPump.Pump();
            (at, hit) = Middle();
        }
        Assert.True(IsHit(), $"{control} is covered by {hit} at {at}, inside {string.Join(" < ", (hit?.GetVisualAncestors() ?? []).Select(v => $"{v.GetType().Name} {(v as Control)?.Name}".Trim()))}");
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        CardPump.Pump();

        (Point At, Visual? Hit) Middle()
        {
            var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
            return (middle, window.InputHitTest(middle) as Visual);
        }

        bool IsHit() => hit is not null && (hit == control || control.IsVisualAncestorOf(hit));
    }

    private static Button Button(Window window, string text) => window.GetVisualDescendants().OfType<Button>()
        .First(b => b.IsEffectivelyVisible && (Equals(b.Content, text) || AutomationProperties.GetName(b) == text
                                               || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));

    private static FlowGraphControl Graph(Window window) => window.GetVisualDescendants().OfType<FlowGraphControl>().Single();

    /// <summary>All of it is on screen: inside the window and everything that scrolls around it.</summary>
    private static bool Inside(Window window, Control control) =>
        control.GetVisualAncestors().OfType<ScrollViewer>().Cast<Visual>().Append(window).All(around =>
            new Rect(around.Bounds.Size).Inflate(1).Contains(new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(around)!.Value)));

    private static void ClickWorld(Window window, Point world)
    {
        var graph = Graph(window);
        var at = graph.TranslatePoint(graph.View.Transform(world), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        CardPump.Pump();
    }

    [AvaloniaTheory]
    [InlineData(false, 1360, 860)]
    [InlineData(true, 1360, 860)]
    [InlineData(false, 960, 600)]
    [InlineData(true, 960, 600)]
    public void A_follow_sound_takes_three_clicks_and_a_file(bool flowchart, double width, double height)
    {
        var (window, actions) = Open(width, height);
        actions.IsGraphView = flowchart;
        Click(window, Button(window, "New action"));
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ActionName").IsFocused);
        window.KeyTextInput("Follow sound");
        TestApp.SaveFrame(window, Shot($"from-nothing-{(flowchart ? "nodes" : "list")}-{width}-1"));

        Click(window, Button(window, "Twitch follow"));
        TestApp.SaveFrame(window, Shot($"from-nothing-{(flowchart ? "nodes" : "list")}-{width}-2"));
        Click(window, Button(window, "Play a sound"));
        TestApp.SaveFrame(window, Shot($"from-nothing-{(flowchart ? "nodes" : "list")}-{width}-3"));

        var made = _host.Get<ProfileService>().Profile.Actions.Single(a => a.Name == "Follow sound");
        Assert.Equal("twitch.follow", Assert.Single(made.Triggers).Type);
        Assert.Equal("audio.playSound", Assert.Single(made.SubActions).Type);

        // The step's own settings are right there, in both views: the file can be typed without going anywhere else.
        var hint = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == "Choose a file first.");
        Assert.True(Inside(window, Button(window, "Browse…")), "the Browse button has to be scrolled to");
        if (flowchart)
        {
            var graph = Graph(window);
            var box = graph.Graph.Nodes.Single(n => n.Kind == GraphNodeKind.Step).Bounds.TransformToAABB(graph.View);
            Assert.True(new Rect(graph.Bounds.Size).Contains(box), $"the new box is at {box}, outside {graph.Bounds.Size}");
        }
        var file = window.GetVisualDescendants().OfType<TextBox>()
            .First(t => t.IsEffectivelyVisible && t.DataContext is ParameterViewModel { Descriptor.Key: "file" });
        Click(window, file);
        window.KeyTextInput("/sounds/bell.wav");
        CardPump.Pump();
        Assert.Equal("/sounds/bell.wav", made.SubActions[0].Parameters["file"]);
        Assert.False(hint.IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "2. What should it do?");
        window.Close();
    }

    [AvaloniaFact]
    public void The_flowchart_builds_an_action_with_its_own_buttons_and_labelled_plus()
    {
        var (window, actions) = Open();
        actions.IsGraphView = true;
        actions.NewActionCommand.Execute(null);
        CardPump.Pump();
        var action = actions.SelectedAction!;

        void Pick(string typeId)
        {
            Assert.True(actions.Picker.IsOpen);
            actions.Picker.Selected = actions.Picker.Options.First(o => o.Payload is ISubActionHandler h && h.TypeId == typeId || o.Payload is ITriggerType t && t.TypeId == typeId);
            Click(window, Button(window, "Add"));
        }

        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "GraphAddTrigger"));
        Pick("twitch.raid");
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "GraphAddStep"));
        Pick("core.delay");

        // The words beside the last "+" are part of it.
        var last = Graph(window).Graph.Nodes.Single(n => n.Kind == GraphNodeKind.Step).Ports.Single(p => p.Kind == GraphPortKind.Next);
        ClickWorld(window, FlowGraphControl.AddButtonBounds(last).Center + new Point(20, 0));
        Pick("chat.send");
        var root = Graph(window).Graph.Nodes.Single(n => n.Kind == GraphNodeKind.Entry).Ports.Single(p => p.Kind == GraphPortKind.AddTrigger);
        ClickWorld(window, FlowGraphControl.AddButtonBounds(root).Center + new Point(20, 0));
        Pick("twitch.follow");

        Assert.Equal(["core.delay", "chat.send"], action.Definition.SubActions.Select(s => s.Type));
        Assert.Equal(["twitch.raid", "twitch.follow"], action.Definition.Triggers.Select(t => t.Type));
        TestApp.SaveFrame(window, Shot("from-nothing-nodes-buttons"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_flowchart_works_from_the_keyboard_and_says_what_is_selected()
    {
        var (window, actions) = Open();
        actions.IsGraphView = true;
        actions.NewActionCommand.Execute(null);
        CardPump.Pump();
        var action = actions.SelectedAction!;
        Click(window, Button(window, "Twitch follow"));
        Click(window, Button(window, "Send a chat message"));
        action.Selected = null;
        var graph = Graph(window);
        graph.Focus();
        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            CardPump.Pump();
        }

        Press(PhysicalKey.ArrowUp);
        Assert.Same(action.Triggers[0], action.Selected);
        Assert.Contains("Follow, trigger", AutomationProperties.GetName(graph));
        Press(PhysicalKey.ArrowDown);
        Assert.Null(action.Selected);
        Press(PhysicalKey.ArrowDown);
        Assert.Same(action.Steps.Items[0], action.Selected);
        Assert.Contains("step 1 of 1", AutomationProperties.GetName(graph));
        Press(PhysicalKey.Enter);
        var focused = Assert.IsAssignableFrom<Visual>(window.FocusManager!.GetFocusedElement());
        Assert.Contains(focused.GetVisualAncestors(), v => v is Control { Name: "GraphDetails" });
        window.Close();
    }

    [AvaloniaFact]
    public async Task Running_an_empty_action_says_why_nothing_happens()
    {
        var (window, actions) = Open();
        actions.NewActionCommand.Execute(null);
        await actions.RunActionCommand.ExecuteAsync(null);
        Assert.Contains("no steps yet", actions.LastRunResult);
        window.Close();
    }

    [AvaloniaFact]
    public void Every_quick_choice_exists()
    {
        var (window, actions) = Open();
        Assert.Equal(5, actions.QuickTriggers.Count);
        Assert.Equal(5, actions.QuickSteps.Count);
        Assert.All(actions.QuickTriggers.Concat(actions.QuickSteps), c => Assert.NotEqual("", c.Description));
        window.Close();
    }

    private static string Shot(string name)
    {
        var folder = Environment.GetEnvironmentVariable("CUEBOT_UX_SHOTS") is { Length: > 0 } root ? root : Path.Combine(Path.GetTempPath(), "cuebot-ui-frames");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name + ".png");
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, recursive: true);
    }
}
