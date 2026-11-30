using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.History;
using Cuebot.App.ViewModels.Home;
using Cuebot.App.ViewModels.Kick;
using Cuebot.App.ViewModels.Servers;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests;

/// <summary>What the independent UI review of 1.1.0 found.</summary>
public sealed class UiReviewTests : IAsyncDisposable
{
    private sealed class Fake(string name, bool setUp = true) : IConnectable
    {
        public string Name => name;
        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
        public bool IsSetUp => setUp;
        public string StatusMessage { get; private set; } = "";
        public event Action? StatusChanged;

        /// <summary>What Connect does besides returning at once.</summary>
        public Action? OnConnect { get; set; }

        public void Set(ConnectionState state, string message = "")
        {
            State = state;
            StatusMessage = message;
            StatusChanged?.Invoke();
        }

        public Task ConnectAsync(CancellationToken ct = default)
        {
            OnConnect?.Invoke();
            return Task.CompletedTask;
        }

        public Task DisconnectAsync() => Task.CompletedTask;
    }

    /// <summary>Waits end at once; counts them.</summary>
    private sealed class NoWaiting(Action<int>? waited = null) : TimeProvider
    {
        public int Waits { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits++;
            waited?.Invoke(Waits);
            return base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    private readonly List<string> _folders = [];
    private readonly List<AppHost> _hosts = [];

    private AppHost Host(Fake[]? fakes = null)
    {
        var folder = Directory.CreateTempSubdirectory("cuebot-ui-review-").FullName;
        _folders.Add(folder);
        var host = AppHost.Create(new AppPaths(folder), overrides: s =>
        {
            if (fakes is null) return;
            foreach (var real in s.Where(d => d.ServiceType == typeof(IConnectionStatus)).ToList()) s.Remove(real);
            foreach (var fake in fakes) s.AddSingleton<IConnectionStatus>(fake);
        });
        _hosts.Add(host);
        return host;
    }

    private static (MainWindow Window, MainWindowViewModel ViewModel) Open(AppHost host, double width = 1360, double height = 860)
    {
        var vm = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        CardPump.Pump();
        return (window, vm);
    }

    private static T Go<T>(MainWindowViewModel vm) where T : PageViewModel
    {
        var page = vm.Pages.OfType<T>().Single();
        vm.SelectedPage = page;
        CardPump.Pump();
        return page;
    }

    private static T Named<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool Shows(Window window, string text) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible && t.Bounds.Height > 0);

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts) await host.DisposeAsync();
        CardPump.Pump();
        foreach (var folder in _folders)
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    // ---- Messages of a page are not in one of its cards ----------------------------------------------------------

