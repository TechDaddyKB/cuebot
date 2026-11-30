using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Commands;

/// <summary>Starter commands: made together and off, previewed without sending, switched on on request, never twice.</summary>
public sealed class CommandStartersTests : IAsyncDisposable
{
    private sealed class Sender : IChatSender
    {
        public List<string> Sent { get; } = [];
        public string Platform => "Twitch";
        public bool CanSend => true;
        public Task SendAsync(string text, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(text);
            return Task.CompletedTask;
        }
    }

    private sealed class Connection(string name, bool setUp) : IConnectionStatus
    {
        public string Name => name;
        public ConnectionState State => ConnectionState.Disconnected;
        public bool IsSetUp => setUp;
        public string StatusMessage => "";
        public event Action? StatusChanged { add { } remove { } }
    }

    private readonly string _data = Directory.CreateTempSubdirectory("cuebot-starters-").FullName;
    private readonly Sender _sender = new();
    private readonly ServiceProvider _services;

    public CommandStartersTests()
    {
        _services = new ServiceCollection().AddCuebotCore(new AppPaths(_data))
            .AddSingleton<IChatSender>(_sender).AddSingleton<IConnectionStatus>(new Connection("Twitch", false)).BuildServiceProvider();
        _services.GetRequiredService<ActionEngine>().Start();
        _services.GetRequiredService<CommandService>();
    }

    private CommandStarters Starters => _services.GetRequiredService<CommandStarters>();
    private CommandStore Commands => _services.GetRequiredService<CommandStore>();
    private ProfileService Profile => _services.GetRequiredService<ProfileService>();
    private ActionEngine Engine => _services.GetRequiredService<ActionEngine>();

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        try { Directory.Delete(_data, recursive: true); } catch (IOException) { }
    }

    private void Chat(string text) => _services.GetRequiredService<EventBus>().Publish(new BotEvent(ChatHub.MessageEvent,
        new Dictionary<string, object?> { ["platform"] = "Twitch", ["user"] = "Ann", ["userId"] = "1", ["message"] = text, ["messageId"] = "m1" }));

    [Fact]
    public async Task The_first_command_is_made_off_previewed_without_sending_and_answers_only_once_turned_on()
    {
        var hello = CommandStarters.Hello;
        var published = 0;
        _services.GetRequiredService<EventBus>().Subscribe(_ => published++);
        Assert.Equal("Hello CozyCass, welcome in!", Assert.Single(Starters.Preview(hello)).Text);

        Assert.True(await Starters.CreateAsync(hello, "!hey", "Hi %user%!"));

        Assert.True(Starters.IsMade(hello));
        Assert.False(Starters.IsOn(hello));
        Assert.False(Starters.CommandOf(hello)!.Enabled);
        Assert.False(Starters.ActionOf(hello)!.Enabled);
        Assert.Equal(["!hey"], Starters.CommandOf(hello)!.Commands);
        Assert.Equal("Hi CozyCass!", Assert.Single(Starters.Preview(hello)).Text);
        Assert.Equal(0, published);
        Assert.Empty(_sender.Sent);
        Assert.Empty(Engine.History.Entries);

        Chat("!hey");
        Assert.Empty(Engine.History.Entries);

        await Starters.SetEnabledAsync(hello, true);
        Assert.True(Starters.IsOn(hello));
        Assert.Empty(Engine.History.Entries);   // turning it on runs nothing
        Chat("!hey");
        for (var i = 0; i < 200 && _sender.Sent.Count == 0; i++) await Task.Delay(10);
        Assert.Equal(["Hi Ann!"], _sender.Sent);
    }

    [Fact]
    public async Task Making_it_again_keeps_the_edits_and_adds_nothing()
    {
        var hello = CommandStarters.Hello;
        await Starters.CreateAsync(hello);
        var command = Commands.Get(hello.CommandId)!;
        command.Name = "My own name";
        command.Commands = ["!welcome"];
        Commands.Save(command);

        Assert.False(await Starters.CreateAsync(hello, "!again", "Something else"));

        Assert.Equal("My own name", Assert.Single(Commands.Snapshot).Name);
        Assert.Equal(["!welcome"], Commands.Snapshot[0].Commands);
        Assert.Single(Profile.Snapshot.Actions);
        Assert.Equal("Hello %user%, welcome in!", Profile.Snapshot.Actions[0].SubActions[0].Parameters["message"]);

        // Only a deleted half comes back, off.
        Commands.Remove(hello.CommandId);
        Assert.True(await Starters.CreateAsync(hello));
        Assert.Single(Profile.Snapshot.Actions);
        Assert.False(Assert.Single(Commands.Snapshot).Enabled);
    }

    [Fact]
    public async Task A_starter_with_something_missing_says_what_and_makes_nothing()
    {
        var uptime = CommandStarters.Templates.Single(t => t.Word == "!uptime");
        var missing = Starters.Missing(uptime);
        Assert.Contains(missing, m => m.Text.Contains("twitch.getStreamInfo"));   // the Twitch module is not loaded here
        Assert.Contains(missing, m => m.Connection == "Twitch" && m.Text.Contains("not signed in"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Starters.CreateAsync(uptime));
        Assert.Empty(Commands.Snapshot);
        Assert.Empty(Profile.Snapshot.Actions);
    }

    [Fact]
    public async Task An_empty_word_or_message_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Starters.CreateAsync(CommandStarters.Hello, " "));
        await Assert.ThrowsAsync<ArgumentException>(() => Starters.CreateAsync(CommandStarters.Hello, "two words"));
        await Assert.ThrowsAsync<ArgumentException>(() => Starters.CreateAsync(CommandStarters.Hello, "!hi", "  "));
        Assert.Empty(Profile.Snapshot.Actions);
    }

    [Fact]
    public void Another_command_with_the_word_is_named_before_turning_on()
    {
        Commands.Save(new CommandDefinition { Name = "Old hello", Commands = ["!HELLO"] });
        Assert.Contains("the command 'Old hello'", Assert.Single(Starters.Conflicts(CommandStarters.Hello)));
        Assert.Empty(Starters.Conflicts(CommandStarters.Hello, "!other"));

        var sr = CommandStarters.Templates.Single(t => t.Word == "!sr");
        Assert.Empty(Starters.Conflicts(sr));   // closed requests answer nothing
        _services.GetRequiredService<Cuebot.Core.Media.MediaRequests>().UpdateSettings(s => s.Open = true);
        Assert.Contains("Media Requests", Assert.Single(Starters.Conflicts(sr)));
    }

    [Fact]
    public void Ids_are_fixed_and_unique()
    {
        var ids = CommandStarters.All.SelectMany(s => new[] { s.CommandId, s.ActionId }).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(CommandStarters.Hello, CommandStarters.Of(CommandStarters.Hello.ActionId));
        Assert.Equal(["!uptime", "!so", "!followage", "!sr", "!points", "!quote"], CommandStarters.Templates.Select(t => t.Word));
    }

    [Fact]
    public void Events_published_while_another_is_handled_name_their_origin()
    {
        var bus = new EventBus(new AppLog());
        var first = new BotEvent("a");
        BotEvent? second = null, third = null;
        bus.Subscribe(e =>
        {
            if (e.Type == "a") bus.Publish(second = new BotEvent("b"));
            else if (e.Type == "b") bus.Publish(third = new BotEvent("c"));
        });
        bus.Publish(first);
        var later = new BotEvent("d");
        bus.Publish(later);

        Assert.Null(first.Origin);
        Assert.Same(first, second!.Origin);
        Assert.Same(first, third!.Origin);   // the first one, never a chain
        Assert.Null(later.Origin);
    }
}
