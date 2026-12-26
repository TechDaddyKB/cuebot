using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>
/// The simple view keeps pages and cards most streamers never need behind "Show more". Nothing may be lost by it: people
/// who already used Cuebot see everything, and everything hidden can be found, opened and brought back for good.
/// </summary>
public sealed class SimpleViewTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-simple-").FullName;
    private AppHost? _host;

    private AppHost Host => _host ??= AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) Open(double width = 1360, double height = 860)
    {
        var vm = new MainWindowViewModel(Host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        CardPump.Pump();
        return (window, vm);
    }

    private static void Go(MainWindowViewModel vm, string title)
    {
        vm.SelectedPage = vm.Pages.Single(p => p.Title == title);
        CardPump.Pump();
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    /// <summary>A real click with the mouse, on what is really there.</summary>
    private static void Click(Window window, Control control)
    {
        Assert.True(control.IsEffectivelyVisible && control.IsEffectivelyEnabled, $"{control} cannot be clicked");
        control.BringIntoView();
        CardPump.Pump();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(); // what is hit is what was last drawn, so draw the scrolled page first
        CardPump.Pump();
        var at = control.TranslatePoint(new Point(Math.Min(control.Bounds.Width / 2, 60), control.Bounds.Height / 2), window)!.Value;
        var hit = window.InputHitTest(at) as Visual;
        Assert.True(hit is not null && (hit == control || control.IsVisualAncestorOf(hit)), $"{control} is covered by {hit} at {at}");
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        CardPump.Pump();
    }

    private static string[] Shown(Window window) => Named<ListBox>(window, "SectionPages").GetVisualDescendants().OfType<ListBoxItem>()
        .Where(i => i.IsEffectivelyVisible && i.DataContext is PageViewModel).OrderBy(i => i.Bounds.Top).Select(i => ((PageViewModel)i.DataContext!).Title).ToArray();

    private static string[] ShownCards(Window window) =>
        CardPump.Cards(window).Where(c => c.IsEffectivelyVisible).Select(c => c.CardId!).ToArray();

    // ---- Who gets it -----------------------------------------------------------------------------------------------

    private bool? ViewAfter(string? file, string content = "{}")
    {
        var dir = Path.Combine(_dataDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        if (file is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, file))!);
            File.WriteAllText(Path.Combine(dir, file), content);
        }
        var first = new AppSettingsStore(new AppPaths(dir)).Settings.General.SimpleView;
        File.WriteAllText(Path.Combine(dir, "actions.json"), "{}");   // Cuebot was used
        Assert.Equal(first, new AppSettingsStore(new AppPaths(dir)).Settings.General.SimpleView);
        return first;
    }

    [Fact]
    public void Only_a_new_install_starts_simple_and_the_choice_is_kept()
    {
        Assert.True(ViewAfter(null));
        Assert.True(ViewAfter("logs/cuebot.log", "started"));
        // Anything saved by an earlier version means somebody knows their way around the full view.
        Assert.False(ViewAfter("app.json", """{"General":{"CompactDensity":true}}"""));
        Assert.False(ViewAfter("app.json", "not json at all"));
        Assert.False(ViewAfter("commands.json"));
        Assert.False(ViewAfter("profiles/abc/actions.json"));
        Assert.True(ViewAfter("app.json", """{"General":{"SimpleView":true}}"""));
        Assert.False(ViewAfter("app.json", """{"General":{"SimpleView":false}}"""));
    }

    [AvaloniaFact]
    public void An_existing_install_shows_every_page_and_card()
    {
        File.WriteAllText(Path.Combine(_dataDir, "app.json"), "{}");
        var (window, vm) = Open();
        Assert.True(vm.ShowsEverything);
        foreach (var group in vm.NavGroups)
        {
            vm.SelectGroupCommand.Execute(group);
            CardPump.Pump();
            Assert.Equal(group.Pages.Select(p => p.Title), Shown(window));
            Assert.False(Named<Button>(window, "MorePages").IsEffectivelyVisible);
        }
        foreach (var page in vm.Pages)
        {
            Go(vm, page.Title);
            Assert.All(CardPump.Cards(window), c => Assert.False(c.IsTucked, c.CardId));
            Assert.False(Named<Button>(window, "MoreCardsButton").IsEffectivelyVisible, page.Title);
        }
        window.Close();
    }

    // ---- Pages -----------------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void The_button_for_more_pages_goes_when_there_are_none_left()
    {
        var (window, vm) = Open();
        Go(vm, "Twitch");
        var more = Named<Button>(window, "MorePages");
        Assert.True(more.IsEffectivelyVisible);
        Go(vm, "Servers");   // the only page put away here, opened through search or a link
        Go(vm, "Twitch");
        Assert.Contains("Servers", Shown(window));
        Assert.False(more.IsEffectivelyVisible, $"{more.Content}");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1360, 860)]
    [InlineData(960, 600)]
    public void More_pages_are_one_click_away_and_stay(double width, double height)
    {
        var (window, vm) = Open(width, height);
        var section = vm.NavGroups.Single(g => g.Name == "Automation");
        vm.SelectGroupCommand.Execute(section);
        CardPump.Pump();
        Assert.Equal(["Actions"], Shown(window));
        var more = Named<Button>(window, "MorePages");
        Assert.Equal("Show 4 more", more.Content);
        Click(window, more);
        Assert.Equal(["Actions", "Queues", "Variables", "Watchers", "Scripting"], Shown(window));
        Assert.Equal("Actions", vm.SelectedPage.Title);
        Assert.Equal("Show fewer", more.Content);
        window.Close();

        // The next start still shows them.
        Assert.Contains("Automation", new AppSettingsStore(new AppPaths(_dataDir)).Settings.General.MorePages);
        (window, vm) = Open(width, height);
        section = vm.NavGroups.Single(g => g.Name == "Automation");
        vm.SelectGroupCommand.Execute(section);
        CardPump.Pump();
        Assert.Equal(5, Shown(window).Length);

        // Folding them keeps the page that is open.
        Go(vm, "Variables");
        Click(window, Named<Button>(window, "MorePages"));
        Assert.Equal(["Actions", "Variables"], Shown(window));
        Assert.Equal("Variables", vm.SelectedPage.Title);
        Assert.Same(vm.SelectedPage, Named<ListBox>(window, "SectionPages").SelectedItem);
        window.Close();
    }

    [AvaloniaFact]
    public void A_page_gone_to_by_name_shows_in_the_list()
    {
        var (window, vm) = Open();
        Assert.True(vm.JumpTo("Scripting"));
        CardPump.Pump();
        Assert.Equal(["Actions", "Scripting"], Shown(window));
        Assert.Same(vm.SelectedPage, Named<ListBox>(window, "SectionPages").SelectedItem);
        window.Close();
    }

    [AvaloniaFact]
    public void The_box_under_the_list_and_the_one_in_Settings_are_one_choice()
    {
        var (window, vm) = Open();
        vm.SelectGroupCommand.Execute(vm.NavGroups.Single(g => g.Name == "Automation"));
        CardPump.Pump();
        var box = Named<CheckBox>(window, "ShowEverything");
        Assert.False(box.IsChecked);
        Click(window, box);
        Assert.Equal(5, Shown(window).Length);
        Assert.True(vm.Settings.ShowsEverything);
        Assert.False(new AppSettingsStore(new AppPaths(_dataDir)).Settings.General.SimpleView);

        vm.Settings.ShowsEverything = false;
        CardPump.Pump();
        Assert.False(box.IsChecked);
        Assert.Equal(["Actions"], Shown(window));
        Assert.True(new AppSettingsStore(new AppPaths(_dataDir)).Settings.General.SimpleView);
        window.Close();
    }

    // ---- Cards -----------------------------------------------------------------------------------------------------

    [AvaloniaTheory]
    [InlineData(1360, 860)]
    [InlineData(960, 600)]
    public void More_settings_are_one_click_away_and_one_that_was_used_stays(double width, double height)
    {
        var (window, vm) = Open(width, height);
        Go(vm, "Scripting");
        Go(vm, "Kick");
        Assert.DoesNotContain("kick.events", ShownCards(window));
        var more = Named<Button>(window, "MoreCardsButton");
        Assert.Equal("Show 1 more setting", more.Content);
        Click(window, more);
        Assert.Contains("kick.events", ShownCards(window));
        Assert.Equal("Show fewer settings", more.Content);
        Click(window, more);
        Assert.DoesNotContain("kick.events", ShownCards(window));

        // Opened once, it belongs to the page from then on, also when it is folded and after a restart.
        Click(window, more);
        var card = CardPump.Card(window, "kick.events");
        Click(window, card.Header!);
        Assert.True(card.IsExpanded);
        Click(window, card.Header!);
        Go(vm, "Chat");
        Go(vm, "Kick");
        Assert.Contains("kick.events", ShownCards(window));
        window.Close();
        Assert.Contains("kick.events", new AppSettingsStore(new AppPaths(_dataDir)).Settings.Cards.Used);
    }

    [AvaloniaFact]
    public void A_card_in_trouble_or_in_use_is_never_hidden()
    {
        var host = new CardHost(isExtra: _ => true) { IsSimple = true };
        var panel = new StackPanel();
        CollapsibleCard.SetHost(panel, host);
        var quiet = new CollapsibleCard { CardId = "quiet", Title = "Quiet" };
        var broken = new CollapsibleCard { CardId = "broken", Title = "Broken", Problem = "The key was refused" };
        var busy = new CollapsibleCard { CardId = "busy", Title = "Busy", IsBusy = true };
        var connected = new CollapsibleCard { CardId = "connected", Title = "Connected", State = "Connected" };
        var absent = new CollapsibleCard { CardId = "absent", Title = "Not on this computer", IsVisible = false };
        panel.Children.AddRange([quiet, broken, busy, connected, absent]);
        var window = new Window { Content = panel };
        window.Show();
        CardPump.Pump();
        Assert.False(quiet.IsVisible);
        Assert.True(broken.IsVisible);
        Assert.True(busy.IsVisible);
        Assert.True(connected.IsVisible);
        Assert.False(absent.IsVisible);

        quiet.Problem = "The key was refused";
        CardPump.Pump();
        Assert.True(quiet.IsVisible);
        quiet.Problem = null;
        CardPump.Pump();
        Assert.True(quiet.IsVisible);   // it does not vanish while the streamer looks at it

        // What the page itself hides stays hidden, whatever the view.
        host.ShowsExtras = true;
        CardPump.Pump();
        Assert.False(absent.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void Everything_hidden_can_be_found_by_its_name()
    {
        // The full view tells which cards this computer has.
        var (window, vm) = Open();
        vm.ShowsEverything = true;
        var extras = vm.Cards.Where(c => c.IsExtra).ToList();
        Assert.True(extras.Count > 30, $"{extras.Count} extra cards");
        var here = new HashSet<string>();
        foreach (var entry in extras)
        {
            vm.ShowCard(entry.Id);
            CardPump.Pump();
            if (CardPump.Card(window, entry.Id).IsEffectivelyVisible) here.Add(entry.Id);
        }
        Assert.True(here.Count > 25, $"{here.Count} of them here");

        vm.ShowsEverything = false;
        foreach (var entry in extras)
        {
            Go(vm, "Dashboard");
            Assert.True(vm.JumpTo(entry.JumpText), entry.JumpText);
            CardPump.Pump();
            var card = CardPump.Card(window, entry.Id);
            Assert.True(card.IsEffectivelyVisible == here.Contains(entry.Id), entry.JumpText);
            Assert.True(card.IsExpanded, entry.JumpText);
        }
        window.Close();
    }

    [AvaloniaFact]
    public void The_simple_view_leaves_something_on_every_page_and_names_only_what_exists()
    {
        var (window, vm) = Open();
        Assert.All(CardCatalog.ExtraIds, id => Assert.Contains(vm.Cards, c => c.Id == id));
        foreach (var page in vm.Cards.GroupBy(c => c.Page)) Assert.True(page.Any(c => !c.IsExtra), $"{page.Key} would be empty");
        foreach (var section in MainWindowViewModel.NavLayout)
        {
            Assert.All(section.Titles.Concat(section.Extras), t => Assert.Contains(vm.Pages, p => p.Title == t));
            Assert.All(section.Extras, t => Assert.Contains(t, section.Titles));
            Assert.True(section.Titles.Except(section.Extras).Any(), section.Name);
        }
        window.Close();
    }

    // ---- Finding things --------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Every_link_under_a_section_goes_where_it_says()
    {
        var (window, vm) = Open(960, 600);
        var links = 0;
        foreach (var group in vm.NavGroups.Where(g => g.HasSeeAlso))
            foreach (var link in group.SeeAlso)
            {
                vm.SelectGroupCommand.Execute(group);
                CardPump.Pump();
                Click(window, Named<ItemsControl>(window, "SeeAlso").GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter == link));
                Assert.Equal(link.Page, vm.SelectedPage.Title);
                if (link.Card is { } id) Assert.True(CardPump.Card(window, id) is { IsEffectivelyVisible: true, IsExpanded: true }, link.Text);
                links++;
            }
        Assert.True(links >= 8, $"{links} links");
        window.Close();
    }

    [AvaloniaFact]
    public void The_jump_box_knows_old_names_and_everyday_words()
    {
        var (window, vm) = Open();
        Assert.All(PageSearch.Pages, title => Assert.Contains(vm.Pages, p => p.Title == title));
        foreach (var (now, before) in PageSearch.Former)
        {
            Go(vm, "Dashboard");
            Assert.True(vm.JumpTo(before.ToLowerInvariant()), before);
            Assert.Equal(now, vm.SelectedPage.Title);
        }
        var jump = Named<AutoCompleteBox>(window, "Jump");
        foreach (var (typed, page) in new[]
                 {
                     ("tts", "Text to Speech"), ("spotify", "Music"), ("play a sound", "Actions"), ("browser source", OverlaysViewModel.PageTitle),
                     ("raffle", "Giveaways & Store"), ("pairing", "Servers"), ("death counter", "Variables"),
                 })
        {
            Go(vm, "Dashboard");
            vm.ShortcutCommands["jump"].Execute(null);
            CardPump.Pump();
            window.KeyTextInput(typed);
            CardPump.Pump();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            CardPump.Pump();
            Assert.True(vm.SelectedPage.Title == page, $"{typed} went to {vm.SelectedPage.Title}");
        }
        Assert.NotNull(jump.ItemFilter);
        Assert.False(vm.JumpTo("no such thing"));
        window.Close();
    }
}
