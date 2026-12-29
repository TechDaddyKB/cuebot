using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Automation;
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
/// Every button and switch says what it does to a screen reader (U6), and things that are on or off have one kind of
/// switch (U3).
/// </summary>
public sealed partial class AccessibleNamesTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-names-").FullName;
    private readonly AppHost _host;

    public AccessibleNamesTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    [GeneratedRegex(@"[\p{L}\p{Nd}]")]
    private static partial Regex Words();

    private static bool HasWords(string? text) => text is not null && Words().IsMatch(text);

    /// <summary>The page's own buttons, switches, check boxes and radio buttons that a screen reader would not name.</summary>
    private static IEnumerable<string> Nameless(Avalonia.Visual root)
    {
        foreach (var button in root.GetVisualDescendants().OfType<Button>())
        {
            // Parts of another control (a number box's arrows, a drop-down's own button) are that control's.
            if (button.TemplatedParent is not null and not Cuebot.App.Controls.CollapsibleCard) continue;
            if (!button.IsEffectivelyVisible || HasWords(AutomationProperties.GetName(button))) continue;
            if (HasWords(button.Content as string)) continue;
            // A button made of an icon and words is read by its words; one with only an icon or a sign has none.
            if (button.GetVisualDescendants().OfType<TextBlock>().Any(t => HasWords(t.Text ?? string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []))
                                                                           && t.FindAncestorOfType<Button>() == button && button is not ToggleSwitch)) continue;
            if (button is ToggleSwitch && HasWords(button.Content?.ToString())) continue;
            yield return $"{button.GetType().Name} {button.Name} \"{button.Content}\" ({ToolTip.GetTip(button)})";
        }
    }

    [AvaloniaFact]
    public void Every_button_on_every_page_has_a_name()
    {
        DocsDemoData.Seed(_host);
        DocsDemoData.Chat(_host);
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1760, Height = 1000 };
        window.Show();
        CardPump.Pump();
        var problems = new SortedSet<string>();
        var count = 0;
        var rows = 0;
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            CardPump.Pump();
            Open(page);
            var tabs = window.GetVisualDescendants().OfType<TabControl>().FirstOrDefault()?.Items.OfType<TabItem>().Where(t => t.IsVisible).ToList() ?? [];
            foreach (var tab in tabs.Count == 0 ? [null] : tabs.Cast<TabItem?>())
            {
                if (tab is not null) tab.IsSelected = true;
                window.OpenCards();
                foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
                CardPump.Pump();
                count += window.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible);
                foreach (var problem in Nameless(window)) problems.Add($"{page.Title}/{tab?.Header}: {problem}");
                // A list row is named by the words in it, not by its data object ("Cuebot.App.ViewModels...").
                foreach (var row in window.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible && r.Content is not (null or string)))
                {
                    rows++;
                    var name = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(row).GetName();
                    if (!HasWords(name) || name.Contains("ViewModel", StringComparison.Ordinal) || name.Contains(" { ", StringComparison.Ordinal))
                        problems.Add($"{page.Title}/{tab?.Header}: row \"{name}\"");
                }
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(count > 1000, $"only {count} buttons");
        Assert.True(rows > 100, $"only {rows} rows");
        window.Close();

        // Editors that only show once something is picked.
        void Open(PageViewModel page)
        {
            switch (page)
            {
                case ActionsViewModel actions:
                    actions.SelectedAction = actions.Actions.Single(a => a.Name == "Welcome raiders");
                    actions.SelectedAction.Selected = actions.SelectedAction.Steps.Items.First();
                    break;
                case CommandsViewModel commands:
                    commands.SelectCommand.Execute(commands.Groups.SelectMany(g => g.Commands).First());
                    break;
            }
            CardPump.Pump();
        }
    }

    /// <summary>The markup of every view, so rows, dialogs and editors the walk does not bring up are checked too.</summary>
    [Fact]
    public void Every_button_in_the_markup_has_a_name()
    {
        string[] kinds = ["Button", "ToggleButton", "RepeatButton", "DropDownButton", "SplitButton", "ToggleSwitch", "CheckBox", "RadioButton"];
        var problems = new List<string>();
        var checkedCount = 0;
        foreach (var (file, root) in Views())
            foreach (var e in root.Descendants().Where(e => kinds.Contains(e.Name.LocalName)))
            {
                checkedCount++;
                if (e.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.Name") || e.Elements().Any(c => c.Name.LocalName == "AutomationProperties.Name")) continue;
                var content = e.Attribute("Content")?.Value;
                // A binding is words ("Learn", "Mute"), except the group arrow's, which the walk above catches.
                if (content is not null && content.StartsWith('{') || HasWords(content)) continue;
                if (e.Descendants().Where(d => d.Name.LocalName is "TextBlock" or "Run" or "AccessText").Any(d => HasWords(d.Attribute("Text")?.Value) || HasWords(d.Value))) continue;
                problems.Add($"{file}: {e.Name.LocalName} {string.Join(" ", e.Attributes().Take(3))}");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(checkedCount > 700, $"only {checkedCount}");
    }

    /// <summary>A coloured dot always stands beside words that say the same.</summary>
    [Fact]
    public void Every_status_dot_stands_beside_words()
    {
        var problems = new List<string>();
        foreach (var (file, root) in Views())
            foreach (var dot in root.Descendants().Where(e => e.Name.LocalName == "Ellipse" && (e.Attribute("Classes")?.Value.Split(' ').Contains("status") ?? false)))
            {
                var row = dot.Parent!;
                var words = row.DescendantsAndSelf().Where(e => e.Name.LocalName is "TextBlock" or "Run").SelectMany(e => e.Attributes("Text")).Select(a => a.Value)
                    .Any(t => t.Contains("State", StringComparison.Ordinal) || t.Contains("Status", StringComparison.Ordinal) || t.Contains("Availability", StringComparison.Ordinal)
                              || t.Contains("Failed", StringComparison.Ordinal) || t is "{Binding LastRun}" or "{Binding Problems}" or "{Binding Connections}" or "{Binding Text}");
                // The top bar's small chips have no room: the name and the tooltip say it.
                var named = dot.Ancestors().Any(a => a.Elements().Any(e => e.Name.LocalName == "AutomationProperties.Name" && e.Descendants().Any(b => b.Attribute("Path")?.Value == "State")));
                if (!words && !named) problems.Add($"{file}: {dot} in {row.Name.LocalName}");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>U3: what is on or off in a list or an editor has a switch; check boxes are for options and for picking several.</summary>
    [Fact]
    public void On_and_off_is_a_switch()
    {
        var problems = new List<string>();
        foreach (var (file, root) in Views())
            foreach (var e in root.Descendants().Where(e => e.Name.LocalName == "CheckBox"))
            {
                var on = e.Attribute("IsChecked")?.Value;
                var text = e.Attribute("Content")?.Value;
                if (text == "Enabled" || on is "{Binding Enabled}" or "{Binding IsEnabled}" && text is null && !IsOption(file, e)) problems.Add($"{file}: {e}");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));

        static bool IsOption(string file, XElement e) =>
            e.Attribute("IsThreeState") is not null                                   // a whole group of commands: on, off or mixed
            || e.Attributes().Any(a => a.Value.Contains("'Allow: {0}'"));             // which of several texts may be picked
    }

    [AvaloniaFact]
    public void A_disabled_action_says_Off_in_the_list()
    {
        DocsDemoData.Seed(_host);
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;
        CardPump.Pump();
        var action = actions.Actions.First(a => a.Enabled);
        bool Badge() => window.GetVisualDescendants().OfType<Border>()
            .Any(b => b.Classes.Contains("offBadge") && b.DataContext == action && b.IsEffectivelyVisible && b.Child is TextBlock { Text: "Off" });
        Assert.False(Badge());
        action.Enabled = false;
        CardPump.Pump();
        Assert.True(Badge());
        action.Enabled = true;
        CardPump.Pump();
        Assert.False(Badge());
        window.Close();
    }

    private static IEnumerable<(string File, XElement Root)> Views()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
        var app = Path.Combine(dir!.FullName, "src", "Cuebot.App");
        var files = new[] { "Views", "Controls" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(app, d), "*.axaml", SearchOption.AllDirectories)).ToList();
        Assert.True(files.Count > 75, $"only {files.Count} views");
        foreach (var file in files) yield return (Path.GetRelativePath(app, file), XDocument.Load(file).Root!);
    }
}
