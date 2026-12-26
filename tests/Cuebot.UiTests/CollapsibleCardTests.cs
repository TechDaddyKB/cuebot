using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Assistant;
using Cuebot.App.Views;
using Cuebot.Assistant;
using Cuebot.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests;

/// <summary>Cards that fold into their header (docs/design/REVIEW_FOLLOWUP_PLAN.md, U7), on every page of the real app.</summary>
public sealed class CollapsibleCardTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-cards-").FullName;
    private readonly SwitchableProvider _ai = new();
    private AppHost _host;

    public CollapsibleCardTests() => _host = NewHost();

    private AppHost NewHost() => AppHost.Create(new AppPaths(_dataDir), overrides: services => services.AddSingleton<IAssistantProvider>(_ai));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    /// <summary>An AI that is ready or not as the test says.</summary>
    private sealed class SwitchableProvider : IAssistantProvider
    {
        public bool Ready { get; set; }
        public string Id => "switchable";
        public string Name => "Test AI";
        public AssistantProviderKind Kind => AssistantProviderKind.ApiKey;

        public Task<AssistantProviderStatus> GetStatusAsync(CancellationToken ct = default) =>
            Task.FromResult(Ready ? AssistantProviderStatus.Available("ready") : AssistantProviderStatus.Unavailable("Add an API key."));

        public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(["one"]);
        public IAssistantSession StartSession(AssistantContext context) => throw new NotSupportedException();
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) Open(double width = 1360, double height = 860)
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static void Pump() => CardPump.Pump();

    private static void PumpUntil(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Pump();
            Thread.Sleep(5);
        }
        Assert.True(condition(), what);
    }

    private static T Page<T>(MainWindowViewModel vm) where T : PageViewModel => vm.Pages.OfType<T>().Single();

    private static void Go(MainWindowViewModel vm, string title)
    {
        vm.SelectedPage = vm.Pages.Single(p => p.Title == title);
        Pump();
    }

    private static ContentControl PageHost(Window window) => window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "PageHost");

    private static Button Named(Window window, string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);

    private static void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Pump();
    }

    /// <summary>Every page, and every tab of a page that has tabs.</summary>
    private static IEnumerable<(PageViewModel Page, string Tab)> Walk(Window window, MainWindowViewModel vm)
    {
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            Pump();
            var tabs = PageHost(window).GetVisualDescendants().OfType<TabControl>().FirstOrDefault()?.Items.OfType<TabItem>()
                .Where(t => t.Header is string && t.IsVisible).ToList() ?? [];
            if (tabs.Count == 0) yield return (page, "");
            foreach (var tab in tabs)
            {
                tab.IsSelected = true;
                Pump();
                yield return (page, (string)tab.Header!);
            }
        }
    }

    // ---- Every page ----------------------------------------------------------------------------------------------

    /// <summary>Cards with a title that do not fold, and why: alone on their page or tab, an editor, or a pane.</summary>
    private static readonly HashSet<string> LeftOpen =
    [
        "Dashboard/Events", "Dashboard/Log",   // tiles and lists to look at
        "Chat Commands",   // the list, and the templates or the editor beside it
        "Chat/Chatter", "Chat/Mod log", "Chat/Held", "Chat/Mod tools", "Text to Speech/Overview", "Donations",   // panes side by side, one of them picked from a list
        "Actions/Steps", "Actions/Flowchart", "Timers",   // editors
        "Text to Speech/Filters", "Text to Speech/Events",   // the editor of the one picked from a list, beside its list
    ];

    /// <summary>What a page needs first: open until it is signed in to or connected, and folded from then on.</summary>
    private static readonly HashSet<string> OpenUntilSetUp = ["twitch.sign-in", "youtube.accounts", "kick.sign-in", "rumble.connection", "obs.connection"];

    /// <summary>The one card its tab is about.</summary>
    private static readonly HashSet<string> OpenAlways = ["settings.profiles", "support.report"];

    [AvaloniaFact]
    public void Every_page_of_several_cards_starts_with_them_folded()
    {
        DocsDemoData.Seed(_host);   // so that editors and lists have something to show
        var (window, vm) = Open();
        var seen = new Dictionary<string, CardEntry>();
        var problems = new List<string>();
        var several = new HashSet<string>();
        foreach (var (page, tab) in Walk(window, vm))
        {
            var where = tab.Length == 0 ? page.Title : $"{page.Title}/{tab}";
            var host = PageHost(window);
            foreach (var card in CardPump.Cards(host))
            {
                if (string.IsNullOrEmpty(card.CardId) || string.IsNullOrEmpty(card.Title)) problems.Add($"{where}: a card without an id or title");
                // The Dashboard's tabs are inside one of its cards; the others stay beside it.
                else if (page.Title == "Dashboard" ? seen.ContainsKey(card.CardId) && tab == "Events" : seen.ContainsKey(card.CardId)) problems.Add($"{where}: {card.CardId} is used twice");
                else seen[card.CardId] = new CardEntry(card.CardId, page.Title, page.Title == "Dashboard" ? "" : tab, card.Title) { IsExtra = vm.IsExtraCard(card.CardId) };
                // The Assistant's stays open until an AI works; it has its own test. The Dashboard is for looking at, so its cards start open.
                if (page.Title != "Dashboard" && card.CardId != "assistant.setup" && card.IsExpanded != (OpenUntilSetUp.Contains(card.CardId!) || OpenAlways.Contains(card.CardId!)))
                    problems.Add($"{where}: {card.Title} is {(card.IsExpanded ? "open" : "folded")}");
            }
            // A card in a card, and a card that is only a toolbar, a warning or a list row, is not one of several.
            var plain = host.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("card") && b.TemplatedParent is not CollapsibleCard && b.IsEffectivelyVisible && b.Bounds.Height > 120
                            && b.FindAncestorOfType<StatusHeader>() is null && b.FindAncestorOfType<CollapsibleCard>() is null
                            && !b.GetVisualAncestors().OfType<Border>().Any(a => a.Classes.Contains("card"))).ToList();
            if (plain.Count > 1) several.Add(where);
            if (plain.Count > 1 && !LeftOpen.Contains(where)) problems.Add($"{where}: {plain.Count} cards that do not fold");
        }
        problems.AddRange(LeftOpen.Except(several).Select(where => $"{where} no longer needs to be in {nameof(LeftOpen)}"));
        Assert.True(problems.Count == 0, string.Join("\n", problems));

        // The jump box's list is the cards there are, where they are.
        Assert.Equal(seen.Values.OrderBy(c => c.Id, StringComparer.Ordinal), Comparable(vm).OrderBy(c => c.Id, StringComparer.Ordinal));
        Assert.True(seen.Count > 180, $"only {seen.Count} cards");
        window.Close();

        IEnumerable<CardEntry> Comparable(MainWindowViewModel model) =>
            // Cards whose title changes with the page (MIDI's events, Wave Link's channels) are compared by place only.
            model.Cards.Select(c => seen.TryGetValue(c.Id, out var actual) && c.Id is "midi.events" or "wavelink.channels" ? actual! with { Page = c.Page, Tab = c.Tab } : c);
    }

    [AvaloniaFact]
    public void Jump_entries_are_unique_and_pages_come_first()
    {
        var (window, vm) = Open();
        var cards = vm.Cards.Select(c => c.JumpText).ToList();
        Assert.Equal(cards.Count, cards.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(vm.Pages.Count, vm.JumpTargets.TakeWhile(t => !t.Contains('›')).Count());
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(960, 600)]
    [InlineData(1280, 720)]
    public void Folded_and_open_cards_fit_the_window(double width, double height)
    {
        var (window, vm) = Open(width, height);
        var problems = new List<string>();
        foreach (var (page, tab) in Walk(window, vm))
        {
            var where = $"{page.Title}/{tab}";
            Check(where);
            var buttons = window.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "CardButtons");
            var cards = CardPump.Cards(PageHost(window)).Count(c => c.IsEffectivelyVisible);
            var all = Named(window, "ExpandAllButton").IsEffectivelyVisible;
            if (all != cards > 1) problems.Add($"{where}: Expand all {(all ? "shown" : "missing")} for {cards} cards");
            if (buttons.IsVisible && Right(buttons, window) > window.Width) problems.Add($"{where}: Expand all sticks out");
            window.OpenCards();
            Check(where + " (open)");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        window.Close();

        void Check(string where)
        {
            foreach (var card in CardPump.Cards(PageHost(window)).Where(c => c.IsEffectivelyVisible))
            {
                var parent = (Control)card.GetVisualParent()!;
                if (card.Bounds.Right > parent.Bounds.Width + 1 || Right(card, window) > window.Width + 1) problems.Add($"{where}: {card.Title} is {card.Bounds.Width:0} wide in {parent.Bounds.Width:0}");
                foreach (var part in card.GetVisualDescendants().Where(v => v is Control c && c.TemplatedParent == card).OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Name is "PART_Title" or "PART_Status" or "PART_Extra" or "PART_Header"))
                    if (Right(part, window) > Right(card, window) + 1) problems.Add($"{where}: {part.Name} sticks out of {card.Title}");
                // A folded card is one or two lines, not a block.
                if (!card.IsExpanded && card.Bounds.Height > 80) problems.Add($"{where}: {card.Title} is {card.Bounds.Height:0} high while folded");
            }
        }

        static double Right(Visual control, Visual window) => (control.TranslatePoint(new Point(control.Bounds.Width, 0), window) ?? default).X;
    }

    // ---- The card itself -----------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void The_header_is_a_button_with_a_name_a_state_and_keys()
    {
        var (window, vm) = Open();
        Go(vm, "Rumble");
        var card = CardPump.Card(window, "rumble.connection");
        Click(card.Header!);   // it is open until Rumble is set up
        var header = Assert.IsType<CardHeaderButton>(card.Header);
        Assert.Equal("Connection, collapsed, Not connected", AutomationProperties.GetName(header)!.Replace("Not configured", "Not connected"));
        var peer = ControlAutomationPeer.CreatePeerForElement(header);
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        var expand = Assert.IsAssignableFrom<IExpandCollapseProvider>(peer);
        Assert.Equal(ExpandCollapseState.Collapsed, expand.ExpandCollapseState);

        header.Focus();
        foreach (var key in new[] { Key.Enter, Key.Space })
        {
            var was = card.IsExpanded;
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            Pump();
            Assert.NotEqual(was, card.IsExpanded);
        }
        expand.Expand();
        Assert.True(card.IsExpanded);
        Assert.StartsWith("Connection, expanded", AutomationProperties.GetName(header));
        Assert.Equal(ExpandCollapseState.Expanded, expand.ExpandCollapseState);
        expand.Collapse();
        Assert.False(card.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void A_problem_shows_in_the_header_and_opens_nothing()
    {
        var (window, vm) = Open();
        Go(vm, "Rumble");
        var card = CardPump.Card(window, "rumble.connection");
        Click(card.Header!);   // it is open until Rumble is set up
        Assert.False(card.HasProblem);
        Page<RumbleViewModel>(vm).Error = "Needs sign-in:\nthe key was refused";
        Pump();
        Assert.False(card.IsExpanded);
        Assert.True(card.HasProblem);
        Assert.Equal("Needs sign-in: the key was refused", card.StatusText);
        Assert.Contains("problem: Needs sign-in", AutomationProperties.GetName(card.Header!));
        var status = card.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Status");
        Assert.True(status.IsEffectivelyVisible);
        Assert.Equal(window.FindResource("CuebotBad"), status.Foreground);
        Assert.True(card.GetVisualDescendants().OfType<Icon>().Single(i => i.Name == "PART_Alert").IsEffectivelyVisible);
        Page<RumbleViewModel>(vm).Error = "";
        Pump();
        Assert.False(card.HasProblem);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("Disconnected", "", "Not connected", false, false)]
    [InlineData("Disconnected", "Not configured", "Not connected: Not configured", false, false)]
    [InlineData("Connected", "Connected as TechDaddyKB", "Connected as TechDaddyKB", true, false)]
    [InlineData("Connected", "2 scenes", "Connected: 2 scenes", true, false)]
    [InlineData("Error", "Needs sign-in", "Error: Needs sign-in", false, true)]
    public void A_connection_state_is_said_in_words(string state, string detail, string text, bool good, bool bad)
    {
        var card = new CollapsibleCard { Title = "OBS", State = state, Detail = detail };
        new Window { Content = card }.Show();
        Pump();
        Assert.Equal(text, card.StatusText);
        Assert.Equal(bad, card.HasProblem);
        Assert.Equal(good, card.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Single(e => e.Name == "PART_Dot").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void A_folded_cards_content_takes_no_part_in_layout_and_keeps_its_bindings()
    {
        var (window, vm) = Open();
        Go(vm, "Game categories");
        var card = CardPump.Card(window, "games.category");
        var content = Assert.IsAssignableFrom<Control>(card.Content);
        Assert.False(content.IsMeasureValid && content.IsArrangeValid && content.Bounds.Height > 0);
        Assert.Same(Page<GameCategoriesViewModel>(vm), content.DataContext);
        Assert.True(card.Bounds.Height < 80);

        // Opened, changed and folded again: the same controls, and what they are bound to still moves.
        Click(card.Header!);
        var box = card.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "CategoryEnabled");
        Assert.True(box.IsEffectivelyVisible);
        Click(card.Header!);
        Assert.False(box.IsEffectivelyVisible);
        var page = Page<GameCategoriesViewModel>(vm);
        page.Enabled = !page.Enabled;
        Pump();
        Assert.Equal(page.Enabled, box.IsChecked);
        Assert.Equal(page.Enabled ? "On" : "Off", card.StatusText);
        window.Close();
    }

    [AvaloniaFact]
    public void Folding_keeps_unsaved_text_errors_and_the_focus_order()
    {
        var (window, vm) = Open();
        Go(vm, "Game categories");
        var page = Page<GameCategoriesViewModel>(vm);
        var card = CardPump.Card(window, "games.category");
        Click(card.Header!);
        // A box that saves when it is left, with a typed word that was not left yet.
        var box = card.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "e.g. Just Chatting");
        box.Focus();
        box.Text = "Just Chatting";
        Assert.Equal("", page.ReturnCategory);
        Click(card.Header!);
        Assert.False(card.IsExpanded);
        Assert.True(card.Header!.IsFocused);   // not on a control nobody sees
        Assert.Equal("Just Chatting", page.ReturnCategory);

        // Text that did not pass the check, in a view model property, is there again with its error.
        page.Overrides = "nonsense";
        Pump();
        Assert.Equal(page.OverridesError.Length > 0, card.HasProblem);

        // Tab goes to the next header, not into the folded card.
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
        Assert.Same(CardPump.Card(window, "games.try").Header, window.FocusManager!.GetFocusedElement());

        Click(card.Header!);
        Assert.Same(box, card.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "e.g. Just Chatting"));
        Assert.Equal("Just Chatting", box.Text);
        // Its first control comes right after the header.
        card.Header!.Focus();
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
        Assert.True(window.FocusManager!.GetFocusedElement() is CheckBox { Name: "CategoryEnabled" });
        window.Close();
    }

    [AvaloniaFact]
    public void A_sign_in_opens_its_card_and_only_a_click_on_it_folds_it()
    {
        var (window, vm) = Open();
        Go(vm, "Twitch");
        var accounts = Page<TwitchViewModel>(vm).Accounts;
        var card = CardPump.Card(window, "twitch.sign-in");
        Click(card.Header!);   // it is open until somebody signed in
        Assert.False(card.IsExpanded);
        accounts.UserCode = "ABCD-EFGH";
        accounts.IsAuthorizing = true;
        Pump();
        Assert.True(card.IsExpanded);
        Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "ABCD-EFGH" && t.IsEffectivelyVisible);
        Assert.Contains("Waiting for you", card.StatusText);

        Click(Named(window, "CollapseAllButton"));
        Assert.True(card.IsExpanded);

        Click(card.Header!);   // the streamer's own choice: the header still says what is running, and nothing stops
        Assert.False(card.IsExpanded);
        Assert.True(accounts.IsAuthorizing);
        Assert.Contains("Waiting for you", card.StatusText);

        // Coming back to the page shows the code again.
        Go(vm, "Kick");
        Go(vm, "Twitch");
        Assert.True(CardPump.Card(window, "twitch.sign-in").IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void Pairing_and_invite_codes_keep_their_cards_open()
    {
        var (window, vm) = Open();
        Go(vm, "Servers");
        var rest = CardPump.Card(window, "servers.rest");
        Click(rest.Header!);
        Page<Cuebot.App.ViewModels.Servers.ServersViewModel>(vm).ShowPairing = true;
        Pump();
        Click(Named(window, "CollapseAllButton"));
        Assert.True(rest.IsExpanded);
        Assert.All(CardPump.Cards(window).Where(c => c != rest), c => Assert.False(c.IsExpanded));

        Go(vm, ModPortalViewModel.PageTitle);
        var portal = Page<ModPortalViewModel>(vm);
        var invite = CardPump.Card(window, "portal.invite");
        portal.CreateInviteCommand.Execute(null);
        Pump();
        Assert.True(portal.HasNewInvite);
        Assert.True(invite.IsExpanded);
        Click(Named(window, "CollapseAllButton"));
        Assert.True(invite.IsExpanded);
        window.Close();
    }

    // ---- Remembering ---------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Opened_cards_are_remembered_for_the_person_and_folded_ones_forgotten()
    {
        var (window, vm) = Open();
        Go(vm, "Kick");
        Click(CardPump.Card(window, "kick.ads").Header!);
        Assert.True(CardPump.Card(window, "kick.ads").IsExpanded);
        Go(vm, "Rumble");
        Go(vm, "Kick");
        Assert.True(CardPump.Card(window, "kick.ads").IsExpanded);
        Assert.False(CardPump.Card(window, "kick.channel").IsExpanded);
        Assert.Equal(["kick.ads"], _host.Settings.Settings.Cards.Expanded);
        window.Close();

        // After a restart.
        await _host.DisposeAsync();
        _host = NewHost();
        (window, vm) = Open();
        Go(vm, "Kick");
        var ads = CardPump.Card(window, "kick.ads");
        Assert.True(ads.IsExpanded);
        Click(ads.Header!);
        Go(vm, "Rumble");
        Go(vm, "Kick");
        Assert.False(CardPump.Card(window, "kick.ads").IsExpanded);
        Assert.Empty(_host.Settings.Settings.Cards.Expanded);
        Assert.Empty(new AppSettingsStore(new AppPaths(_dataDir)).Settings.Cards.Expanded);
        window.Close();
    }

    [AvaloniaFact]
    public void Cards_are_remembered_across_profiles()
    {
        // Two profiles of one person share app.json.
        var first = new AppSettingsStore(new AppPaths(Path.Combine(_dataDir, "a"), _dataDir));
        Assert.True(first.Settings.Cards.Remember("kick.ads", expanded: true, expandedByDefault: false));
        first.Save();
        Assert.True(new AppSettingsStore(new AppPaths(Path.Combine(_dataDir, "b"), _dataDir)).Settings.Cards.Recall("kick.ads"));
    }

    [AvaloniaFact]
    public async Task Unknown_ids_and_a_damaged_list_do_no_harm()
    {
        await _host.DisposeAsync();
        var file = new AppPaths(_dataDir).SharedFile(AppSettingsStore.FileName);
        File.WriteAllText(file, """{"general":{"theme":"Light"},"cards":{"expanded":["a.renamed.card",null,"","kick.ads","kick.ads"],"collapsed":null}}""");
        _host = NewHost();
        Assert.Null(_host.Settings.LoadError);
        Assert.Equal(AppTheme.Light, _host.Settings.Settings.General.Theme);
        var (window, vm) = Open();
        Go(vm, "Kick");
        Assert.True(CardPump.Card(window, "kick.ads").IsExpanded);
        Click(CardPump.Card(window, "kick.channel").Header!);
        // The unknown one is left alone: another version may know it.
        Assert.Equal(["a.renamed.card", "kick.ads", "kick.channel"], _host.Settings.Settings.Cards.Expanded);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_of_remembered_cards_has_an_end()
    {
        var cards = new CardSettings();
        for (var i = 0; i < CardSettings.Most + 10; i++) cards.Remember("card" + i, true, false);
        Assert.Equal(CardSettings.Most, cards.Expanded.Count);
        Assert.Null(cards.Recall("card0"));
        Assert.True(cards.Recall("card" + (CardSettings.Most + 9)));
        Assert.False(cards.Remember(null, true, false));
        Assert.False(cards.Remember("", true, false));
    }

    // ---- Expand all, jumps ---------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Expand_all_and_collapse_all_work_on_the_page_and_are_remembered()
    {
        var (window, vm) = Open();
        Go(vm, "Dashboard");
        Assert.True(Named(window, "ExpandAllButton").IsEffectivelyVisible);
        Go(vm, "Quotes");
        Assert.False(Named(window, "ExpandAllButton").IsEffectivelyVisible);
        Go(vm, "Kick");
        Assert.True(Named(window, "ExpandAllButton").IsEffectivelyVisible);
        vm.ShowsEverything = true;   // the simple view has its own tests (SimpleViewTests)
        Pump();
        Click(Named(window, "ExpandAllButton"));
        var cards = CardPump.Cards(window);
        Assert.Equal(7, cards.Count);
        Assert.All(cards, c => Assert.True(c.IsExpanded));
        Assert.Equal(cards.Select(c => c.CardId!).Except(OpenUntilSetUp).Order(), _host.Settings.Settings.Cards.Expanded.Order());
        Go(vm, "Rumble");
        Assert.All(CardPump.Cards(window), c => Assert.Equal(OpenUntilSetUp.Contains(c.CardId!), c.IsExpanded));
        Go(vm, "Kick");
        Assert.All(CardPump.Cards(window), c => Assert.True(c.IsExpanded));
        Click(Named(window, "CollapseAllButton"));
        Assert.All(CardPump.Cards(window), c => Assert.False(c.IsExpanded));
        Assert.Empty(_host.Settings.Settings.Cards.Expanded);
        window.Close();
    }

    [AvaloniaFact]
    public void A_jump_opens_every_card_and_scrolls_to_it()
    {
        var (window, vm) = Open(960, 600);
        var problems = new List<string>();
        foreach (var entry in vm.Cards.ToList())
        {
            Go(vm, "Dashboard");
            Assert.True(vm.JumpTo(entry.JumpText), entry.JumpText);
            Pump();
            Assert.Equal(entry.Page, vm.SelectedPage.Title);
            var card = CardPump.Cards(window).SingleOrDefault(c => c.CardId == entry.Id);
            if (card is null) { problems.Add($"{entry.Id}: not on the page"); continue; }
            if (!card.IsEffectivelyVisible) continue;   // not on this system (Wave Link on Linux, say)
            if (!card.IsExpanded) problems.Add($"{entry.Id}: folded");
            var top = card.Header!.TranslatePoint(default, PageHost(window)) ?? new Point(0, -1);
            if (top.Y < -1 || top.Y > PageHost(window).Bounds.Height - 20) problems.Add($"{entry.Id}: header at {top.Y:0} of {PageHost(window).Bounds.Height:0}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        // Looking is not choosing.
        Assert.Empty(_host.Settings.Settings.Cards.Expanded);
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_K_finds_a_card_by_part_of_its_name()
    {
        var (window, vm) = Open();
        vm.ShortcutCommands["jump"].Execute(null);
        Pump();
        var jump = window.GetVisualDescendants().OfType<AutoCompleteBox>().Single(b => b.Name == "Jump");
        jump.Text = "vnyan";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
        Assert.Equal("OBS & Stream Apps", vm.SelectedPage.Title);
        var card = CardPump.Card(window, "apps.vnyan");
        Assert.True(card.IsExpanded);
        Assert.True(card.Header!.IsFocused);
        Assert.False(CardPump.Card(window, "apps.warudo").IsExpanded);
        // A page's own name still goes to the page.
        Assert.True(vm.JumpTo("kick"));
        Pump();
        Assert.Equal("Kick", vm.SelectedPage.Title);
        Assert.All(CardPump.Cards(window), c => Assert.Equal(OpenUntilSetUp.Contains(c.CardId!), c.IsExpanded));
        Assert.False(vm.ShowCard("no.such.card"));
        window.Close();
    }

    [AvaloniaFact]
    public void Links_open_the_card_they_are_about()
    {
        var (window, vm) = Open();
        vm.OpenAboutCommand.Execute(null);
        Pump();
        Assert.True(CardPump.Card(window, "settings.about").IsExpanded);
        vm.ManageProfilesCommand.Execute(null);
        Pump();
        Assert.True(CardPump.Card(window, "settings.profiles").IsExpanded);
        Assert.Empty(_host.Settings.Settings.Cards.Expanded);
        window.Close();
    }

    // ---- Assistant -----------------------------------------------------------------------------------------------

    private (MainWindow Window, AssistantViewModel Page, CollapsibleCard Card) OpenAssistant()
    {
        var (window, vm) = Open();
        var page = Page<AssistantViewModel>(vm);
        page.SelectedChoice = page.Choices.Single(c => c.Id == "switchable");
        PumpUntil(() => page.ProviderStatus == (_ai.Ready ? "ready" : "Add an API key."));
        vm.SelectedPage = page;
        Pump();
        return (window, page, CardPump.Card(window, "assistant.setup"));
    }

    [AvaloniaFact]
    public void The_assistants_settings_fold_once_an_ai_works()
    {
        var (window, page, card) = OpenAssistant();
        Assert.True(card.IsExpanded);
        Assert.True(card.HasProblem);
        Assert.Equal("Add an API key.", card.StatusText);
        double Chat() => window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "AssistantScroll").Bounds.Height;
        var before = Chat();

        _ai.Ready = true;
        page.RefreshStatusCommand.Execute(null);
        PumpUntil(() => !card.IsExpanded);
        Assert.False(card.HasProblem);
        Assert.Equal("ready", card.StatusText);
        page.Model = "one";
        Pump();
        Assert.Contains("Model: one", card.StatusText);
        Assert.True(Chat() > before + 150, $"{before} -> {Chat()}");

        // The streamer may open it again, and it stays open, also next time.
        Click(card.Header!);
        page.RefreshStatusCommand.Execute(null);
        Pump();
        Assert.True(card.IsExpanded);
        Assert.Contains("assistant.setup", _host.Settings.Settings.Cards.Expanded);
        Click(card.Header!);
        Assert.Empty(_host.Settings.Settings.Cards.Expanded);

        // An AI that stops working says so in the header; nothing opens under the streamer's hands.
        _ai.Ready = false;
        page.RefreshStatusCommand.Execute(null);
        PumpUntil(() => card.HasProblem);
        Assert.False(card.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void The_assistants_settings_do_not_fold_while_typing_in_them()
    {
        var (window, page, card) = OpenAssistant();
        var key = card.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AssistantApiKey");
        key.Focus();
        _ai.Ready = true;
        page.RefreshStatusCommand.Execute(null);
        PumpUntil(() => page.ProviderReady);
        Pump();
        Assert.True(card.IsExpanded);
        // Another box of the card: still at work in it.
        card.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AssistantModel").Focus();
        Pump();
        Assert.True(card.IsExpanded);
        // The message box: done.
        window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AssistantInput").Focus();
        PumpUntil(() => !card.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void The_assistants_settings_start_folded_when_an_ai_already_works()
    {
        _ai.Ready = true;
        var (window, _, card) = OpenAssistant();
        Assert.False(card.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void A_card_that_should_fold_waits_for_what_is_running_or_wrong_in_it()
    {
        var card = new CollapsibleCard { Title = "Setup", ExpandedByDefault = true, IsBusy = true, Content = new TextBox() };
        var window = new Window { Content = card };
        window.Show();
        Pump();
        card.Problem = "The key was refused";
        card.ExpandedByDefault = false;
        Pump();
        Assert.True(card.IsExpanded);
        card.IsBusy = false;
        Pump();
        Assert.True(card.IsExpanded);
        card.Problem = null;
        Pump();
        Assert.False(card.IsExpanded);
        window.Close();
    }
}
