using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;

namespace Cuebot.Tests.Commands;

public sealed class CommandRoutingTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly CommandStore _store;
    private readonly GroupStore _groups;
    private readonly CommandService _service;

    public CommandRoutingTests()
    {
        _store = new(null, _log);
        _groups = new(null, _log);
        _service = new(_store, _groups, new EventBus(_log), _log, new TestClock());
    }

    private void Add(string name, string word, CommandLocation location = CommandLocation.Start,
        CommandRouting? routing = null, bool native = false, bool deny = false) =>
        _store.Save(new()
        {
            Name = name, Commands = [word], Location = location, DeniedUsers = deny ? ["1"] : [],
            ExtraRules = native ? null : new() { Routing = routing ?? new() },
        });

    private BotEvent One(string text, string id = "1") => Assert.Single(_service.Handle(Chat.Message(text, userId: id)));

    [Fact]
    public void Native_commands_still_all_fire_alongside_the_winner()
    {
        Add("short", "!a");
        Add("native", "!a", native: true);
        Add("exact", "!a b", CommandLocation.Exact);
        Add("long", "!a b");
        Add("native2", "!a", native: true);
        Assert.Equal(["native", "native2", "exact"], Names("!a b"));
        Assert.Equal(["native", "native2", "long"], Names("!a b c"));

        IEnumerable<string> Names(string text) => _service.Handle(Chat.Message(text)).Select(e => e.Args.GetString("commandName"));
    }

    [Fact]
    public void Personal_wildcard_beats_public_prefix_and_only_matches_the_platform_id()
    {
        Add("public", "!a");
        Add("mine", "a+b", CommandLocation.Anywhere, new() { AutoPrefix = true, OwnerId = "1", OwnerPlatform = "twitch" });
        Add("orphan", "!a", routing: new() { OwnerPlatform = "Twitch" });
        var hit = One("!a\tA+B  cat   dog");
        Assert.Equal("mine", hit.Args["commandName"]);
        Assert.Equal("cat dog", hit.Args["input"]);
        Assert.Equal("mine", One("!a a+b").Args["commandName"]);
        Assert.Equal("public", One("!a a+b", "2").Args["commandName"]);
        Assert.Equal("public", One("!a a+b!").Args["commandName"]);
        Assert.Equal("public", Assert.Single(_service.Handle(Chat.Message("!a a+b", platform: "Kick"))).Args["commandName"]);
    }

    [Fact]
    public void Failed_personal_winner_consumes_the_match_even_for_duplicate_words()
    {
        Add("public", "!a");
        Add("mine", "!a", CommandLocation.Anywhere, new() { OwnerId = "1", OwnerPlatform = "Twitch" });
        Add("last", "a", routing: new() { AutoPrefix = true, OwnerId = "1", OwnerPlatform = "Twitch" }, deny: true);
        var hit = One("!a");
        Assert.Equal(CommandService.DeniedEvent, hit.Type);
        Assert.Equal("last", hit.Args["commandName"]);
    }

    [Fact]
    public void Shortest_mode_keeps_empty_positions_and_literal_aliases_need_no_bang()
    {
        Add("long", "say hi", routing: new() { ShortestFirst = true });
        Add("short", "say", routing: new() { ShortestFirst = true });
        var hit = One("say hi  there");
        Assert.Equal("short", hit.Args["commandName"]);
        Assert.Equal("", hit.Args["input1"]);
        Assert.Equal("there", hit.Args["input2"]);
        Assert.Empty(_service.Handle(Chat.Message("say! hi")));
    }

    [Theory]
    [InlineData("!play ", 0)]
    [InlineData("  !PLAY 5 ", 1)]
    public void Spaces_around_a_message_are_not_words(string text, int words)
    {
        Add("play", "!play");
        Assert.Equal(words, One(text).Args["inputCount"]);
        Add("exact", "!play", CommandLocation.Exact);
        Assert.Equal("exact", One("!play ").Args["commandName"]);
    }

    [Fact]
    public void Changing_the_added_prefix_or_the_platforms_changes_what_competes()
    {
        Add("plain", "bonjour ça");
        Add("bang", "bonjour ÇA va", routing: new() { AutoPrefix = true });
        Assert.Equal("plain", One("BONJOUR ÇA va").Args["commandName"]);
        Assert.Equal("bang", One("!bonjour ça VA 👋").Args["commandName"]);
        Assert.Empty(_service.Handle(Chat.Message("!bonjour ça")));
        var bang = _store.Find("bang")!;
        bang.ExtraRules!.Routing!.AutoPrefix = false;
        bang.Sources = ["Kick"];
        _store.Save(bang);
        Assert.Equal("plain", One("bonjour ça va").Args["commandName"]);
        Assert.Equal("bang", Assert.Single(_service.Handle(Chat.Message("bonjour ça va", platform: "Kick"))).Args["commandName"]);
    }

    public void Dispose()
    {
        _service.Dispose();
        _groups.Dispose();
        _store.Dispose();
        _log.Dispose();
    }
}
