using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Chat;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Events;

namespace Cuebot.UiTests.Chat;

/// <summary>The Auto-moderation page in the real window (screenshots in tests/Cuebot.UiTests/screenshots).</summary>
public sealed class AutoModPageTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-automod-page-").FullName;
    private readonly AppHost _host;
    private readonly AutoModService _mod;
    private int _id;

    public AutoModPageTests()
    {
        _host = AppHost.Create(new AppPaths(_dataDir));
        _mod = _host.Get<AutoModService>();
        Directory.CreateDirectory(ScreenshotDir);
    }

    private (Window Window, MainWindowViewModel Main, AutoModViewModel Page) Open()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 1000 };
        window.Show();
        var page = vm.Pages.OfType<AutoModViewModel>().Single();
        vm.SelectedPage = page;
        CardPump.Pump();
        return (window, vm, page);
    }

    private void Say(string user, string text, string platform = "twitch") =>
        _host.Get<EventBus>().Publish(new BotEvent(platform + ".chatMessage", new Dictionary<string, object?>
        {
            ["isBroadcaster"] = false, ["isModerator"] = false, ["isVip"] = false,
            ["userId"] = "id-" + user, ["user"] = user, ["userName"] = user.ToLowerInvariant(), ["message"] = text, ["messageId"] = $"m{++_id}",
        }));

    private static AutoModRuleViewModel Rule(AutoModViewModel page, string id) => page.Rules.Single(r => r.Id == id);

    [AvaloniaFact]
    public void It_is_off_and_has_to_watch_first()
    {
        var (window, main, page) = Open();
        RadioButton Button(string name) => window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == name);
        Assert.Equal((true, false, "Off", ""), (Button("ModeOff").IsChecked == true, Button("ModeOn").IsEnabled, page.ModeStatus, page.ModeProblem));

        Button("ModeWatch").IsChecked = true;
        CardPump.Pump();
        Assert.Equal(AutoModMode.WatchOnly, _mod.Mode);
        Assert.True(Button("ModeOn").IsEnabled);
        Assert.Equal("Only watching, but every rule is off.", page.ModeProblem);
        Rule(page, AutoModRuleIds.Links).Enabled = true;
        page.Refresh();
        Assert.Equal("", page.ModeProblem);

        Button("ModeOn").IsChecked = true;
        Assert.Equal(AutoModMode.On, _mod.Mode);
        _mod.SetMode(AutoModMode.Off);   // an action did it
        page.Refresh();
        CardPump.Pump();
        Assert.True(Button("ModeOff").IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void Looking_at_the_page_saves_nothing()
    {
        var (window, main, page) = Open();
        for (var tab = 0; tab < page.SubPages.Count; tab++)
        {
            page.SelectedTab = tab;
            window.OpenCards();
        }
        main.SelectedPage = main.Pages[0];
        CardPump.Pump();
        main.SelectedPage = page;
        CardPump.Pump();
        Assert.False(File.Exists(Path.Combine(_dataDir, AutoModService.SettingsFile)));
        window.Close();
    }

    [AvaloniaFact]
    public void What_is_set_on_the_page_is_saved_and_shown_again()
    {
        var action = new ActionDefinition { Name = "Tell the mods" };
        _host.Get<ProfileService>().Profile.Actions.Add(action);
        _host.Get<ProfileService>().NotifyChanged();
        var (window, _, page) = Open();

        var words = Rule(page, AutoModRuleIds.Words);
        words.Enabled = true;
        Assert.Equal("On, but the list is empty.", words.Problem);
        words.Words = "first\n two words \n\nfirst";
        words.CatchTricks = false;
        words.SelectedAction = AutoModRuleViewModel.Actions.Single(a => a.Value == AutoModAction.Timeout);
        words.TimeoutSeconds = 600;
        words.ExemptVips = false;
        words.ExemptRegulars = true;
        words.ExemptGroups = "Friends, Artists";
        words.Message = "No, %user%";
        words.TimeoutSeconds = null;   // emptied while typing
        Assert.Equal(("Time out for 10 minutes, and a strike.", "", "2 words and phrases"), (words.Status, words.Problem, words.WordCount));

        var links = Rule(page, AutoModRuleIds.Links);
        links.Sites = "youtube.com";
        var capitals = Rule(page, AutoModRuleIds.Capitals);
        (capitals.IsPercent, capitals.Limit, capitals.MinLength) = (false, 40, 5);
        var repeats = Rule(page, AutoModRuleIds.Repeats);
        (repeats.Times, repeats.Seconds) = (4, 90);
        Rule(page, AutoModRuleIds.Length).MaxLength = 300;
        var who = Rule(page, AutoModRuleIds.WhoMayChat);
        who.Enabled = true;
        Assert.Equal("On, but nothing is chosen.", who.Problem);
        (who.AccountHours, who.FollowersOnly, who.WatchMinutes, who.SubscribersOnly) = (24, true, 30, true);
        page.AllowedWords = "first class";
        (page.StrikeDays, page.ResetStrikesAtStart, page.MaxActionsPerMinute, page.YouTubeDailyUnits, page.LogDays) = (7, true, 20, 200, 3);
        var level = page.Levels[2];
        level.SelectedAction = AutoModLevelViewModel.Actions.Single(a => a.Value == AutoModAction.Ban);
        level.SelectedRun = level.RunChoices.Single(a => a.Id == action.Id);

        var s = _mod.Settings;
        Assert.Equal(["first", "two words"], s.Words.Words);
        Assert.Equal((false, AutoModAction.Timeout, 600, "No, %user%"), (s.Words.CatchTricks, s.Words.Action, s.Words.TimeoutSeconds, s.Words.Message));
        Assert.Equal(["@Regulars", "Friends", "Artists"], s.Words.Exempt);
        Assert.Equal(["youtube.com"], s.Links.Allowed);
        Assert.Equal((false, 40, 5), (s.Capitals.IsPercent, s.Capitals.Limit, s.Capitals.MinLength));
        Assert.Equal((4, 90, 300), (s.Repeats.Times, s.Repeats.Seconds, s.Length.MaxLength));
        Assert.Equal((24, true, 30, true), (s.WhoMayChat.AccountHours, s.WhoMayChat.FollowersOnly, s.WhoMayChat.WatchMinutes, s.WhoMayChat.SubscribersOnly));
        Assert.Equal(["first class"], s.AllowedWords);
        Assert.Equal((7, true, 20, 200, 3), (s.StrikeDays, s.ResetStrikesAtStart, s.MaxActionsPerMinute, s.YouTubeDailyUnits, s.LogDays));
        Assert.Equal((AutoModAction.Ban, action.Id), (s.Strikes[2].Action, s.Strikes[2].ActionId!.Value));

        var again = new AutoModViewModel(_mod, _host.Get<ProfileService>());
        var shown = Rule(again, AutoModRuleIds.Words);
        Assert.Equal((600m, false, true, "Friends, Artists"), (shown.TimeoutSeconds, shown.ExemptVips, shown.ExemptRegulars, shown.ExemptGroups));
        Assert.Equal("Tell the mods", again.Levels[2].SelectedRun!.Name);

        // The action is deleted: the page says so and keeps the choice until another one is made.
        _host.Get<ProfileService>().Profile.Actions.Remove(action);
        _host.Get<ProfileService>().NotifyChanged();
        page.OnEntered();
        Assert.Equal("Missing action", page.Levels[2].SelectedRun!.Name);
        Assert.Equal(action.Id, _mod.Settings.Strikes[2].ActionId);
        window.Close();
    }

    [AvaloniaFact]
    public void Try_works_with_the_keyboard_in_a_narrow_window()
    {
        var (window, _, page) = Open();
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Rule(page, AutoModRuleIds.Links).Enabled = true;
        CardPump.Card(window, "automod.try").IsExpanded = true;
        CardPump.Pump();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "TryBox");
        Assert.Equal("Message to try", AutomationProperties.GetName(box));
        Assert.True(box.Bounds.Width > 100);
        Assert.True(box.Focus());
        box.Text = "example.com";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        CardPump.Pump();
        Assert.StartsWith("Links: example.com", page.TryResult);
        Assert.Empty(_mod.Log());
        window.Close();
    }

    [AvaloniaFact]
    public void A_message_can_be_tried()
    {
        var (window, _, page) = Open();
        page.TryCommand.Execute(null);
        Assert.Equal("Type a message first.", page.TryResult);
        page.TryText = "look at bad-site.com/x NOW";
        page.TryCommand.Execute(null);
        Assert.StartsWith("Every rule is off", page.TryResult);
        Rule(page, AutoModRuleIds.Links).Enabled = true;
        page.TryCommand.Execute(null);
        Assert.StartsWith("Links: bad-site.com/x. Cuebot would delete the message and give a strike.", page.TryResult);
        page.TryText = "hello there";
        page.TryCommand.Execute(null);
        Assert.Equal("This message passes.", page.TryResult);
        Assert.Empty(_mod.Log());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Strikes_and_the_log_are_shown_and_can_be_taken_back()
    {
        _mod.UpdateSettings(s =>
        {
            (s.Words.Enabled, s.Words.Words) = (true, ["badword"]);
            (s.Links.Enabled, s.Links.Allowed) = (true, ["youtube.com"]);
        });
        _mod.SetMode(AutoModMode.WatchOnly);
        Say("Robin", "badword and more");
        _mod.SetMode(AutoModMode.On);
        Say("Alex", "you badword");
        Say("Alex", "buy at cheap-site.com", "rumble");
        Say("Sam", "you badword");
        Say("Sam", "you badword again");
        await _mod.WhenIdle();
        var (window, main, page) = Open();

        page.SelectedTab = 3;
        CardPump.Pump();
        Assert.Equal(["sam", "sam", "alex", "alex", "robin"], page.Log.Select(r => r.Who.Split(' ')[0]));
        Assert.Equal("Would delete the message. Strike 1.", page.Log[^1].Outcome);
        Assert.False(page.Log[^1].CanUndo);
        bool Reads(string text) => window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text, StringComparison.Ordinal) == true);
        Assert.False(Reads("badword"));   // not on stream by accident
        page.ShowsWords = true;
        CardPump.Pump();
        Assert.True(Reads("badword"));

        await page.Log[0].UndoCommand.ExecuteAsync(null);
        Assert.Contains("Took the strike away.", page.Info);
        Assert.EndsWith("Undone.", page.Log[0].Outcome);
        Assert.False(page.Log[0].CanUndo);

        TestApp.BindingErrors.Clear();
        foreach (var (theme, suffix) in new[] { (AppTheme.Dark, ""), (AppTheme.Light, "-light") })
        {
            main.Settings.Theme = theme;
            for (var tab = 0; tab < page.SubPages.Count; tab++)
            {
                page.SelectedTab = tab;
                CardPump.Pump();
                if (tab == 1) CardPump.Card(window, "automod.rule.words").IsExpanded = true;
                else window.OpenCards();
                CardPump.Pump();
                TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, $"automod-{page.SubPages[tab].ToLowerInvariant()}{suffix}.png"));
            }
        }
        main.Settings.Theme = AppTheme.Dark;
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

        page.SelectedTab = 2;
        Assert.Equal(3, page.People.Count);   // Alex on two platforms, Sam
        page.People.Single(p => p.Name == "sam (Twitch)").ResetCommand.Execute(null);
        Assert.Equal(2, page.People.Count);
        page.AskResetCommand.Execute(null);
        Assert.True(page.IsConfirmingReset);
        page.ResetAllCommand.Execute(null);
        Assert.True(page.HasNoStrikes);
        page.SelectedTab = 3;
        page.AskClearCommand.Execute(null);
        page.ClearLogCommand.Execute(null);
        Assert.True(page.HasNoLog);

        page.OnLeft();
        Assert.False(page.ShowsWords);
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }
}