    [AvaloniaFact]
    public void The_mod_portals_messages_show_while_every_card_is_folded()
    {
        var (window, vm) = Open(Host());
        var portal = Go<ModPortalViewModel>(vm);
        portal.Say("'!socials' changed since the mod asked. Approve again to use their version anyway.");
        CardPump.Pump();
        Assert.All(CardPump.Cards(window), c => Assert.False(c.IsExpanded));
        Assert.True(Shows(window, portal.Message));
        // And while the page is scrolled down to the card whose button was clicked.
        window.OpenCards();
        CardPump.Card(window, "portal.roles").BringIntoView();
        CardPump.Pump();
        var line = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == portal.Message);
        Assert.InRange(line.TranslatePoint(default, window)!.Value.Y, 0, 300);
        window.Close();
    }

    [AvaloniaFact]
    public void Kicks_results_show_without_opening_its_connection()
    {
        var (window, vm) = Open(Host());
        var kick = Go<KickViewModel>(vm);
        kick.Info = "Title updated.";
        CardPump.Pump();
        Assert.True(Shows(window, "Title updated."));
        kick.Info = "";
        kick.Error = "Kick said no.";
        CardPump.Pump();
        Assert.True(Shows(window, "Kick said no."));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<PageMessages>(), m => m.Info is { Length: > 0 });
        window.Close();
    }

    /// <summary>
    /// A line for how the last thing went, in a card of a page whose other cards have buttons of the same view model: it is
    /// hidden while that card is folded.
    /// </summary>
    [Fact]
    public void No_page_puts_its_messages_in_one_of_its_cards()
    {
        string[] always = ["Info", "Error", "Message", "Notice", "Result"], unlessInTheHeader = ["Status", "StatusMessage"];
        var problems = new List<string>();
        var views = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "Cuebot.App", "Views"), "*.axaml", SearchOption.AllDirectories))
        {
            var root = XDocument.Load(file).Root!;
            // Cards by the data they show: one view model for several cards is a page's own.
            var cards = root.Descendants().Where(e => e.Name.LocalName == "CollapsibleCard").ToList();
            if (cards.Count == 0) continue;
            views++;
            foreach (var group in cards.GroupBy(c => DataOf(c)))
                foreach (var card in group)
                {
                    if (!group.Any(other => other != card && other.Descendants().Any(e => e.Attribute("Command") is not null))) continue;
                    var header = string.Join(' ', card.Attributes().Where(a => a.Name.LocalName is "Status" or "Detail" or "Problem").Select(a => a.Value));
                    foreach (var block in card.Descendants().Where(e => e.Name.LocalName is "TextBlock" or "SelectableTextBlock"))
                    {
                        var path = PathOf(block.Attribute("Text")?.Value);
                        if (path is null || !Equals(DataOf(block), group.Key)) continue;
                        if (always.Contains(path) || unlessInTheHeader.Contains(path) && !header.Contains("{Binding " + path, StringComparison.Ordinal))
                            problems.Add($"{Path.GetFileName(file)}: {path} is in the card {card.Attribute("CardId")?.Value}; use PageMessages above the cards");
                    }
                }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(views > 40, $"only {views} views with cards");

        static string? PathOf(string? text) => text is not null && text.StartsWith("{Binding ", StringComparison.Ordinal)
            ? text["{Binding ".Length..].Split(',', '}')[0].Trim() : null;

        // The nearest element that has other data: one with a DataContext, or a template (its own copy for each item).
        static XElement? DataOf(XElement element)
        {
            for (var e = element; e is not null; e = e.Parent)
                if (e.Attribute("DataContext") is not null || e.Name.LocalName == "DataTemplate") return e;
            return null;
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Cuebot.slnx not found");
    }

    // ---- The WebSocket server's header ---------------------------------------------------------------------------

    [AvaloniaTheory]
    [InlineData(false, "127.0.0.1", false)]
    [InlineData(false, "0.0.0.0", false)]   // listens on this computer only until LAN is allowed
    [InlineData(true, "127.0.0.1", false)]
    [InlineData(true, "localhost", false)]
    [InlineData(true, "", false)]
    [InlineData(true, "::1", false)]
    [InlineData(true, "0.0.0.0", true)]
    [InlineData(true, "*", true)]
    [InlineData(true, "192.0.2.10", true)]
    public void A_server_without_a_password_is_called_open_only_when_other_devices_reach_it(bool lan, string address, bool open)
    {
        var host = Host();
        var settings = host.Get<ServerManager>().Settings;
        (settings.WebSocket.Enabled, settings.WebSocket.AuthenticationEnabled, settings.WebSocket.Password) = (true, false, "");
        var (window, vm) = Open(host);
        var servers = Go<ServersViewModel>(vm);
        servers.WebSocketAddress = address;
        servers.AllowLan = lan;
        CardPump.Pump();
        var card = CardPump.Card(window, "servers.websocket");
        Assert.Equal(open, card.HasProblem);
        Assert.Equal(open ? "Open to other devices without a password" : "On, without a password (this computer only)", card.StatusText);
        servers.RequirePasswordCommand.Execute(null);
        CardPump.Pump();
        Assert.False(card.HasProblem);
        Assert.Equal("On", card.StatusText);
        window.Close();
    }

    // ---- Connecting ----------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task A_connection_that_stays_disconnected_did_not_connect()
    {
        var time = new NoWaiting();
        var problem = await new ConnectionStatusViewModel(new Fake("Spotify")).TryConnectAsync(time);
        Assert.Equal("It did not connect.", problem);
        Assert.Equal(ConnectionStatusViewModel.SettleLimit.TotalMilliseconds / 100, time.Waits);

        var slow = new Fake("Spotify");
        slow.OnConnect = () => slow.Set(ConnectionState.Connecting);
        Assert.Equal("It is still connecting.", await new ConnectionStatusViewModel(slow).TryConnectAsync(new NoWaiting()));
    }

    [AvaloniaFact]
    public async Task A_connection_that_connects_in_the_background_is_waited_for()
    {
        var later = new Fake("Spotify");
        Assert.Null(await new ConnectionStatusViewModel(later).TryConnectAsync(new NoWaiting(n => { if (n == 30) later.Set(ConnectionState.Connected); })));

        // An error of the try before says nothing about this one, which has not begun yet.
        var again = new Fake("Spotify");
        again.Set(ConnectionState.Error, "old");
        Assert.Null(await new ConnectionStatusViewModel(again).TryConnectAsync(new NoWaiting(n => { if (n == 5) again.Set(ConnectionState.Connected); })));

        var fails = new Fake("Spotify");
        fails.Set(ConnectionState.Error, "old");
        Assert.Equal("new", await new ConnectionStatusViewModel(fails).TryConnectAsync(new NoWaiting(n => { if (n == 5) fails.Set(ConnectionState.Error, "new"); })));
    }

    [AvaloniaTheory]
    [InlineData("Twitch")]
    [InlineData("OBS")]
    public void A_retry_after_a_failure_stays_blocked_until_it_works(string name)
    {
        var fake = new Fake(name);
        var connections = new[] { new ConnectionStatusViewModel(fake) };
        var checks = new StreamChecks(connections);
        connections[0].Changed += checks.ConnectionsChanged;
        ReadinessCheck Check() => Assert.Single(checks.All(), c => c.Name.StartsWith(name, StringComparison.Ordinal));
        fake.Set(ConnectionState.Connecting);
        CardPump.Pump();
        Assert.Equal(CheckState.Unverified, Check().Evaluate().State);   // the first try: nothing is known

        fake.Set(ConnectionState.Error, "Wrong password");
        fake.Set(ConnectionState.Connecting);   // before the UI thread gets to look
        CardPump.Pump();
        Assert.Equal(CheckState.Blocked, Check().Evaluate().State);
        Assert.StartsWith("Trying to connect again.", Check().Evaluate().Detail);
        fake.Set(ConnectionState.Disconnected);
        fake.Set(ConnectionState.Connecting);
        CardPump.Pump();
        Assert.Equal(CheckState.Blocked, Check().Evaluate().State);

        fake.Set(ConnectionState.Connected);
        fake.Set(ConnectionState.Connecting);
        CardPump.Pump();
        Assert.Equal(CheckState.Unverified, Check().Evaluate().State);
    }

    [AvaloniaFact]
    public async Task The_scene_is_the_one_OBS_showed_when_asked()
    {
        var obs = new Fake("OBS");
        obs.Set(ConnectionState.Connected);
        var checks = new StreamChecks([new ConnectionStatusViewModel(obs)], askObs: _ => Task.FromResult<string?>("BRB"));
        await checks.AskObsAsync();
        // It may have changed since, so it does not say "is".
        Assert.Equal("OBS answers. It showed the scene \"BRB\" when asked.", checks.All().Single(c => c.Id == "obs").Evaluate().Detail);
    }

    // ---- Who else answers a command ------------------------------------------------------------------------------

    private static ActionDefinition Action(string name, string type, string? command, bool enabled = true, bool triggerEnabled = true)
    {
        var trigger = new TriggerDefinition { Type = type, Enabled = triggerEnabled };
        if (command is not null) trigger.Settings["command"] = command;
        return new ActionDefinition { Name = name, Enabled = enabled, Triggers = [trigger] };
    }

    [Fact]
    public void Every_platforms_command_trigger_is_a_conflict_where_the_command_listens()
    {
        var command = new CommandDefinition { Name = "Hi", Commands = ["!hi"] };
        Assert.Equal(["!hi is also answered by the action 'R' and the action 'T'. Turn one off, or viewers get two replies."],
            CommandConflicts.Find(command, [command], [Action("R", "rumble.command", "!HI "), Action("T", "twitch.command", "!hi"), Action("Off", "rumble.command", "!hi", enabled: false)]));
        command.Sources = ["Twitch"];
        Assert.Empty(CommandConflicts.Find(command, [command], [Action("R", "rumble.command", "!hi")]));
        command.Sources = ["Rumble:Message"];
        Assert.Single(CommandConflicts.Find(command, [command], [Action("R", "rumble.command", "!hi")]));
        command.Sources = ["*"];
        Assert.Single(CommandConflicts.Find(command, [command], [Action("R", "rumble.command", "!hi")]));
    }

    /// <summary>A trigger type added for another platform's chat commands must be in the list of conflicts too.</summary>
    [AvaloniaFact]
    public void No_platforms_command_trigger_is_forgotten()
    {
        var types = Host().Get<Registry>().Triggers.Where(t => t.DisplayName == "Chat command").Select(t => t.TypeId).ToList();
        Assert.Contains("rumble.command", types);
        var command = new CommandDefinition { Commands = ["!hi"] };
        foreach (var type in types) Assert.Single(CommandConflicts.Find(command, [], [Action("A", type, "!hi")]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void An_action_that_runs_for_every_command_is_a_conflict(string? setting)
    {
        foreach (var mode in new[] { CommandMode.Basic, CommandMode.Regex })
            Assert.Equal(["Every command also runs the action 'All', because no command is picked in its \"Command triggered\" trigger. Pick one, or viewers may get two replies."],
                CommandConflicts.Find(new CommandDefinition { Commands = ["!hi"], Mode = mode }, [], [Action("All", "command.triggered", setting)]));
        Assert.Empty(CommandConflicts.Find(new CommandDefinition { Commands = ["!hi"] }, [],
            [Action("Off", "command.triggered", setting, enabled: false), Action("Trigger off", "command.triggered", setting, triggerEnabled: false), Action("Own", "command.triggered", "Hi")]));
    }

    // ---- Cards that are hidden -----------------------------------------------------------------------------------

    [AvaloniaFact]
    public void A_card_asked_for_opens_once_it_or_what_it_is_in_shows()
    {
        var card = new CollapsibleCard { CardId = "test.card", Title = "Card", IsVisible = false, Content = new TextBlock { Text = "x" } };
        var around = new StackPanel { IsVisible = false, Children = { card } };
        var host = new CardHost();
        var window = new Window { Content = around, Width = 400, Height = 300 };
        CollapsibleCard.SetHost(around, host);
        window.Show();
        CardPump.Pump();
        host.Reveal("test.card");
        CardPump.Pump();
        Assert.False(card.IsExpanded);
        card.IsVisible = true;
        CardPump.Pump();
        Assert.False(card.IsExpanded);
        around.IsVisible = true;
        CardPump.Pump();
        Assert.True(card.IsExpanded);

        // Not when something else was asked for meanwhile.
        card.IsExpanded = false;
        around.IsVisible = false;
        CardPump.Pump();
        host.Reveal("test.card");
        host.ForgetPending();
        around.IsVisible = true;
        CardPump.Pump();
        Assert.False(card.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void The_jump_box_lists_the_cards_there_are_to_see()
    {
        var (window, vm) = Open(Host());
        var targets = vm.JumpTargets.ToHashSet();
        Assert.DoesNotContain("Stream apps › OBS & Streamlabs Desktop › Audio", targets);   // OBS is not connected
        var problems = new List<string>();
        var hidden = 0;
        foreach (var entry in vm.Cards.ToList())
        {
            vm.SelectedPage = vm.Dashboard;
            CardPump.Pump();
            Assert.True(vm.ShowCard(entry.Id), entry.Id);
            CardPump.Pump();
            var card = CardPump.Cards(window).SingleOrDefault(c => c.CardId == entry.Id);
            var shown = card is { IsEffectivelyVisible: true };
            if (!shown) hidden++;
            if (shown != targets.Contains(entry.JumpText)) problems.Add($"{entry.Id}: {(shown ? "shown, but not listed" : "listed, but hidden")}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(hidden > 0);
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_K_looks_again_at_what_there_is_to_jump_to()
    {
        var (window, vm) = Open(Host());
        var looks = 0;
        vm.PropertyChanged += (_, e) => looks += e.PropertyName == nameof(MainWindowViewModel.JumpTargets) ? 1 : 0;
        vm.ShortcutCommands["jump"].Execute(null);
        CardPump.Pump();
        Assert.Equal(1, looks);
        Assert.True(Named<AutoCompleteBox>(window, "Jump").IsKeyboardFocusWithin);
        window.Close();
    }

    // ---- A profile that was set up before ------------------------------------------------------------------------

    private async Task<bool> ChecklistShows(Fake[]? fakes = null, Action<BotProfile>? change = null)
    {
        var host = Host(fakes);
        if (change is not null) await host.Get<ProfileService>().EditAsync(change);
        var (window, vm) = Open(host);
        var shown = vm.Dashboard.Setup!.IsShown;
        window.Close();
        return shown;
    }

    [AvaloniaFact]
    public async Task A_new_profile_gets_the_checklist_and_one_that_works_does_not()
    {
        Assert.True(await ChecklistShows());   // with the real connections as they are at first
        Assert.True(await ChecklistShows([new Fake("Twitch", false), new Fake("HypeRate", false)]));
        Assert.True(await ChecklistShows([], p => p.Actions[0].Layout = new NodeLayout(1, 2)));   // only looked at

        Assert.False(await ChecklistShows([new Fake("HypeRate")]));
        Assert.False(await ChecklistShows([], p => p.Timers.Add(new TimerDefinition { Name = "Socials", Enabled = false })));
        Assert.False(await ChecklistShows([], p => p.Actions.Single(a => a.Name == "!hello").Enabled = true));
        Assert.False(await ChecklistShows([], p => p.Actions.Single(a => a.Name == "Cheer reaction").SubActions[0].Branches.Values.First()[0].Parameters["scene"] = "Mine"));
        Assert.False(await ChecklistShows([], p => p.Actions.Add(new ActionDefinition { Name = "Mine", Group = SampleProfile.Group })));
    }

    // ---- The Actions page's views --------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Leaving_the_Actions_page_lets_go_of_its_view()
    {
        var (window, vm) = Open(Host());
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        int Views() => new[] { (object)actions, actions.Picker }.Sum(o => Handlers(o).Count(h => h.Target is ActionsView || h.Target?.GetType().DeclaringType == typeof(ActionsView)));
        var before = Views();
        Assert.Equal(0, before);
        Go<ActionsViewModel>(vm);
        var one = Views();
        Assert.Equal(3, one);
        Assert.NotNull(actions.WriteSystemClipboard);
        for (var i = 0; i < 4; i++)
        {
            vm.SelectedPage = vm.Dashboard;
            CardPump.Pump();
            Assert.Equal(0, Views());
            Assert.Null(actions.WriteSystemClipboard);
            Assert.Null(actions.ReadSystemClipboard);
            Go<ActionsViewModel>(vm);
            Assert.Equal(one, Views());
            Assert.NotNull(actions.ReadSystemClipboard);
        }
        // The handlers of the view shown now work.
        actions.AddStepCommand.Execute(null);
        CardPump.Pump();
        Assert.True(Named<TextBox>(window, "PickerSearch").IsFocused);
        window.Close();

        static IEnumerable<Delegate> Handlers(object o)
        {
            for (var t = o.GetType(); t is not null; t = t.BaseType)
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    if (typeof(Delegate).IsAssignableFrom(f.FieldType) && f.Name is "StepShown" or "ActionSelectionRequested" or "PropertyChanged" && f.GetValue(o) is Delegate d)
                        foreach (var h in d.GetInvocationList()) yield return h;
        }
    }

    // ---- History at the smallest window --------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Historys_filters_and_inspector_fit_a_small_window()
    {
        var host = Host();
        var action = new ActionDefinition { Name = "Welcome", SubActions = [.. Enumerable.Range(0, 8).Select(_ => new SubActionDefinition { Type = "core.log", Parameters = { ["message"] = "x" } })] };
        await host.Get<ProfileService>().EditAsync(p => p.Actions.Add(action));
        var engine = host.Get<ActionEngine>();
        await engine.RunAsync(engine.Actions.Single(a => a.Id == action.Id));
        await engine.RunAsync(engine.Actions.Single(a => a.Id == action.Id));
        var (window, vm) = Open(host, 960, 600);
        var history = Go<HistoryViewModel>(vm);
        for (var i = 0; i < 200 && history.Runs.Count < 2; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            CardPump.Pump();
        }
        var filters = Named<Grid>(window, "RunFilters");
        var parts = new Control[] { Named<TextBox>(window, "SearchBox"), Named<ComboBox>(window, "StateFilterBox"), Named<Button>(window, "ClearHistoryButton") };
        Assert.All(parts, p => Assert.InRange(p.Bounds.Right, 60, filters.Bounds.Width + 1));
        Assert.True(parts[0].Bounds.Width > 200, $"search is {parts[0].Bounds.Width:0} wide");
        Assert.True(parts[0].Bounds.Bottom <= parts[1].Bounds.Top);
        Assert.False(parts[1].Bounds.Intersects(parts[2].Bounds));

        history.SelectedRun = history.Runs[0];
        CardPump.Pump();
        var inspector = Named<ScrollViewer>(window, "RunInspector");
        Assert.True(Named<ItemsControl>(window, "StepList").GetVisualAncestors().Contains(inspector));
        Assert.True(Named<Button>(window, "PreviewRunButton").GetVisualAncestors().Contains(inspector));   // scrolls away, so the steps get the room
        Assert.True(inspector.Viewport.Height > 250, $"{inspector.Viewport.Height:0}");
        inspector.Offset = new(0, 100);
        CardPump.Pump();
        Assert.True(inspector.Offset.Y > 0);
        history.SelectedRun = history.Runs[1];
        CardPump.Pump();
        Assert.Equal(0, inspector.Offset.Y);

        window.Width = 1360;
        CardPump.Pump();
        Assert.Equal(parts[0].Bounds.Center.Y, parts[1].Bounds.Center.Y, 3.0);   // one row again
        Assert.Equal(170, parts[1].Bounds.Width, 1.0);
        Cuebot.UiTests.Speech.UiPump.Save(window, "history-wide");
        window.Width = 960;
        CardPump.Pump();
        Cuebot.UiTests.Speech.UiPump.Save(window, "history-960x600");
        window.Close();
    }
}
