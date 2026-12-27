using System.IO.Compression;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Extras;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer;
using Cuebot.Core.Variables;

namespace Cuebot.UiTests;

public sealed class ChatGamesPageTests : IAsyncDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("chat-game-ui-");
    private readonly AppHost _host;

    public ChatGamesPageTests() => _host = AppHost.Create(new AppPaths(_root.FullName));

    [AvaloniaFact]
    public void Games_are_added_explicitly_and_the_tester_and_conflict_warning_cannot_charge()
    {
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        try
        {
            var page = vm.Pages.OfType<ChatGamesViewModel>().Single();
            vm.SelectedPage = page;
            var profile = _host.Get<ProfileService>();
            Assert.Null(profile.Profile.ChatGames);
            var points = _host.Get<PointsService>();
            points.Set("twitch", "42", "Rae", 100);
            var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
            Directory.CreateDirectory(dir);
            foreach (var kind in Enum.GetValues<ChatGameKind>())
            {
                page.Template = kind;
                page.AddCommand.Execute(null);
                Speech.UiPump.Pump();
                var game = page.Draft!;
                Assert.False(game.Enabled);
                var original = game.Command;
                game.Command = "!bet";
                page.SaveCommand.Execute(null);
                Assert.Contains("already in use", page.Error);
                game.Command = "!gamble";
                page.SaveCommand.Execute(null);
                Assert.Contains("already in use", page.Error);
                game.Command = original;
                page.SaveCommand.Execute(null);
                Assert.Empty(page.Error);
                page.TryGameCommand.Execute(null);
                Assert.Contains("1,000", page.Info);
                Assert.Equal(100, points.Get("twitch", "42"));
                Speech.UiPump.Pump();
                TestApp.SaveFrame(window, Path.Combine(dir, $"chat-game-{kind}.png"));
                Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
            }
            Assert.Equal(5, profile.Snapshot.ChatGames.Count);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Every_result_can_be_named_and_given_an_action_in_the_smallest_window()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm };
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        window.Show();
        try
        {
            var page = vm.Pages.OfType<ChatGamesViewModel>().Single();
            vm.SelectedPage = page;
            foreach (var kind in Enum.GetValues<ChatGameKind>())
            {
                page.Template = kind;
                page.AddCommand.Execute(null);
                Speech.UiPump.Pump();
                foreach (var name in new[] { "Result name", "Action for this result" })
                {
                    var fields = window.GetVisualDescendants().OfType<Control>()
                        .Where(c => AutomationProperties.GetName(c) == name && c.IsEffectivelyVisible).ToArray();
                    Assert.Equal(page.Results.Length, fields.Length);
                    Assert.All(fields, f => Assert.InRange(f.Bounds.Width, 100, 2000));
                }
            }
        }
        finally { window.Close(); }
    }

    [Fact]
    public async Task Real_chat_adapter_backup_and_bundle_restore_no_live_round()
    {
        var game = ChatGame.Template(ChatGameKind.Heist);
        game.Enabled = true;
        var profile = _host.Get<ProfileService>();
        var action = new ActionDefinition { Name = "Player result" };
        profile.Profile.Actions.Add(action);
        game.MinimumPlayers = 1;
        foreach (var outcome in game.Outcomes) outcome.Reply.ActionId = action.Id;
        profile.Profile.ChatGames = [game];
        profile.NotifyChanged();
        var points = _host.Get<PointsService>();
        points.Set("twitch", "42", "Rae", 100);
        _host.Get<Core.Chat.ChatHub>();
        var rounds = _host.Get<RoundCoordinator>();
        _host.Get<EventBus>().Publish(new BotEvent("twitch.chatMessage", new Dictionary<string, object?>
        {
            ["user"] = "Rae", ["userId"] = "42", ["message"] = "!heist 40", ["messageId"] = "unique",
        }));
        Assert.Equal(60, points.Get("twitch", "42"));
        var backup = _host.Backups.CreateComplete("test");
        using var zip = ZipFile.OpenRead(backup.Path);
        using var reader = new StreamReader(zip.GetEntry(UserVariables.FileName)!.Open());
        var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("openBets", text);
        Assert.DoesNotContain("recentGameMessages", text);
        var restored = new AppPaths(Path.Combine(_root.FullName, "restored"));
        await File.WriteAllTextAsync(restored.File(UserVariables.FileName), text, TestContext.Current.CancellationToken);
        using var vars = new UserVariables(restored, new());
        Assert.Equal(100L, vars.Get("twitch", "42", "points"));
        var transfer = _host.Get<TransferService>();
        var file = transfer.ExportString(new() { ChatGameIds = { game.Id } });
        Assert.DoesNotContain("Rae", TransferCodec.ToJson(TransferCodec.DecodeBundle(file)));
        await transfer.ApplyAsync(transfer.Preview(file));
        Assert.False(profile.Snapshot.ChatGames.Last().Enabled);
        var active = rounds.Status(game.Id)!;
        Assert.Equal(40, active.Held);
        Assert.True(rounds.Close(game.Id, active.Id));
        Assert.False(rounds.Close(game.Id, active.Id));
        var run = Assert.Single(_host.Get<ActionEngine>().History.Entries, e => e.ActionId == action.Id);
        Assert.Equal("outcome", run.ArgsWhenQueued["phase"]);
        Assert.Equal(points.Get("twitch", "42"), run.ArgsWhenQueued["balance"]);
    }

    [AvaloniaFact]
    public void A_balance_with_an_open_bet_cannot_be_set_too_high_by_hand_and_the_page_says_why()
    {
        var game = ChatGame.Template(ChatGameKind.Heist);
        game.Enabled = true;
        var profile = _host.Get<ProfileService>();
        profile.Profile.ChatGames = [game];
        profile.NotifyChanged();
        var points = _host.Get<PointsService>();
        points.Set("twitch", "42", "Rae", 100);
        _host.Get<Core.Chat.ChatHub>();
        _host.Get<RoundCoordinator>();
        _host.Get<EventBus>().Publish(new BotEvent("twitch.chatMessage", new Dictionary<string, object?>
        {
            ["user"] = "Rae", ["userId"] = "42", ["message"] = "!heist 40", ["messageId"] = "held",
        }));
        var page = new VariablesViewModel(_host.Get<VariableViewer>())
        {
            SelectedTabIndex = (int)VariableTab.Users, EditPlatform = "twitch", EditUserId = "42", EditName = "points",
            EditValue = "9223372036854775807",
        };
        page.SetCommand.Execute(null);
        Assert.Contains("open chat game bet", page.Status);
        Assert.Equal(60, points.Get("twitch", "42"));
        var blocked = Path.Combine(_root.FullName, UserVariables.FileName + ".tmp");
        Directory.CreateDirectory(blocked);
        page.DeleteCommand.Execute(page.UserVariables.Single(v => v.Name == "points"));
        Assert.Contains("Could not save", page.Status);
        Directory.Delete(blocked);
    }

    [Fact]
    public void A_damaged_points_file_with_bets_does_not_stop_a_backup()
    {
        var file = Path.Combine(_root.FullName, UserVariables.FileName);
        var damaged = """{"version":1,"openBets":[{"round":"6f1a1f0e""";
        File.WriteAllText(file, damaged);
        var backup = _host.Backups.CreateComplete("test");
        using var zip = ZipFile.OpenRead(backup.Path);
        using var reader = new StreamReader(zip.GetEntry(UserVariables.FileName)!.Open());
        Assert.Equal(damaged, reader.ReadToEnd());
    }

    [Fact]
    public void A_locked_result_action_cannot_run_even_after_a_win()
    {
        var profile = _host.Get<ProfileService>();
        var locked = new ActionDefinition { Name = "Waiting for review", Review = new() };
        profile.Profile.Actions.Add(locked);
        var game = ChatGame.Template(ChatGameKind.Spin);
        game.Enabled = true;
        foreach (var outcome in game.Outcomes)
        {
            outcome.Reply.ActionId = locked.Id;
            foreach (var rate in outcome.Rates.Values) rate.Return = 2;
        }
        profile.Profile.ChatGames = [game];
        profile.NotifyChanged();
        var points = _host.Get<PointsService>();
        points.Set("twitch", "42", "Rae", 100);
        _host.Get<Core.Chat.ChatHub>();
        _host.Get<RoundCoordinator>();
        var engine = _host.Get<ActionEngine>();
        _host.Get<EventBus>().Publish(new BotEvent("twitch.chatMessage", new Dictionary<string, object?>
        {
            ["user"] = "Rae", ["userId"] = "42", ["message"] = "!spin 10", ["messageId"] = "spin-result",
        }));
        Assert.Equal(110, points.Get("twitch", "42"));
        Assert.DoesNotContain(engine.History.Entries, e => e.ActionId == locked.Id);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        _root.Delete(true);
    }
}
