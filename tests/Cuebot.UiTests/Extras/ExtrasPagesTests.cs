using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Extras;
using Cuebot.App.Views.Extras;
using Cuebot.App.Views.Extras.Desktop;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Credits;
using Cuebot.Core.Desktop.Hotkeys;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Spending;
using Cuebot.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Extras;

/// <summary>
/// Wave-4 extras pages (Quotes, Credits, Points, Hotkeys) and the in-app toast: editors write through to the core
/// services, and populated pages render without binding errors in both themes (screenshots in
/// tests/Cuebot.UiTests/screenshots, prefixed "extras-").
/// </summary>
public sealed class ExtrasPagesTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-extras-").FullName;
    private readonly ServiceProvider _services;
    private readonly FakeHotkeys _hotkeys = new();

    public ExtrasPagesTests()
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_dataDir)).AddWave4Features();
        services.AddSingleton<IGlobalHotkeys>(_hotkeys);
        _services = services.BuildServiceProvider();
        Directory.CreateDirectory(ScreenshotDir);
        TestApp.BindingErrors.Clear();
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();
    private EventBus Bus => Get<EventBus>();

    private static Window Open(Control view, object viewModel)
    {
        view.DataContext = viewModel;
        var window = new Window { Content = view, Width = 1200, Height = 800 };
        window.Show();
        window.OpenCards();
        Pump();
        return window;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Saves dark and light screenshots.</summary>
    private static void SaveBothThemes(Window window, string name)
    {
        var app = Avalonia.Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            foreach (var (theme, suffix) in new[] { (ThemeVariant.Dark, ""), (ThemeVariant.Light, "-light") })
            {
                app.RequestedThemeVariant = theme;
                Pump();
                TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, $"extras-{name}{suffix}.png"));
            }
        }
        finally
        {
            app.RequestedThemeVariant = original;
            Pump();
        }
    }

    private static void AssertNoBindingErrors() =>
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

    private static BotEvent Activity(FeedKind kind, string user, string title, string platform = "twitch", string amount = "") =>
        new(ChatHub.ActivityEvent, new Dictionary<string, object?>
        {
            ["platform"] = platform, ["kind"] = kind.ToString(), ["user"] = user, ["title"] = title, ["detail"] = "", ["amount"] = amount,
        });

    private static BotEvent Chat(string user, string userId, string platform = "twitch", bool mod = false) =>
        new(ChatHub.MessageEvent, new Dictionary<string, object?>
        {
            ["platform"] = platform, ["user"] = user, ["userId"] = userId, ["message"] = "hi", ["isModerator"] = mod,
        });

    [AvaloniaFact]
    public void Giveaways_and_store_run_from_the_page()
    {
        var giveaways = Get<Cuebot.Core.Giveaways.Giveaways>();
        var store = Get<Cuebot.Core.Store.PointsStore>();
        var points = Get<PointsService>();
        giveaways.AnnounceWinners = false;
        var vm = new GiveawaysStoreViewModel(giveaways, store);
        var window = Open(new GiveawaysStoreView(), vm);
        Assert.Equal("No giveaway yet.", vm.GiveawaySummary);

        vm.Prize = "A Steam game";
        vm.OpenGiveawayCommand.Execute(null);
        Pump();
        Assert.True(vm.CanClose);
        Assert.Equal("Giveaway open: viewers type !join to enter.", vm.Status);
        Bus.Publish(new BotEvent(ChatHub.MessageEvent, new Dictionary<string, object?>
        {
            ["platform"] = "Kick", ["user"] = "Bob", ["userId"] = "b1", ["message"] = "!join",
        }));
        Pump();
        Assert.Equal("Taking entries: 1 entry, 1 ticket", vm.GiveawaySummary);
        vm.DrawGiveawayCommand.Execute(null);
        Pump();
        Assert.Equal("Won by Bob (Kick) (1 entry, 1 ticket)", vm.GiveawaySummary);
        Assert.True(vm.CanRedraw);

        vm.NewItemName = "Hydrate";
        vm.NewItemCost = 50;
        vm.AddItemCommand.Execute(null);
        Pump();
        var row = Assert.Single(vm.Items);
        row.NeedsApproval = true;
        row.Name = "";                       // refused: an item needs a name
        Assert.Equal("Hydrate", row.Name);
        Assert.Equal("An item needs a name", vm.Status);
        points.Add("Kick", "b1", "Bob", 100);
        Bus.Publish(new BotEvent(ChatHub.MessageEvent, new Dictionary<string, object?>
        {
            ["platform"] = "Kick", ["user"] = "Bob", ["userId"] = "b1", ["message"] = "!redeem hydrate now",
        }));
        Pump();
        var pending = Assert.Single(vm.Pending);
        Assert.Equal("Bob (Kick) wants Hydrate: now", pending.Text);
        SaveBothThemes(window, "giveaways-store");
        pending.ApproveCommand.Execute(null);
        Pump();
        Assert.Empty(vm.Pending);
        Assert.Contains("Bob (Kick): Hydrate — now", vm.Recent[0]);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Quotes_page_searches_edits_deletes_and_imports()
    {
        var store = Get<QuoteStore>();
        store.Add("The cake is a lie", "GLaDOS", "1", "twitch", "Portal 2");
        store.Add("Do a barrel roll!", "Peppy", "2", "youtube", "Star Fox 64");
        store.Add("It's dangerous to go alone, take this.", "Old Man", "3", "kick", "The Legend of Zelda");
        var vm = new QuotesViewModel(store);
        var window = Open(new QuotesView(), vm);
        Assert.Equal(3, vm.Quotes.Count);
        Assert.Equal(3, window.GetVisualDescendants().OfType<ListBoxItem>().Count());
        SaveBothThemes(window, "quotes");

        vm.Search = "barrel";
        Assert.Equal("Do a barrel roll!", Assert.Single(vm.Quotes).Text);
        Assert.Contains("1 shown", vm.Summary);
        vm.Search = "";

        vm.Quotes[0].Game = "Portal";
        Assert.Equal("Portal", store.Get(1)!.Game);
        Assert.Equal(3, vm.Quotes.Count);   // editing does not rebuild the list

        vm.NewText = "Hey, listen!";
        vm.NewUser = "Navi";
        vm.AddQuoteCommand.Execute(null);
        Assert.Equal(4, store.Count);
        Assert.Equal("Navi", store.Get(4)!.User);

        vm.Quotes.First(q => q.Id == 2).DeleteCommand.Execute(null);
        Assert.Null(store.Get(2));
        vm.ReindexCommand.Execute(null);
        Assert.Equal([1, 2, 3], store.All().Select(q => q.Id));

        Assert.Equal(2, vm.Import("text,user\r\nimported one,Ann\r\n\"imported, two\",Bo\r\n", "more.csv", replace: false));
        Assert.Equal(5, vm.Quotes.Count);
        Assert.Equal(0, vm.Import("not json", "bad.json", replace: true));
        Assert.StartsWith("Import failed", vm.Status);
        Assert.Contains("imported, two", vm.ExportCsv());
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Credits_page_shows_live_credits_and_test_data()
    {
        var credits = Get<CreditsCollector>();
        var vm = new CreditsViewModel(credits);
        var window = Open(new CreditsView(), vm);
        Assert.True(vm.IsEmpty);

        Bus.Publish(Activity(FeedKind.Follow, "Alice", "Alice followed"));
        Bus.Publish(Activity(FeedKind.Tip, "Bob", "Bob cheered 500 bits", amount: "500 bits"));
        Bus.Publish(Activity(FeedKind.Raid, "Carol", "Carol raided with 30 viewers", "youtube"));
        Bus.Publish(Chat("Moddy", "9", mod: true));
        Pump();
        Assert.Equal(["follows", "cheers", "raids", "moderators", "chatters"], vm.Sections.Select(s => s.Id));
        Assert.Equal("Bob (500 bits)", vm.Sections[1].Names.Single());
        Assert.Contains("\"follows\"", vm.Json);
        SaveBothThemes(window, "credits");

        vm.ShowTestData = true;
        Assert.Equal(CreditsSections.Order, vm.Sections.Select(s => s.Id));
        Assert.Contains("sample", vm.Summary);
        SaveBothThemes(window, "credits-test-data");
        vm.ShowTestData = false;
        Assert.Equal(5, vm.Sections.Count);

        vm.RecordChatters = false;
        vm.AutoResetHours = 6;
        vm.IgnoredUsers = "Nightbot, @StreamElements";
        Assert.Contains(CreditsSections.Chatters, credits.Settings.DisabledSections);
        Assert.Equal(6, credits.Settings.AutoResetHours);
        Assert.Equal(["Nightbot", "StreamElements"], credits.Settings.IgnoredUsers);

        vm.ResetCommand.Execute(null);
        Assert.True(vm.IsEmpty);
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Points_page_shows_the_leaderboard_and_saves_settings()
    {
        var points = Get<PointsService>();
        foreach (var (name, id, platform) in new[] { ("Alice", "1", "twitch"), ("Bob", "2", "twitch"), ("Yuki", "y1", "youtube") })
            Bus.Publish(Chat(name, id, platform));
        points.Set("twitch", "1", "Alice", 1500);
        points.Set("twitch", "2", "Bob", 320);
        points.Set("youtube", "y1", "Yuki", 980);

        var vm = new PointsViewModel(points);
        var window = Open(new PointsView(), vm);
        Assert.Equal(["Alice", "Yuki", "Bob"], vm.Leaderboard.Select(r => r.UserName));
        Assert.Equal("1,500 points", vm.Leaderboard[0].Points);
        SaveBothThemes(window, "points");

        vm.CurrencyName = "cookies";
        vm.SingularName = "cookie";
        Assert.Equal("1,500 cookies", points.Format(1500));
        Pump();
        Assert.Equal("1,500 cookies", vm.Leaderboard[0].Points);
        vm.Thresholds = "100, 1000, nope";
        Assert.Equal([100L, 1000L], points.Settings.Thresholds);
        Assert.Contains("nope", vm.ThresholdsError);
        vm.MessageCooldownSeconds = 30;
        Assert.Equal(30, points.Settings.MessageCooldownSeconds);
        Assert.Equal("", points.Settings.Symbol);

        vm.PlatformFilter = "youtube";
        Assert.Equal("Yuki", Assert.Single(vm.Leaderboard).UserName);
        vm.PlatformFilter = "All";

        vm.AdjustPlatform = "twitch";
        vm.AdjustUser = "bob";
        vm.AdjustAmount = 80;
        vm.GiveCommand.Execute(null);
        Assert.Equal(400, points.Get("twitch", "2"));
        vm.AdjustUser = "ghost";
        vm.TakeCommand.Execute(null);
        Assert.Contains("Unknown user", vm.Status);

        vm.ResetAllCommand.Execute(null);
        Assert.Equal(1500, points.Get("twitch", "1"));   // first click only asks
        vm.ResetAllCommand.Execute(null);
        Assert.Equal(0, points.Get("twitch", "1"));
        Pump();
        Assert.True(vm.IsEmpty);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Points_page_switches_currencies_and_edits_multipliers()
    {
        var points = Get<PointsService>();
        Bus.Publish(Chat("Alice", "1", "twitch"));
        points.Set("twitch", "1", "Alice", 1500);

        var vm = new PointsViewModel(points);
        var window = Open(new PointsView(), vm);
        Assert.Equal("points (default)", Assert.Single(vm.Currencies).Display);
        Assert.False(vm.CanRemoveCurrency);

        vm.NewCurrencyName = "gems";
        vm.AddCurrencyCommand.Execute(null);
        Pump();
        Assert.Equal(["points", "gems"], points.CurrencyNames);
        Assert.Equal("gems", vm.SelectedCurrency.Name);
        Assert.True(vm.CanRemoveCurrency);
        Assert.True(vm.IsEmpty);   // the gems leaderboard
        Assert.Equal("gems", vm.CurrencyName);

        vm.AdjustUser = "alice";
        vm.AdjustAmount = 40;
        vm.GiveCommand.Execute(null);
        Pump();
        Assert.Equal((1500L, 40L), (points.Get("twitch", "1"), points.Get("twitch", "1", "gems")));
        Assert.Equal("40 gems", Assert.Single(vm.Leaderboard).Points);

        vm.VipMultiplier = 2;
        vm.GroupMultipliers = "Regulars=1.5, oops";
        Assert.Equal(2m, points.GetCurrency("gems")!.VipMultiplier);
        Assert.Contains("oops", vm.GroupMultipliersError);
        vm.GroupMultipliers = "Regulars=1.5";
        Assert.Equal(1.5m, points.GetGroupMultiplier("regulars", "gems"));
        Assert.Equal(1m, points.Settings.VipMultiplier);   // the default currency is untouched

        vm.CurrencyName = "points";   // taken by the default currency: rejected
        Assert.Contains("already used", vm.Status);
        vm.CurrencyName = "rubies";
        Assert.Equal(["points", "rubies"], points.CurrencyNames);
        Assert.Equal("rubies", vm.SelectedCurrency.Name);
        SaveBothThemes(window, "points-currencies");

        vm.SelectedCurrency = vm.Currencies[0];
        Pump();
        Assert.Equal("points", vm.CurrencyName);
        Assert.Equal("1,500 points", Assert.Single(vm.Leaderboard).Points);

        vm.SelectedCurrency = vm.Currencies[1];
        vm.RemoveCurrencyCommand.Execute(null);
        Pump();
        Assert.Single(points.Currencies);
        Assert.Single(vm.Currencies);
        Assert.Equal("points", vm.SelectedCurrency.Name);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Points_page_edits_ranks_extras_and_the_automatic_reset()
    {
        var points = Get<PointsService>();
        points.Set("twitch", "1", "Alice", 1500);
        points.Set("twitch", "2", "Bob", 320);
        var vm = new PointsViewModel(points);
        var window = Open(new PointsView(), vm);
        Assert.Equal(("None", "Off", "Never", false), (vm.RanksStatus, vm.ExtrasStatus, vm.ResetStatus, vm.CanTurnOnReset));
        vm.FollowBonus = 11;   // saving other settings leaves the new ones out of the file
        Assert.Equal((null, null, null), (points.Settings.Ranks, points.Settings.GroupExtras, points.Settings.Reset));

        foreach (var (name, amount) in new[] { ("Gold", 1000m), ("Bronze", 100m) })
        {
            vm.AddRankCommand.Execute(null);
            vm.Ranks[^1].Name = name;
            Assert.Contains(name, vm.RanksError);
            vm.Ranks[^1].Amount = amount;
            Assert.Equal("", vm.RanksError);
        }
        vm.AddRankCommand.Execute(null);   // an empty line changes nothing
        Assert.Equal(["Bronze", "Gold"], points.Settings.Ranks!.Select(r => r.Name));
        Assert.Equal("Gold", points.GetRank("twitch", "1").Rank!.Name);
        vm.Ranks[^1].Amount = 100;
        vm.Ranks[^1].Name = "Silver";
        Assert.Contains("own amount", vm.RanksError);
        Assert.Equal(2, points.Settings.Ranks!.Count);
        vm.Ranks[^1].Amount = 500;
        Assert.Equal("3 ranks", vm.RanksStatus);

        vm.SubscriberExtra = 5;
        vm.GroupExtras = "Regulars=2, oops";
        Assert.Contains("oops", vm.GroupExtrasError);
        vm.GroupExtras = "Regulars=2";
        Assert.Equal((5L, 2L, "2 groups"), (points.Settings.GroupExtras!["@Subscribers"], points.Settings.GroupExtras["Regulars"], vm.ExtrasStatus));
        vm.ActiveMinutes = 15;
        Assert.Equal(15, points.Settings.ActiveMinutes);

        vm.ResetEvery = 3;
        Assert.True(vm.CanTurnOnReset);
        Assert.Null(points.Settings.Reset);   // only a proposal until the button is clicked
        Assert.StartsWith("Not on yet", vm.ResetText);
        Assert.Contains("zero", vm.ResetText);
        vm.TurnOnResetCommand.Execute(null);
        Assert.Equal((PointsResetEvery.Month, true, false), (points.Settings.Reset!.Every, points.Settings.Reset.Confirmed, vm.CanTurnOnReset));
        Assert.StartsWith("Next: ", vm.ResetStatus);
        Assert.Equal(1500, points.Get("twitch", "1"));

        Pump();
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Width == 360);
        foreach (var card in window.GetVisualDescendants().OfType<Cuebot.App.Controls.CollapsibleCard>())
            card.IsVisible = card.CardId is "points.ranks" or "points.extras" or "points.reset";
        Pump();
        scroll.ScrollToHome();
        SaveBothThemes(window, "points-ranks");
        scroll.ScrollToEnd();
        SaveBothThemes(window, "points-reset");
        vm.ResetEvery = 2;
        Assert.Contains("still on", vm.ResetText);
        window.Width = 850;
        Pump();
        scroll.ScrollToHome();
        var nameBox = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.PlaceholderText == "User name");
        Assert.True(nameBox.Bounds.Width >= 120);
        SaveBothThemes(window, "points-ranks-narrow");
        scroll.ScrollToEnd();
        SaveBothThemes(window, "points-reset-narrow");

        vm.NewCurrencyName = "gems";
        vm.AddCurrencyCommand.Execute(null);
        Assert.Empty(vm.Ranks);
        Assert.Equal((0, 0m, "Never"), (vm.ResetEvery, vm.SubscriberExtra, vm.ResetStatus));
        vm.SelectedCurrency = vm.Currencies[0];
        Assert.Equal((3, 3, "Regulars=2"), (vm.Ranks.Count, vm.ResetEvery, vm.GroupExtras));
        vm.Ranks[0].RemoveCommand.Execute(null);
        Assert.Equal(["Silver", "Gold"], points.Settings.Ranks!.Select(r => r.Name));
        vm.ResetEvery = 0;
        Assert.Null(points.Settings.Reset);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Hotkeys_page_groups_hotkeys_and_has_a_set_action_context_menu()
    {
        var service = Get<HotkeyService>();
        await service.AddGroupAsync("Scenes");
        await service.SaveAsync(new HotkeyDefinition { Name = "Intro", Gesture = "Ctrl+F1", Group = "Scenes" });
        await service.SaveAsync(new HotkeyDefinition { Name = "Outro", Gesture = "Ctrl+F2", Group = "Scenes" });
        await service.SaveAsync(new HotkeyDefinition { Name = "Clip", Gesture = "Ctrl+F3" });
        await service.StartAsync();
        var vm = new HotkeysViewModel(service, Get<JsonFile<DesktopSettings>>(), () => ["Scene: Gameplay", "Clip it"]);
        var view = new HotkeysView();
        var window = Open(view, vm);

        Assert.Equal(["", "Scenes"], vm.Sections.Select(s => s.Name));
        var ungrouped = vm.Sections[0];
        var scenes = vm.Sections[1];
        Assert.Equal(["Clip"], ungrouped.Hotkeys.Select(h => h.Name));
        Assert.Equal(["Intro", "Outro"], scenes.Hotkeys.Select(h => h.Name));
        Assert.True(ungrouped.ShowHeader);
        Assert.Equal("2 hotkeys", scenes.CountText);

        // + Group, rename in the header, move a hotkey there with its Group box.
        vm.AddGroupCommand.Execute(null);
        var replay = vm.Sections[2];
        Assert.Equal("Group 2", replay.Name);
        replay.Name = "Replay";
        Assert.Equal(["", "Scenes", "Replay"], vm.GroupChoices);
        var clip = vm.Hotkeys.Single(h => h.Name == "Clip");
        clip.Group = "Replay";
        Pump();
        Assert.Equal(["Clip"], replay.Hotkeys.Select(h => h.Name));
        Assert.Empty(ungrouped.Hotkeys);
        Assert.False(ungrouped.ShowHeader);
        Assert.Equal("Replay", service.Hotkeys.Single(h => h.Name == "Clip").Group);
        replay.Name = "scenes";   // taken: refused, the old name stays
        Assert.Equal("Replay", replay.Name);
        Assert.Contains("already a group", vm.Status);
        replay.Name = "Replays";
        Pump();
        Assert.Equal("Replays", clip.Group);
        Assert.Equal("Replays", service.Hotkeys.Single(h => h.Name == "Clip").Group);

        // Disabling a group unregisters its hotkeys.
        scenes.Enabled = false;
        await WaitFor(() => { Pump(); return vm.Hotkeys.Single(h => h.Name == "Intro").State == "Group 'Scenes' is disabled"; });
        Assert.DoesNotContain(_hotkeys.Applied[^1], r => r.Gesture.ToString() == "Ctrl+F1");
        Assert.Contains(_hotkeys.Applied[^1], r => r.Gesture.ToString() == "Ctrl+F3");
        SaveBothThemes(window, "hotkey-groups");

        // The card's context menu: Set Action, Group and Enabled.
        var card = view.GetVisualDescendants().OfType<Border>().First(b => b.DataContext == clip && b.ContextMenu is not null);
        var menu = card.ContextMenu!;
        card.RaiseEvent(new ContextRequestedEventArgs());
        Pump();
        MenuItem Entry(string header) => menu.Items.OfType<MenuItem>().First(m => (string?)m.Header == header);
        MenuItem Choice(MenuItem parent, string label)
        {
            parent.Open();
            Pump();
            return parent.GetRealizedContainers().OfType<MenuItem>().First(m => (string?)m.Header == label);
        }
        void Click(MenuItem item)
        {
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Pump();
        }

        Assert.Equal(["(none)", "Clip it", "Scene: Gameplay"],
            Entry("Set Action").Items.OfType<HotkeyMenuChoice>().Select(c => c.Label));
        Click(Choice(Entry("Set Action"), "Clip it"));
        Assert.Equal("Clip it", clip.Action);
        Assert.Equal("Clip it", service.Hotkeys.Single(h => h.Name == "Clip").Action);
        menu.Close();
        card.RaiseEvent(new ContextRequestedEventArgs());   // right-click: the lists are rebuilt on opening
        Pump();
        Assert.True(Entry("Set Action").Items.OfType<HotkeyMenuChoice>().Single(c => c.Label == "Clip it").IsSelected);
        Assert.Equal(["(no group)", "Scenes", "Replays", "New group"], Entry("Group").Items.OfType<HotkeyMenuChoice>().Select(c => c.Label));
        Click(Choice(Entry("Group"), "Scenes"));
        Assert.Equal(["Intro", "Outro", "Clip"], scenes.Hotkeys.Select(h => h.Name));
        Assert.Equal("Scenes", service.Hotkeys.Single(h => h.Name == "Clip").Group);
        menu.Close();

        card = view.GetVisualDescendants().OfType<Border>().First(b => b.DataContext == clip && b.ContextMenu is not null);
        menu = card.ContextMenu!;
        card.RaiseEvent(new ContextRequestedEventArgs());
        Pump();
        Assert.True(Entry("Enabled").IsChecked);
        Click(Entry("Enabled"));
        Assert.False(clip.Enabled);
        Assert.False(service.Hotkeys.Single(h => h.Name == "Clip").Enabled);
        menu.Close();
        Pump();

        // Deleting a group keeps its hotkeys, without a group.
        scenes.DeleteCommand.Execute(null);
        Pump();
        Assert.Equal(["", "Replays"], vm.Sections.Select(s => s.Name));
        Assert.Equal(["Intro", "Outro", "Clip"], ungrouped.Hotkeys.Select(h => h.Name));
        Assert.All(service.Hotkeys, h => Assert.Equal("", h.Group));
        Assert.Equal(["Replays"], service.Groups.Select(g => g.Name));
        await WaitFor(() => { Pump(); return vm.Hotkeys.Single(h => h.Name == "Intro").Registered; });

        // A fresh page (after a restart) shows the saved groups.
        var reopened = new HotkeysViewModel(service, Get<JsonFile<DesktopSettings>>());
        Assert.Equal(["", "Replays"], reopened.Sections.Select(s => s.Name));
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Hotkeys_page_records_a_combo_and_registers_it()
    {
        var service = Get<HotkeyService>();
        await service.StartAsync();
        var vm = new HotkeysViewModel(service, Get<JsonFile<DesktopSettings>>(), () => ["Scene: Gameplay", "Clip it"]);
        var view = new HotkeysView();
        var window = Open(view, vm);

        vm.AddHotkeyCommand.Execute(null);
        var item = Assert.Single(vm.Hotkeys);
        Assert.True(vm.IsRecording);
        view.Focus();
        Pump();
        window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);   // modifier alone: keep waiting
        Assert.True(vm.IsRecording);
        window.KeyPress(Key.F5, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F5, null);
        Pump();
        Assert.False(vm.IsRecording);
        Assert.Equal("Ctrl+Shift+F5", item.Gesture);
        item.Name = "Clip";
        item.Action = "Clip it";
        await WaitFor(() => _hotkeys.Applied.LastOrDefault()?.Any(r => r.Gesture.ToString() == "Ctrl+Shift+F5") == true);
        await WaitFor(() => { Pump(); return item.Registered; });
        Assert.Equal("Registered", item.State);
        Assert.Equal("Clip it", service.Hotkeys.Single().Action);

        vm.AddHotkeyCommand.Execute(null);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Pump();
        Assert.False(vm.IsRecording);
        vm.Hotkeys[1].Gesture = "Ctrl+Nope";
        Assert.Contains("not a supported key", vm.Hotkeys[1].GestureError);
        vm.Hotkeys[1].Enabled = false;

        vm.NotificationTarget = "In-app";
        vm.WatchClipboard = true;
        Assert.Equal(NotificationTarget.InApp, Get<JsonFile<DesktopSettings>>().Value.NotificationTarget);
        Assert.True(Get<JsonFile<DesktopSettings>>().Value.WatchClipboard);

        var pressed = new List<string>();
        using var _ = Bus.Subscribe(e => { if (e.Type == HotkeyEvents.Pressed) pressed.Add((string)e.Args["hotkey"]!); });
        item.TestCommand.Execute(null);
        Assert.Equal(["Ctrl+Shift+F5"], pressed);
        Pump();
        SaveBothThemes(window, "hotkeys");

        vm.Hotkeys[1].RemoveCommand.Execute(null);
        Assert.Single(service.Hotkeys);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void In_app_toast_renders_and_headless_clipboard_reports_unavailable()
    {
        var toast = AvaloniaToastPresenter.CreateWindow(new DesktopNotification("Alice followed!", "Welcome to the stream, Alice.") { DurationSeconds = 5 });
        toast.Show();
        Pump();
        Assert.True(toast.Topmost);
        Assert.False(toast.ShowActivated);
        Assert.True(toast.Bounds.Height > 0);
        SaveBothThemes(toast, "toast");
        toast.Close();

        // The headless test app has no desktop lifetime, like headless mode: the services say so instead of crashing.
        Assert.False(new AvaloniaClipboardService().IsAvailable);
        Assert.False(new AvaloniaToastPresenter().IsAvailable);
        AssertNoBindingErrors();
    }

    private static async Task WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met");
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Stream_data_page_lists_edits_and_removes_stored_events()
    {
        using var store = new Cuebot.Core.Overlays.Session.SessionDataStore(null, Get<Cuebot.Core.Logging.AppLog>(), Bus,
            new Cuebot.Core.Overlays.OverlayFeed(Get<Cuebot.Core.Logging.AppLog>()), null);
        var now = DateTimeOffset.UtcNow;
        void Tip(string name, double amount, bool test = false, string listener = "tip-latest", string service = "StreamElements") =>
            store.Record(new Cuebot.Core.Overlays.Events.OverlayAlert(listener, new System.Text.Json.Nodes.JsonObject
                { ["name"] = name, ["amount"] = amount }) { IsTest = test }, service, now);
        Tip("Alice", 5);
        Tip("Bob", 20);
        Tip("Sample", 500, test: true);
        Tip("Cheerer", 100, listener: "cheer-latest", service: "twitch");

        var vm = new StreamDataViewModel(store);
        var window = Open(new StreamDataView(), vm);
        Pump();
        Assert.Equal(4, vm.Rows.Count);
        Assert.Contains("1 of them test events", vm.Summary);
        Assert.Equal("Test · This stream only", vm.Rows.Single(r => r.Name == "Sample").Badges);
        Assert.Contains("15 minutes after", vm.ResetText);
        vm.Selected = vm.Rows.Single(r => r.Name == "Bob");
        vm.OverrideBoardPeriod = "All time";
        Assert.Contains("Top donation (all time): Bob (20)", vm.CurrentValues);
        SaveBothThemes(window, "stream-data");

        vm.TypeFilter = "tip";
        Assert.Equal(3, vm.Rows.Count);
        vm.TypeFilter = StreamDataViewModel.Everything;

        // Removing all test events needs a second click.
        vm.RemoveTestEventsCommand.Execute(null);
        Assert.Equal(4, vm.Rows.Count);
        vm.RemoveTestEventsCommand.Execute(null);
        Pump();
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("Cheerer", store.Snapshot()["cheer-latest"]!["name"]!.GetValue<string>());

        // Edit Bob's tip down: the top donation moves to Alice.
        vm.Selected = vm.Rows.Single(r => r.Name == "Bob");
        vm.EditAmount = 2;
        vm.SaveEditCommand.Execute(null);
        Pump();
        Assert.Equal("Alice", store.Snapshot()["tip-alltime-top-donation"]!["name"]!.GetValue<string>());
        Assert.Equal(7.0, Cuebot.Core.Overlays.Events.OverlayAlerts.NumberOf(store.Snapshot()["tip-total"]!["amount"]));

        // Overrides and the reset setting.
        vm.OverrideType = "tip";
        vm.ClearLatestCommand.Execute(null);
        Assert.Equal("", store.Snapshot()["tip-latest"]!["name"]!.GetValue<string>());
        vm.ResetMode = StreamDataViewModel.ResetModes[1];
        Assert.Equal(Cuebot.Core.Overlays.Session.SessionResetMode.Manual, store.ResetMode);
        Pump();
        Assert.Contains("only start again when you reset", vm.ResetText);

        // Backup round trip.
        var backup = vm.Export();
        vm.Selected = vm.Rows.Single(r => r.Name == "Alice");
        vm.RemoveSelectedCommand.Execute(null);
        Pump();
        Assert.Equal(2, vm.Rows.Count);
        vm.Import(backup, "backup.json");
        Pump();
        Assert.Equal(3, vm.Rows.Count);
        Assert.Contains("Restored", vm.Status);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Top_spenders_calendar_knows_the_day_after_a_night_with_Cuebot_open()
    {
        using var ledger = new Cuebot.Core.Spending.SpendingLedger(new AppPaths(_dataDir), null, Bus, Get<Cuebot.Core.Logging.AppLog>(), new FixedRates());
        var today = new DateTime(2026, 3, 10);
        var vm = new TopSpendersViewModel(ledger, () => today);
        var window = Open(new TopSpendersView(), vm);
        var from = window.GetVisualDescendants().OfType<CalendarDatePicker>().Single(p => p.Name == "FromDay");

        today = new DateTime(2026, 3, 11);   // past midnight before the first use
        vm.Period = TopSpendersViewModel.DateRange;
        Assert.Equal((new DateTime(2026, 3, 5), new DateTime(2026, 3, 11)), (vm.From, vm.To));

        today = new DateTime(2026, 3, 12);   // and again, with the page left on the range
        from.IsDropDownOpen = true;
        Pump();
        Assert.Equal(new DateTime(2026, 3, 12), from.DisplayDateEnd);
        from.IsDropDownOpen = false;
        vm.To = new DateTime(2026, 3, 12);
        Assert.StartsWith("Nobody spent anything from 5 Mar 2026", vm.Summary);

        vm.Period = TopSpendersViewModel.SinceDate;   // not used before: the last seven days as of now
        Assert.Equal(new DateTime(2026, 3, 6), vm.From);
        vm.Period = TopSpendersViewModel.DateRange;   // used before: as it was left
        Assert.Equal((new DateTime(2026, 3, 5), new DateTime(2026, 3, 12)), (vm.From, vm.To));
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Top_spenders_page_counts_the_days_picked_in_the_calendar()
    {
        using var ledger = new Cuebot.Core.Spending.SpendingLedger(new AppPaths(_dataDir), null, Bus, Get<Cuebot.Core.Logging.AppLog>(), new FixedRates());
        var vm = new TopSpendersViewModel(ledger);
        var window = Open(new TopSpendersView(), vm);
        var from = window.GetVisualDescendants().OfType<CalendarDatePicker>().Single(p => p.Name == "FromDay");
        var to = window.GetVisualDescendants().OfType<CalendarDatePicker>().Single(p => p.Name == "ToDay");
        Assert.False(from.IsEffectivelyVisible || to.IsEffectivelyVisible);   // the calendar shows only when it is asked for

        DateTimeOffset Noon(int day) => new(new DateTime(2026, 3, day, 12, 0, 0, DateTimeKind.Local));
        void Buy(string user, double amount, int day) =>
            ledger.Record(new FeedItem("Twitch", FeedKind.Tip, user, "", Noon(day)) { Spend = FeedSpend.Money(amount, "USD", "Tip") });
        Buy("Ann", 5, 2);
        Buy("Ben", 7, 4);
        Buy("Cat", 9, 6);
        Buy("Ann", 1, 6);
        await ledger.RatesTask;

        vm.Period = TopSpendersViewModel.SinceDate;
        Pump();
        Assert.True(from.IsEffectivelyVisible);
        Assert.False(to.IsEffectivelyVisible);
        from.SelectedDate = new DateTime(2026, 3, 4);
        Pump();
        Assert.Equal(["Cat", "Ben", "Ann"], vm.Rows.Select(r => r.User));
        Assert.Equal("3 spender(s) since 4 Mar 2026, $17.00 in all.", vm.Summary);

        vm.Period = TopSpendersViewModel.DateRange;
        Pump();
        Assert.True(from.IsEffectivelyVisible && to.IsEffectivelyVisible);
        Assert.Equal(DateTime.Today.AddDays(-6), from.SelectedDate);   // the range has its own dates, at first the last seven days
        Assert.Equal(DateTime.Today, to.SelectedDate);
        from.SelectedDate = new DateTime(2026, 3, 2);
        to.SelectedDate = new DateTime(2026, 3, 4);
        Pump();
        Assert.Equal(["Ben", "Ann"], vm.Rows.Select(r => r.User));
        Assert.Contains("from 2 Mar 2026 to 4 Mar 2026", vm.Summary);
        SaveBothThemes(window, "top-spenders-range");

        // Removing only touches the days on screen.
        vm.Selected = vm.Rows[1];
        vm.RemoveSelectedCommand.Execute(null);
        Pump();
        Assert.Equal(["Ben"], vm.Rows.Select(r => r.User));
        Assert.Equal(1, ledger.Top(SpendingPeriod.AllTime).Spenders.Single(s => s.User == "Ann").Total);

        to.SelectedDate = new DateTime(2026, 3, 1);   // before the first day: that one follows
        Pump();
        Assert.Equal(new DateTime(2026, 3, 1), from.SelectedDate);
        Assert.Equal("Nobody spent anything on 1 Mar 2026.", vm.Summary);

        vm.Period = TopSpendersViewModel.SinceDate;
        Assert.Equal(new DateTime(2026, 3, 4), vm.From);   // what was picked before
        vm.Period = TopSpendersViewModel.DateRange;
        Assert.Equal((new DateTime(2026, 3, 1), new DateTime(2026, 3, 1)), (vm.From, vm.To));

        Assert.Equal(DateTime.Today, to.DisplayDateEnd);
        vm.To = DateTime.Today.AddDays(1);
        Assert.True(vm.IsEmpty);
        Assert.Equal("Choose today or an earlier date.", vm.Summary);
        vm.To = new DateTime(2026, 3, 6);
        Assert.False(vm.IsEmpty);
        vm.Selected = vm.Rows[0];
        from.SelectedDate = null;
        Pump();
        Assert.True(vm.IsEmpty);
        Assert.Equal("Choose a date.", vm.Summary);
        vm.RemoveSelectedCommand.Execute(null);   // without dates nothing is removed
        Assert.Equal(3, ledger.Top(SpendingPeriod.AllTime).Spenders.Count);

        // Chosen from the list, the calendar opens by itself; stepping through with the arrow keys leaves it closed.
        from.SelectedDate = new DateTime(2026, 3, 1);
        var periods = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PeriodBox");
        vm.Period = TopSpendersViewModel.Periods[0];
        Pump();
        Assert.False(from.IsDropDownOpen);
        periods.IsDropDownOpen = true;
        Pump();
        periods.SelectedItem = TopSpendersViewModel.DateRange;
        periods.IsDropDownOpen = false;
        Pump();
        Assert.True(from.IsDropDownOpen);
        SaveBothThemes(window, "top-spenders-calendar");
        from.IsDropDownOpen = false;
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Top_spenders_page_lists_spenders_per_period_and_platform_and_saves_settings()
    {
        var rates = new FixedRates();
        using var ledger = new Cuebot.Core.Spending.SpendingLedger(new AppPaths(_dataDir), null, Bus, Get<Cuebot.Core.Logging.AppLog>(), rates);
        var vm = new TopSpendersViewModel(ledger);
        var window = Open(new TopSpendersView(), vm);
        Assert.True(vm.IsEmpty);
        Assert.Contains("No stream yet", vm.RatesText);

        var now = DateTimeOffset.UtcNow;
        ledger.Record(new FeedItem("Twitch", FeedKind.StreamOnline, "", "Stream went live", now));
        await ledger.RatesTask;
        ledger.Record(new FeedItem("Twitch", FeedKind.Tip, "Bitty", "", now) { Spend = FeedSpend.Units(SpendUnit.Bits, 2500, "Cheer") });
        ledger.Record(new FeedItem("YouTube", FeedKind.Tip, "Euro", "", now) { Spend = FeedSpend.Money(18, "EUR", "Super Chat") });
        ledger.Record(new FeedItem("Twitch", FeedKind.GiftSubscription, "Gifter", "", now) { Spend = FeedSpend.Units(SpendUnit.GiftSubscription, 2, "Gift subs", "1") });
        Pump();
        Assert.Equal(["Bitty", "Euro", "Gifter"], vm.Rows.Select(r => r.User));   // $25 of bits, €18 = $20, 2 × $4.99
        Assert.Equal("$25.00", vm.Rows[0].Total);
        Assert.Equal("$20.00", vm.Rows[1].Total);
        Assert.Contains("locked", vm.RatesText);
        Assert.Equal(["All platforms", "Twitch", "YouTube"], vm.Platforms);
        SaveBothThemes(window, "top-spenders");

        vm.Platform = "Twitch";
        Assert.Equal(["Bitty", "Gifter"], vm.Rows.Select(r => r.User));
        vm.Period = "This year";
        Assert.Equal(2, vm.Rows.Count);
        vm.Selected = vm.Rows[1];
        vm.RemoveSelectedCommand.Execute(null);
        Pump();
        Assert.Equal(["Bitty"], vm.Rows.Select(r => r.User));

        vm.Currency = "eu";
        Assert.NotEmpty(vm.CurrencyError);
        Assert.Equal("USD", ledger.Settings.Currency);
        vm.Currency = "eur";
        vm.TwitchTier1Usd = 5.99m;
        vm.IncludeCharity = true;
        vm.IgnoredUsers = "Anonymous, @TestAccount";
        var saved = ledger.Settings;
        Assert.Equal("EUR", saved.Currency);
        Assert.Equal(5.99, saved.TwitchTier1Usd);
        Assert.True(saved.IncludeCharity);
        Assert.Equal(["Anonymous", "TestAccount"], saved.IgnoredUsers);
        Pump();
        Assert.Equal("€22.50", vm.Rows.Single().Total);   // $25 shown in euros with the stream's locked rate

        vm.ClearAllCommand.Execute(null);
        Assert.True(vm.ConfirmClear);
        vm.ClearAllCommand.Execute(null);
        Pump();
        Assert.True(vm.IsEmpty);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Subathon_and_goals_page_runs_timers_and_keeps_goal_steps_in_order()
    {
        using var service = new Cuebot.Core.Subathon.SubathonService(new AppPaths(_dataDir), null, Bus, Get<Cuebot.Core.Logging.AppLog>());
        var vm = new SubathonGoalsViewModel(service);
        var window = Open(new SubathonGoalsView(), vm);
        Assert.True(vm.HasNoTimers);
        Assert.True(vm.HasNoGoals);

        vm.AddTimerCommand.Execute(null);
        Pump();
        var timer = Assert.Single(vm.Timers);
        Assert.Equal(("4:00:00", "Not started"), (timer.TimeText, timer.StateText));
        timer.StartingMinutes = 90;
        timer.StartCommand.Execute(null);
        timer.AdjustMinutes = 10;
        timer.AddTimeCommand.Execute(null);
        Pump();
        Assert.Equal("Running", timer.StateText);
        Assert.Matches(@"^1:(40:00|39:5\d)$", timer.TimeText);   // 90 + 10 minutes, rounded up, a moment later
        timer.Values.TwitchTier1 = 120;
        timer.Multiplier = 2;
        var saved = service.Timer("")!;
        Assert.Equal((5400.0, 120.0, 2.0), (saved.InitialSeconds, saved.Values.TwitchTier1, saved.Multiplier));
        timer.Values.Redemptions = "Add a minute = 60\nbroken line";
        Assert.NotEmpty(timer.Values.RedemptionsError);
        timer.Values.Redemptions = "Add a minute = 60";
        Assert.Equal(60, Cuebot.Core.Subathon.SubathonService.RewardValue(service.Timer("")!.Values, "add a minute"));
        timer.PauseCommand.Execute(null);
        Pump();
        Assert.Equal("Paused", timer.StateText);
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
        Pump();
        SaveBothThemes(window, "subathon-timers");

        vm.AddGoalCommand.Execute(null);
        Pump();
        Assert.Equal(1, vm.SelectedTabIndex);
        var goal = Assert.Single(vm.Goals);
        Assert.Equal(["First goal", "Second goal"], goal.Steps.Select(r => r.Name));
        goal.AddStepCommand.Execute(null);
        goal.Steps[^1].Points = 5;
        goal.Steps[^1].Name = "Hydrate";
        Pump();
        Assert.Equal(["Hydrate", "First goal", "Second goal"], goal.Steps.Select(r => r.Name));   // kept in order by points
        goal.AdjustPoints = 12;
        goal.AddPointsCommand.Execute(null);
        Pump();
        Assert.Equal("12 points", goal.PointsText);
        Assert.Contains("Second goal at 20 (8 to go)", goal.NextText);
        Assert.Equal([true, true, false], goal.Steps.Select(r => r.Reached));
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
        Pump();
        SaveBothThemes(window, "subathon-goals");

        goal.RemoveCommand.Execute(null);
        goal.RemoveCommand.Execute(null);
        Pump();
        Assert.Empty(vm.Goals);
        Assert.Empty(service.Goals());
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public void Subathon_history_lists_changes_and_corrects_them()
    {
        using var service = new Cuebot.Core.Subathon.SubathonService(new AppPaths(_dataDir), null, Bus, Get<Cuebot.Core.Logging.AppLog>());
        var vm = new SubathonGoalsViewModel(service);
        var window = Open(new SubathonGoalsView(), vm);
        vm.AddTimerCommand.Execute(null);
        Pump();
        var timer = Assert.Single(vm.Timers);
        timer.StartingMinutes = 60;
        timer.Values.PerCurrencyUnit = 60;
        var throne = timer.Values.MoneySources.Single(r => r.Name == "Throne");
        throne.Value = 10;
        Assert.Equal(10, service.Timer("")!.Values.MoneyValue("throne"));
        timer.StartCommand.Execute(null);

        void Money(double amount, string platform, string user, bool test = false) =>
            Bus.Publish(new Cuebot.Core.Events.BotEvent(Cuebot.Core.Spending.SpendingEvents.Recorded, new Dictionary<string, object?>
            {
                ["user"] = user, ["platform"] = platform, ["label"] = "Donation", ["unit"] = "Money", ["quantity"] = amount, ["amount"] = amount,
                ["currency"] = "USD", ["isTest"] = test,
            }));
        throne.Value = 10;
        timer.Values.MoneySources.Single(r => r.Name == "Fourthwall").Value = 20;
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = expander.Header is "What events add (seconds)";
        Pump();
        window.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content is string text && text.StartsWith("Gift subs", StringComparison.Ordinal)).BringIntoView();
        Pump();
        SaveBothThemes(window, "subathon-money");
        Money(20, "Throne", "PixelPanda");
        Money(5, "Ko-fi", "CozyCass");
        Money(5, "Ko-fi", "Test viewer", test: true);
        Pump();

        vm.SelectedTabIndex = 2;
        var history = vm.History;
        Assert.Equal(["Test viewer", "CozyCass", "PixelPanda"], history.Rows.Select(r => r.Who));
        Assert.Equal("Donation, $20.00", history.Rows[^1].What);
        Assert.Equal("+0:03:20", history.Rows[^1].Change);
        Assert.Contains("3 change(s), +0:13:20, $30.00 in purchases", history.Summary);
        Assert.Contains("Throne: 1 · $20.00 · +0:03:20", history.BySource);

        history.SourceFilter = "Throne";
        var panda = Assert.Single(history.Rows);
        history.Selected = panda;
        history.EditAmount = 2;
        history.SaveEditCommand.Execute(null);
        Pump();
        Assert.Contains("was changed to match", history.Status);
        Assert.Equal(20, service.History(new Cuebot.Core.Subathon.HistoryFilter(Source: "Throne")).Single().Value);

        history.SourceFilter = Cuebot.App.ViewModels.Extras.SubathonHistoryViewModel.AllSources;
        history.RemoveTestEntriesCommand.Execute(null);
        history.RemoveTestEntriesCommand.Execute(null);
        Pump();
        Assert.Contains("Removed 1 test change", history.Status);
        Assert.Contains("Removed", history.Rows.First(r => r.Who == "Test viewer").Badges);

        history.AddValue = 120;
        history.AddName = "NightOwlNora";
        history.AddNote = "At the meetup";
        history.AddCorrectionCommand.Execute(null);
        Pump();
        Assert.Equal("At the meetup", history.Rows[0].What);
        Assert.Equal("By hand", history.Rows[0].Source);

        history.Period = "Today";
        Assert.NotEmpty(history.FromFilter);
        Pump();
        SaveBothThemes(window, "subathon-history");
        AssertNoBindingErrors();
        window.Close();
    }

    private sealed class FixedRates : Cuebot.Core.Spending.IExchangeRateSource
    {
        public Task<Cuebot.Core.Spending.ExchangeRateTable?> FetchAsync(string baseCurrency, CancellationToken ct) =>
            Task.FromResult<Cuebot.Core.Spending.ExchangeRateTable?>(new("USD", "2026-11-01", "Test rates",
                new Dictionary<string, double> { ["USD"] = 1, ["EUR"] = 0.9 }));
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    private sealed class FakeHotkeys : IGlobalHotkeys
    {
        private readonly List<IReadOnlyList<HotkeyRegistration>> _applied = [];

        public IReadOnlyList<IReadOnlyList<HotkeyRegistration>> Applied
        {
            get { lock (_applied) return _applied.ToArray(); }
        }

        public string BackendName => "Fake";
        public string Status => "test backend";
        public event Action<string>? Pressed { add { } remove { } }

        public Task<IReadOnlyList<HotkeyBindingResult>> ApplyAsync(IReadOnlyList<HotkeyRegistration> hotkeys, CancellationToken ct = default)
        {
            lock (_applied) _applied.Add(hotkeys);
            return Task.FromResult<IReadOnlyList<HotkeyBindingResult>>(hotkeys.Select(h => new HotkeyBindingResult(h.Id, true)).ToArray());
        }

        public void Dispose() { }
    }
}
