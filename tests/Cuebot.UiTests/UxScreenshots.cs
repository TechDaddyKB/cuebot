using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.Views;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>
/// Pictures of every page and tab for a look at the whole app: as a new user finds it ("new") and in use ("used"), as each
/// opens and with every card open. Run with CUEBOT_UX_SHOTS=(folder) to write them; skipped otherwise.
/// CUEBOT_UX_PART=1/3 takes only that third of the sections, so that several runs can share the work.
/// </summary>
public sealed class UxScreenshots
{
    [AvaloniaTheory]
    [InlineData("new")]
    [InlineData("used")]
    public async Task Write_every_page(string state)
    {
        var root = Environment.GetEnvironmentVariable("CUEBOT_UX_SHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(root), "Set CUEBOT_UX_SHOTS to a folder to write the pictures");
        var folder = Path.Combine(root!, state);
        Directory.CreateDirectory(folder);
        var data = Directory.CreateTempSubdirectory("cuebot-ux-").FullName;
        var host = AppHost.Create(new AppPaths(data));
        try
        {
            if (state == "used") DocsDemoData.Seed(host);
            if (state == "used") host.Settings.Settings.General.SimpleView = false; // as someone who had Cuebot before the simple view
            var vm = new MainWindowViewModel(host);
            var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
            window.Show();
            DocsScreenshots.Settle();
            if (state == "used")
            {
                DocsDemoData.Chat(host);
                DocsDemoData.RunSome(host);
                DocsScreenshots.Settle();
            }
            var part = (Environment.GetEnvironmentVariable("CUEBOT_UX_PART") ?? "1/1").Split('/').Select(int.Parse).ToArray();
            var texts = new StringBuilder();
            var number = 0;
            foreach (var (index, group) in vm.NavGroups.Index().Where(g => g.Index % part[1] == part[0] - 1))
            {
                number = index * 100;
                foreach (var page in group.Pages)
                {
                    vm.SelectedPage = page;
                    DocsScreenshots.Settle();
                    var tabs = Tabs(window);
                    if (tabs.Count == 0) Shoot($"{++number:000}-{DocsScreenshots.Slug(group.Label)}-{DocsScreenshots.Slug(page.Title)}", $"{group.Name} > {page.Title}");
                    foreach (var tab in tabs)
                    {
                        tab.IsSelected = true;
                        DocsScreenshots.Settle();
                        Shoot($"{++number:000}-{DocsScreenshots.Slug(group.Label)}-{DocsScreenshots.Slug(page.Title)}-{DocsScreenshots.Slug((string)tab.Header!)}",
                            $"{group.Name} > {page.Title} > {tab.Header}");
                    }
                }
            }

            // The editor with a new, empty action: where someone who has never made one starts.
            var actions = vm.Pages.OfType<ActionsViewModel>().Single();
            vm.SelectedPage = actions;
            actions.NewActionCommand.Execute(null);
            foreach (var graph in new[] { false, true })
            {
                actions.IsGraphView = graph;
                DocsScreenshots.Settle();
                TestApp.SaveFrame(window, Path.Combine(folder, $"editor-empty-{(graph ? "nodes" : "list")}.png"));
            }
            actions.IsGraphView = false;
            File.WriteAllText(Path.Combine(folder, $"texts-{part[0]}.md"), texts.ToString());
            window.Close();

            void Shoot(string name, string title)
            {
                TestApp.SaveFrame(window, Path.Combine(folder, name + ".png"));
                var before = CardPump.Cards(window).Where(c => c.IsEffectivelyVisible).ToList();
                if (before.Any(c => !c.IsExpanded))
                {
                    window.Height = 2400;
                    window.OpenCards();
                    DocsScreenshots.Settle();
                    TestApp.SaveFrame(window, Path.Combine(folder, name + "-open.png"));
                }
                texts.AppendLine($"\n## {title}").AppendLine($"Cards: {string.Join(" | ", before.Select(c => c.Title))}");
                var host = window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "PageHost");
                foreach (var text in host.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text!.Trim()).Distinct())
                    texts.AppendLine("- " + text.ReplaceLineEndings(" "));
                foreach (var card in before) card.IsExpanded = false;
                window.Height = 860;
                DocsScreenshots.Settle();
            }
        }
        finally
        {
            await host.DisposeAsync();
            Directory.Delete(data, recursive: true);
        }
    }

    private static List<TabItem> Tabs(Window window) =>
        window.GetVisualDescendants().OfType<TabControl>().FirstOrDefault()?.Items.OfType<TabItem>().Where(t => t.Header is string && t.IsVisible).ToList() ?? [];
}
