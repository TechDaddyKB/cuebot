using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Overlays;

namespace Cuebot.UiTests;

public sealed class OverlayStepEditorTests
{
    [AvaloniaFact]
    public async Task Choose_by_name_and_show_only_relevant_settings()
    {
        var dir = Directory.CreateTempSubdirectory();
        var app = Avalonia.Application.Current!;
        var theme = app.RequestedThemeVariant;
        var host = AppHost.Create(new AppPaths(dir.FullName));
        var store = host.Get<OverlayStore>();
        var page = store.Create("Starting soon");
        var title = OverlayLayerTypes.NewStatic("text", page);
        title.Name = "Welcome";
        store.Update(page.Id, o => o.Layers.Add(title));
        var profile = host.Get<ProfileService>();
        profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Welcome viewers",
            SubActions =
            [
                new() { Type = "overlays.layer", AfterMiss = AfterMiss.NextStep, Parameters = new() { ["layer"] = OverlayLive.Target(page.Id, title.Id, title.Name) } },
                new() { Type = "overlays.showOnce", Parameters = new() { ["overlay"] = page.Id.ToString(), ["text"] = "Welcome, %user%!" } },
                new() { Type = "overlays.stopOnce", Parameters = new() { ["overlay"] = page.Id.ToString() } },
            ],
        });
        profile.NotifyChanged();
        var vm = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = vm, Width = 1060, Height = 1020 };
        try
        {
            window.Show();
            var actions = vm.Pages.OfType<ActionsViewModel>().Single();
            vm.SelectedPage = actions;
            var action = actions.SelectedAction = actions.Actions.Single(a => a.Name == "Welcome viewers");
            foreach (var step in action.Steps.Items)
            {
                actions.SelectCommand.Execute(step);
                Dispatcher.UIThread.RunJobs();
                var picker = Assert.IsType<ChoiceParameterViewModel>(step.EditorParameters[0]);
                Assert.Contains("Starting soon", picker.SelectedOption!.Label);
                Assert.DoesNotContain(page.Id.ToString(), picker.SelectedOption.Label);
                Assert.Contains(window.GetVisualDescendants().OfType<ComboBox>(), c => c.IsEffectivelyVisible &&
                    c.SelectedItem is ChoiceOption option && option.Label == picker.SelectedOption.Label);
                if (step.Handler is LayerStep)
                {
                    foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                    {
                        app.RequestedThemeVariant = variant;
                        Dispatcher.UIThread.RunJobs();
                        var toggle = window.GetVisualDescendants().OfType<ToggleSwitch>().Single(t =>
                            t.IsEffectivelyVisible && AutomationProperties.GetName(t) == "Carry on if something is missing");
                        Assert.True(toggle.Focus(NavigationMethod.Tab));
                        Assert.True(toggle.IsChecked);
                        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                        Assert.Null(step.Definition.AfterMiss);
                        toggle.IsChecked = true;
                        Assert.Equal(AfterMiss.NextStep, step.Definition.AfterMiss);
                    }
                    Assert.Contains("Welcome", picker.SelectedOption.Label);
                    Assert.DoesNotContain(step.EditorParameters, p => p.Descriptor.Key == "text");
                    Assert.IsType<ChoiceParameterViewModel>(step.Parameters[1]).Selected = "Text";
                    Assert.Contains(step.EditorParameters, p => p.Descriptor.Key == "text");
                }
                if (step.Handler is ShowOnceStep)
                {
                    var kind = Assert.IsType<ChoiceParameterViewModel>(step.Parameters[1]);
                    kind.Selected = "Video";
                    Assert.True(step.EditorParameters.OfType<TextParameterViewModel>().Single(p => p.Descriptor.Key == "media").CanBrowse);
                    kind.Selected = "Text";
                }
                // Changing what the form shows keeps the keyboard where it was, and the list on screen in step.
                Dispatcher.UIThread.RunJobs();
                var chooser = Assert.IsType<ChoiceParameterViewModel>(step.Parameters[1]);
                var box = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.DataContext == chooser);
                Assert.True(box.Focus(NavigationMethod.Tab));
                var was = chooser.Selected;
                foreach (var choice in chooser.Choices.Append(was))
                {
                    chooser.Selected = choice;
                    Dispatcher.UIThread.RunJobs();
                    Assert.Same(box, window.FocusManager!.GetFocusedElement());
                    Assert.Equal(step.EditorParameters.Select(p => p.Descriptor.Key), box.FindAncestorOfType<ItemsControl>()!
                        .GetRealizedContainers().Select(c => ((ParameterViewModel)c.DataContext!).Descriptor.Key));
                }
                if (Environment.GetEnvironmentVariable("CUEBOT_OVERLAY_SHOTS") is not { Length: > 0 } shots) continue;
                Directory.CreateDirectory(shots);
                foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                {
                    app.RequestedThemeVariant = variant;
                    Dispatcher.UIThread.RunJobs();
                    TestApp.SaveFrame(window, Path.Combine(shots, $"{step.Definition.Type}-{variant.Key}.png"));
                }
            }
        }
        finally
        {
            app.RequestedThemeVariant = theme;
            window.Close();
            await host.DisposeAsync();
            dir.Delete(true);
        }
    }
}
