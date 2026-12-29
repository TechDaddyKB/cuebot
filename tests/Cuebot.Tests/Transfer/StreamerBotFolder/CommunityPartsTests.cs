using System.Diagnostics;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Users.YouTube;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.StreamerBotFolder.CommunityHarness;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

public sealed class CommunityPartsTests : IDisposable
{
    private static readonly string Tube = KeeperHarness.Id(1), OldTube = KeeperHarness.Id(2), NameTube = KeeperHarness.Id(3);
    private static readonly Guid Sb = Guid.Parse("22222222-2222-2222-2222-222222222222"), Mine = Guid.Parse("99999999-2222-2222-2222-222222222222");
    private readonly CommunityHarness _c = new();

    public void Dispose()
    {
        Assert.Empty(_c.Events);   // nothing imported fires anything
        Assert.Equal(0, _c.VariableTriggers);
        _c.Dispose();
    }

    [Fact]
    public void An_empty_folder_has_no_parts()
    {
        var source = Source();
        foreach (IStreamerBotPart part in new IStreamerBotPart[] { _c.GlobalsPart, _c.ViewersPart, _c.VariablesPart, _c.GroupsPart, _c.CountersPart, _c.QuotesPart }) Assert.Null(part.Plan(source));
    }

    // ---- global variables ----

    [Fact]
    public async Task Globals_keep_their_kind_are_saved_and_the_same_again_changes_nothing()
    {
        var source = Source(globals: [Global("deaths", 12L), Global("rate", 1.5), Global("whole", 3d), Global("on", true), Global("text", "a 07"), Global("empty", null), Global("", 1L), Global("nan", double.NaN),
            Global("list", new List<object?> { 1L, "b" })]);
        var plan = _c.GlobalsPart.Plan(source)!;
        Assert.Equal("6 saved global variables.", plan.Text);
        Assert.Equal(0, plan.Clashes);
        Assert.Contains(plan.Notes, n => n.StartsWith("1 global variable is empty", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.StartsWith("2 global variables stay out", StringComparison.Ordinal));
        Assert.Empty(_c.Globals.Snapshot());

        await Write(plan);
        Assert.Equal((12L, 1.5m, 3L, true, "a 07", "[1,\"b\"]"),
            (_c.Globals.GetValue("deaths"), _c.Globals.GetValue("rate"), _c.Globals.GetValue("whole"), _c.Globals.GetValue("on"), _c.Globals.GetValue("text"), _c.Globals.GetValue("list")));
        Assert.All(_c.Globals.Snapshot(), g => Assert.True(g.Persisted));
        Assert.Equal(Day("2026-02-01"), _c.Globals.Snapshot()[0].LastWrite);
        using (var again = new Cuebot.Core.Actions.GlobalVariables(_c.H.Paths, _c.H.Log)) Assert.Equal(12L, again.GetValue("deaths"));

        plan = _c.GlobalsPart.Plan(source)!;
        Assert.Equal(0, plan.Clashes);
        Assert.Empty((await Write(plan, replace: true)).Lines);
    }

    [Theory]
    [InlineData(false, 5L)]
    [InlineData(true, 12L)]
    public async Task A_global_with_another_value_follows_the_choice_and_undo_puts_all_back(bool replace, long expected)
    {
        _c.Globals.Put([("Deaths", new StoredVariable(5L, true, Day("2026-01-01"))), ("temp", new StoredVariable("x", false, Day("2026-01-01")))]);
        Assert.Null(_c.Globals.TrySave());
        var (file, before) = (_c.File("globals.json"), _c.Globals.Snapshot());
        var plan = _c.GlobalsPart.Plan(Source(globals: [Global("deaths", 12L), Global("new", 1L), Global("temp", "x")]))!;
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace);
        Assert.Equal(expected, _c.Globals.GetValue("deaths"));
        Assert.True(_c.Globals.IsPersisted("temp"));
        await done.Undo();
        Assert.Equal(before, _c.Globals.Snapshot());
        Assert.Equal(file, _c.File("globals.json"));
    }

    // ---- viewers ----

    [Fact]
    public async Task Viewers_come_over_and_are_put_together_with_the_known_ones()
    {
        _c.H.Users.Import([new UserRecord { Platform = "Twitch", UserId = "11", UserName = "old", DisplayName = "Old", FirstSeen = Day("2025-06-01"), LastSeen = Day("2026-01-01"), MessageCount = 40 },
            new UserRecord { Platform = "Twitch", UserId = "12", UserName = "newer", DisplayName = "Newer", FirstSeen = Day("2025-06-01"), LastSeen = Day("2026-02-25"), Roles = ChatRoles.Vip, MessageCount = 3 }]);
        Assert.Null(_c.H.Users.TrySave());
        var (file, dates) = (_c.File("users.json"), _c.File("youtube-viewers.json"));
        var source = Source(users: new
        {
            users = new object[]
            {
                User("twitch", "11", "Anna", "2026-02-20", "2024-01-01", role: 3, subscribed: true), User("twitch", "12", "Before", "2026-02-01", "2025-01-01", role: 3),
                User("youtube", Tube, "Tuber", "2026-02-20", "2025-05-05", exempt: true), User("youtube", OldTube, "Away", "2024-12-01"), User("youtube", NameTube, "OnlyName", "2026-01-01"),
                User("twitch", "13", "NoDates", "0001-01-01"), User("trovo", "5", "Other", "2026-02-20"), User("twitch", "", "NoId", "2026-02-20"), "broken",
            },
        });
        var plan = _c.ViewersPart.Plan(source)!;
        Assert.Equal("4 viewers: names, first and last time seen, roles.", plan.Text);
        Assert.Equal(0, plan.Clashes);
        Assert.Equal(5, plan.Notes.Count);   // too old, only a name, other platform, unusable, exempt
        Assert.Contains(plan.Notes, n => n.StartsWith("1 YouTube viewer was not active for 12 months", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.StartsWith("2 viewers have no usable account", StringComparison.Ordinal));
        Assert.Equal(2, _c.H.Users.Count);

        var done = await Write(plan);
        Assert.Equal(["2 new viewers came over.", "2 viewers Cuebot knew already were put together with Streamer.bot's."], done.Lines);
        Assert.Empty(done.ToDo!);
        var anna = _c.H.Users.Get("twitch", "11")!;
        Assert.Equal(("anna", "Anna", Day("2024-01-01"), Day("2026-02-20"), 40L, ChatRoles.Moderator | ChatRoles.Subscriber), (anna.UserName, anna.DisplayName, anna.FirstSeen, anna.LastSeen, anna.MessageCount, anna.Roles));
        var newer = _c.H.Users.Get("twitch", "12")!;
        Assert.Equal(("newer", Day("2025-01-01"), Day("2026-02-25"), ChatRoles.Vip), (newer.UserName, newer.FirstSeen, newer.LastSeen, newer.Roles));
        Assert.Equal(1, _c.H.Users.Get("youtube", Tube)!.MessageCount);
        Assert.Equal(default, _c.H.Users.Get("twitch", "13")!.LastSeen);
        Assert.Null(_c.H.Users.Get("youtube", OldTube));
        Assert.False(_c.H.Users.HasSpoken("twitch", "11"));
        Assert.Null(_c.H.Users.CurrentChatter("twitch", "11"));   // a file confirms no rights
        Assert.Contains(Tube, _c.File("youtube-viewers.json"));

        var written = _c.File("users.json");
        await (await Write(_c.ViewersPart.Plan(source), replace: true)).Undo();
        Assert.Equal(written, _c.File("users.json"));
        await done.Undo();
        Assert.Equal(file, _c.File("users.json"));
        Assert.DoesNotContain(Tube, _c.File("youtube-viewers.json"));
        Assert.Equal(2, _c.H.Users.Count);
        Assert.DoesNotContain(Tube, dates);
    }

    [Fact]
    public void What_the_platform_said_in_this_session_is_not_replaced_by_a_file()
    {
        using var users = new UserRegistry(null, new Cuebot.Core.Events.EventBus(_c.H.Log), _c.H.Log, _c.H.Clock);
        users.Handle(Cuebot.Tests.Commands.Chat.Message("hi", "Anna", "11", "Twitch", ChatRoles.Vip, new() { ["isModerator"] = false, ["isBroadcaster"] = false }));
        users.Import([new UserRecord { Platform = "Twitch", UserId = "11", UserName = "anna", DisplayName = "Anna", LastSeen = _c.H.Clock.Now.AddHours(1), Roles = ChatRoles.Moderator }]);
        Assert.Equal(ChatRoles.Vip, users.CurrentChatter("twitch", "11")!.Roles);
    }

    [Fact]
    public async Task Youtube_viewers_who_were_away_a_while_get_time_to_be_checked()
    {
        _c.H.YouTube.IsSignedIn = false;
        var source = Source(users: new { users = new[] { User("youtube", Tube, "Tuber", "2025-12-01") } }, userGlobals: [UserGlobal("youtube", Tube, "coins", 50L), UserGlobal("youtube", OldTube, "coins", 9L, "2025-01-01")]);
        var viewers = await Write(_c.ViewersPart.Plan(source));
        Assert.Contains("Sign in to YouTube", Assert.Single(viewers.ToDo!));
        var plan = _c.VariablesPart.Plan(source)!;
        Assert.Contains(plan.Notes, n => n.Contains("not active for 12 months and stays out, with their variables", StringComparison.Ordinal));
        Assert.Equal(viewers.ToDo, (await Write(plan)).ToDo);
        Assert.Null(_c.H.Variables.Get("youtube", OldTube, "coins"));

        await _c.H.Run();
        Assert.Equal(50L, _c.H.Variables.Get("youtube", Tube, "coins"));
        _c.H.YouTube.IsSignedIn = true;
        await _c.H.Days(1);
        Assert.Single(_c.H.YouTube.Calls);
        await _c.H.Days(10);
        Assert.Equal(50L, _c.H.Variables.Get("youtube", Tube, "coins"));
        Assert.NotNull(_c.H.Users.Get("youtube", Tube));
    }

    [Fact]
    public async Task Who_was_erased_in_Cuebot_does_not_come_back()
    {
        _c.Erased.Add("twitch:11");
        var source = Source(users: new { users = new[] { User("twitch", "11", "Anna", "2026-02-20"), User("twitch", "12", "Ben", "2026-02-20") } }, userGlobals: [UserGlobal("twitch", "11", "coins", 50L), UserGlobal("twitch", "12", "coins", 5L)]);
        var (viewers, variables) = (_c.ViewersPart.Plan(source), _c.VariablesPart.Plan(source));
        Assert.Contains("1 viewer was erased in Cuebot and stays out.", viewers!.Notes);
        _c.Erased.Add("twitch:12");   // after the preview
        await Write(viewers);
        await Write(variables);
        Assert.Equal(0, _c.H.Users.Count);
        Assert.Empty(_c.H.Variables.Snapshot());
    }

    // ---- viewer variables ----

    [Fact]
    public async Task Viewer_variables_are_found_by_account_and_by_name_like_imported_code_does()
    {
        var source = Source(users: new { users = new[] { User("twitch", "11", "Anna", "2026-02-20") } }, userGlobals: [
            UserGlobal("twitch", "11", "coins", 50d), UserGlobal("twitch", "12", "coins", 7L), UserGlobal("twitch", "11", "title", "the {brave}"), UserGlobal("twitch", "11", "none", null),
            UserGlobal("trovo", "11", "coins", 1L), UserGlobal("twitch", "11", "", 1L), UserGlobal("twitch", "", "coins", 1L), UserGlobal("twitch", "11", "Coins", 40L, "2026-01-01")]);
        var plan = _c.VariablesPart.Plan(source)!;
        Assert.Equal("3 saved variables of 2 viewers.", plan.Text);
        Assert.Contains(plan.Notes, n => n.StartsWith("The variable \"coins\" looks like loyalty points.", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.StartsWith("4 viewer variables stay out", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.StartsWith("1 viewer variable is empty", StringComparison.Ordinal));
        await Write(plan);
        Assert.Equal((50L, "the {brave}"), (_c.H.Variables.Get("twitch", _c.H.Variables.FindUserId("twitch", "Anna")!, "coins"), _c.H.Variables.Get("twitch", "11", "title")));
        Assert.All(_c.H.Variables.Snapshot(), v => Assert.True(v.Persisted));

        plan = _c.VariablesPart.Plan(source)!;
        Assert.Equal(0, plan.Clashes);
        Assert.Empty((await Write(plan, replace: true)).Lines);

        using var again = new UserVariables(_c.H.Paths, _c.H.Log);
        Assert.Equal(50L, again.Get("twitch", "11", "coins"));
    }

    [Theory]
    [InlineData(false, 100L)]
    [InlineData(true, 50L)]
    public async Task A_viewer_variable_with_another_value_follows_the_choice_and_undo_puts_all_back(bool replace, long expected)
    {
        _c.H.Variables.SetMany("points", [("twitch", "11", "Anna", 100L)], persist: true);
        _c.H.Variables.FlushChecked();
        var (file, before) = (_c.File(UserVariables.FileName), _c.H.Variables.Snapshot());
        var plan = _c.VariablesPart.Plan(Source(userGlobals: [UserGlobal("twitch", "11", "Points", 50L), UserGlobal("twitch", "12", "points", 7L), UserGlobal("youtube", Tube, "points", 7L)]))!;
        Assert.Equal(1, plan.Clashes);
        Assert.Contains(plan.Notes, n => n.StartsWith("Cuebot keeps its points in the variable", StringComparison.Ordinal));
        var done = await Write(plan, replace);
        Assert.Equal((expected, 7L), (_c.H.PointsOf("11", "twitch"), _c.H.PointsOf("12", "twitch")));
        await done.Undo();
        Assert.Equal(before.Select(v => (v.UserId, v.UserName, v.Value, v.LastWrite)), _c.H.Variables.Snapshot().Select(v => (v.UserId, v.UserName, v.Value, v.LastWrite)));
        Assert.Equal(file, _c.File(UserVariables.FileName), ignoreCase: true);
        Assert.DoesNotContain(Tube, _c.File("youtube-viewers.json"));
    }

    // ---- groups ----

    [Fact]
    public async Task Groups_come_with_their_members_whatever_the_likely_layout()
    {
        var users = new[] { User("twitch", "11", "Anna", "2026-02-20"), User("youtube", Tube, "Tuber", "2026-02-20"), User("twitch", "77", "Same", "2026-02-20"), User("kick", "77", "Same", "2026-02-20") };
        var source = Source(users: new
        {
            users,
            groups = new object[]
            {
                new { id = "a", name = "Crew", bots = true, users = new object[] { new { id = "11", type = "twitch", login = "anna" }, Tube, "77", new { Id = "55", Platform = "Twitch", UserName = "Zoe" } } },
                new { Name = "Empty", Members = Array.Empty<object>() }, new { id = "nameless" },
            },
        });
        var plan = _c.GroupsPart.Plan(source)!;
        Assert.Equal("2 groups with 3 members.", plan.Text);
        Assert.Equal(3, plan.Notes.Count);   // no name, "77" on two platforms, bots
        var done = await Write(plan);
        Assert.True(_c.H.Groups.Contains("crew", "twitch", "11", ""));
        Assert.True(_c.H.Groups.Contains("crew", "youtube", Tube, ""));
        Assert.Contains(_c.H.Groups.UsersIn("Crew"), u => u is { UserId: "55", UserName: "Zoe", Platform: "Twitch" });
        Assert.True(_c.H.Groups.Exists("Empty"));
        Assert.Equal(0, _c.GroupsPart.Plan(source)!.Clashes);
        Assert.Empty((await Write(_c.GroupsPart.Plan(source), replace: true)).Lines);
        await done.Undo();
        Assert.Empty(_c.H.Groups.All());
    }

    [Theory]
    [InlineData(false, "99")]
    [InlineData(true, "11")]
    public async Task A_group_with_other_members_follows_the_choice(bool replace, string expected)
    {
        _c.H.Groups.Replace("CREW", new GroupDefinition { Name = "CREW", Users = [new() { Platform = "twitch", UserId = "99", UserName = "me" }] });
        Assert.Null(_c.H.Groups.TrySave());
        var file = _c.File("groups.json");
        var plan = _c.GroupsPart.Plan(Source(users: new { groups = new[] { new { name = "Crew", users = new[] { new { id = "11", type = "twitch" } } } } }))!;
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace);
        Assert.Equal(expected, Assert.Single(_c.H.Groups.UsersIn("Crew")).UserId);
        await done.Undo();
        Assert.Equal(file, _c.File("groups.json"));
    }

    // ---- command counters ----

    private static object Command(bool total, bool perUser, Guid? id = null) => new { id = (id ?? Sb).ToString(), name = "Hug", persistCounter = total, persistUserCounter = perUser };

    private static readonly Dictionary<Guid, Guid> Ids = new() { [Sb] = Mine };

    private static StreamerBotSource Uses(bool total = true, bool perUser = true) => Source(commands: new { commands = new[] { Command(total, perUser) } },
        usage: [Use(Sb, "twitch", "11"), Use(Sb, "twitch", "11"), Use(Sb, "youtube", Tube), Use(Sb, "youtube", OldTube, "2024-01-01"), Use(Sb, "trovo", "1"), Use(Guid.NewGuid(), "twitch", "11"), Row(("commandId", "broken"))]);

    private void SaveMine(bool total = true, bool perUser = true) => _c.Commands.Save(new CommandDefinition { Id = Mine, Name = "Hug", PersistCounter = total, PersistUserCounter = perUser });

    [Fact]
    public async Task Command_counters_are_set_and_never_added()
    {
        SaveMine();
        Assert.Null(_c.Commands.TrySave());
        var file = _c.File("command-counters.json");
        var plan = _c.CountersPart.Plan(Uses())!;
        Assert.Contains(plan.Notes, n => n.StartsWith("2 uses of commands that are gone", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("stays out, with their own counters", StringComparison.Ordinal));
        var done = await Write(plan, ids: Ids);
        await Write(_c.CountersPart.Plan(Uses()), ids: Ids);
        await Write(_c.CountersPart.Plan(Uses()), replace: true, ids: Ids);
        Assert.Equal((5L, 2L, 1L, 0L), (_c.Commands.GetCounter(Mine), _c.Commands.GetUserCounter(Mine, "twitch:11"),
            _c.Commands.GetUserCounter(Mine, CommandStore.UserKey("YouTube", Tube, "")), _c.Commands.GetUserCounter(Mine, CommandStore.UserKey("youtube", OldTube, ""))));
        Assert.Equal(0, _c.CountersPart.Plan(Uses())!.Clashes);
        await done.Undo();
        Assert.Equal(file, _c.File("command-counters.json"));
    }

    [Theory]
    [InlineData(false, 9L, 2L)]
    [InlineData(true, 5L, 2L)]
    public async Task Other_counters_in_Cuebot_follow_the_choice(bool replace, long total, long user)
    {
        SaveMine();
        _c.Commands.PutCounters(new Dictionary<Guid, CommandCounts> { [Mine] = new(9, new Dictionary<string, long> { ["twitch:11"] = 1, ["twitch:50"] = 8 }) });
        Assert.Null(_c.Commands.TrySave());
        var file = _c.File("command-counters.json");
        var plan = _c.CountersPart.Plan(Uses())!;
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace, Ids);
        Assert.Equal((total, user, 8L), (_c.Commands.GetCounter(Mine), _c.Commands.GetUserCounter(Mine, "twitch:11"), _c.Commands.GetUserCounter(Mine, "twitch:50")));
        await done.Undo();
        Assert.Equal(file, _c.File("command-counters.json"));
    }

    [Fact]
    public async Task A_counter_that_starts_over_in_either_program_stays_out()
    {
        SaveMine(total: false, perUser: false);
        var plan = _c.CountersPart.Plan(Uses(total: false, perUser: false))!;
        Assert.Contains(plan.Notes, n => n.StartsWith("1 command does not keep its counter in Streamer.bot", StringComparison.Ordinal));
        Assert.Empty((await Write(plan, ids: Ids)).Lines);
        Assert.Contains((await Write(_c.CountersPart.Plan(Uses()), ids: Ids)).Lines, l => l.StartsWith("1 command does not keep its counters in Cuebot", StringComparison.Ordinal));
        Assert.Contains((await Write(_c.CountersPart.Plan(Uses()))).Lines, l => l.Contains("did not come over", StringComparison.Ordinal));
        Assert.Equal(0, _c.Commands.GetCounter(Mine));
    }

    [Fact]
    public async Task Only_the_counter_that_is_kept_comes_over()
    {
        SaveMine();
        await Write(_c.CountersPart.Plan(Uses(total: false)), ids: Ids);
        Assert.Equal((0L, 2L), (_c.Commands.GetCounter(Mine), _c.Commands.GetUserCounter(Mine, "twitch:11")));
    }

    // ---- quotes ----

    private static StreamerBotSource Quotes() => Source(quotes: new
    {
        quotes = new object[]
        {
            new { Timestamp = "2025-01-02T03:04:05Z", Id = 3, UserId = "11", User = "Anna", Platform = "twitch", GameId = "1", GameName = "Chess", Quote = " {not} run " },
            new { timestamp = "2024-01-02T03:04:05Z", id = 7, userId = OldTube, user = "Away", platform = "youtube", gameName = "", quote = "old" },
            new { id = 9, quote = "no date" }, new { id = 9, quote = "twice" }, new { id = 0, quote = "no number" }, new { id = 10, quote = "" }, "broken",
        },
    });

    [Fact]
    public async Task Quotes_keep_their_numbers()
    {
        var plan = _c.QuotesPart.Plan(Quotes())!;
        Assert.Equal("3 quotes with their numbers, dates and games.", plan.Text);
        Assert.Contains(plan.Notes, n => n.StartsWith("4 quotes stay out", StringComparison.Ordinal));
        await Write(plan);
        var first = _c.Quotes.Get(3)!;
        Assert.Equal(("{not} run", "Anna", "11", "Twitch", "Chess", new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.Zero)), (first.Text, first.User, first.UserId, first.Platform, first.Game, first.CreatedAt));
        Assert.Equal(("old", "", ""), (_c.Quotes.Get(7)!.Text, _c.Quotes.Get(7)!.User, _c.Quotes.Get(7)!.UserId));
        Assert.True(_c.Quotes.Get(9)!.DateUnknown);
        plan = _c.QuotesPart.Plan(Quotes())!;
        Assert.Equal(0, plan.Clashes);
        Assert.Empty((await Write(plan, replace: true)).Lines);
        Assert.Equal(3, _c.Quotes.Count);
    }

    [Theory]
    [InlineData(false, "mine", "Me")]
    [InlineData(true, "{not} run", "Anna")]
    public async Task A_taken_quote_number_follows_the_choice_and_undo_puts_all_back(bool replace, string text, string who)
    {
        _c.Quotes.AddNumbered([new Quote { Id = 3, Text = "mine", User = "Me", CreatedAt = Day("2026-01-01") }]);
        Assert.Null(_c.Quotes.TrySave());
        var file = _c.File("quotes.json");
        var plan = _c.QuotesPart.Plan(Quotes())!;
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace);
        Assert.Equal((text, who), (_c.Quotes.Get(3)!.Text, _c.Quotes.Get(3)!.User));
        await done.Undo();
        Assert.Equal(file, _c.File("quotes.json"));
    }

    // ---- all of them ----

    [Fact]
    public async Task A_disk_that_cannot_be_written_leaves_everything_as_it_was()
    {
        string[] files = ["users.json", UserVariables.FileName, "globals.json", "groups.json", "quotes.json", "command-counters.json"];
        SaveMine();
        Assert.Null(_c.Commands.TrySave());
        foreach (var file in files) Directory.CreateDirectory(_c.H.PathOf(file + ".tmp"));
        var source = Source(users: new { users = new[] { User("twitch", "11", "Anna", "2026-02-20") }, groups = new[] { new { name = "Crew" } } }, globals: [Global("a", 1L)],
            userGlobals: [UserGlobal("twitch", "11", "coins", 5L)], quotes: new { quotes = new[] { new { id = 1, quote = "one" } } }, commands: new { commands = new[] { Command(true, true) } }, usage: [Use(Sb, "twitch", "11")]);
        foreach (IStreamerBotPart part in new IStreamerBotPart[] { _c.ViewersPart, _c.VariablesPart, _c.GlobalsPart, _c.GroupsPart, _c.QuotesPart, _c.CountersPart })
            await Assert.ThrowsAnyAsync<Exception>(async () => await Write(part.Plan(source), ids: Ids));
        Assert.Equal((0, 0, 0, 0, 0, 0L), (_c.H.Users.Count, _c.H.Variables.Snapshot().Count, _c.Globals.Snapshot().Count, _c.H.Groups.All().Count, _c.Quotes.Count, _c.Commands.GetCounter(Mine)));
        foreach (var file in files) Directory.Delete(_c.H.PathOf(file + ".tmp"));
    }

    [Fact]
    public async Task The_app_brings_all_of_it_over_from_a_folder_and_a_second_time_nothing_changes()
    {
        using var folder = new SbFolder();
        folder.Basics()
            .File("commands.json", $$"""{"commands":[{"id":"{{SbFolder.CommandId}}","name":"Hi","enabled":true,"command":"!hi","sources":1,"persistCounter":true,"persistUserCounter":true}]}""")
            .File("users.dat", $$"""{"groups":[{"name":"Crew","users":[{"id":"11","type":"twitch"}]}],"users":[{"id":"11","name":"anna","display":"Anna","role":1,"type":"twitch","lastActive":"{{DateTime.UtcNow.AddDays(-2):o}}"}]}""")
            .File("quotes.dat", """{"quotes":[{"id":4,"quote":"four"}]}""")
            .Table("globals.db", "globals", new LiteDB.BsonDocument { ["_id"] = "deaths", ["value"] = 12, ["lastWrite"] = DateTime.UtcNow })
            .Table("globals.db", "user_globals", new LiteDB.BsonDocument { ["_id"] = "1", ["name"] = "coins", ["platform"] = "twitch", ["userId"] = "11", ["value"] = 5.0, ["lastWrite"] = DateTime.UtcNow })
            .Table("commands.db", "commandUsage", new LiteDB.BsonDocument { ["_id"] = "1", ["commandId"] = SbFolder.CommandId, ["platform"] = "twitch", ["userId"] = "11", ["source"] = 1, ["usedAt"] = DateTime.UtcNow });
        var data = Directory.CreateTempSubdirectory("cuebot-sbapp-");
        try
        {
            await using var app = new ServiceCollection().AddCuebotCore(new Cuebot.Core.AppPaths(data.FullName)).BuildServiceProvider();
            var import = app.GetRequiredService<StreamerBotFolderImport>();
            string[] mine = ["globals", "viewers", "viewer-variables", "groups", "command-counters", "quotes"];
            var plan = import.Open(folder.Root);
            Assert.Equal(mine, plan.Parts.Select(p => p.PartId).Where(mine.Contains));
            Assert.Equal(6, (await import.ApplyAsync(plan)).Lines.Count);

            Assert.Equal(12L, app.GetRequiredService<Cuebot.Core.Actions.GlobalVariables>().GetValue("deaths"));
            Assert.Equal("Anna", app.GetRequiredService<UserRegistry>().Get("twitch", "11")!.DisplayName);
            Assert.Equal(5L, app.GetRequiredService<UserVariables>().Get("twitch", "11", "coins"));
            Assert.True(app.GetRequiredService<GroupStore>().Contains("Crew", "twitch", "11", ""));
            Assert.Equal("four", app.GetRequiredService<QuoteStore>().Get(4)!.Text);
            var commands = app.GetRequiredService<CommandStore>();
            Assert.Equal((1L, 1L), (commands.GetCounter(Assert.Single(commands.Snapshot).Id), commands.GetUserCounter(commands.Snapshot[0].Id, "twitch:11")));

            plan = import.Open(folder.Root);
            Assert.All(plan.Parts, p => Assert.Equal(0, p.Clashes));
            plan.Replace = true;
            await import.ApplyAsync(plan);
            Assert.Equal((1, 1L), (commands.Snapshot.Count, commands.GetCounter(commands.Snapshot[0].Id)));
        }
        finally
        {
            Cuebot.Core.Storage.SecretStore.ResetCache(data.FullName);
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Many_viewers_take_seconds()
    {
        const int People = 20_000, Values = 50_000, Used = 16_000;
        SaveMine();
        string Id(int n) => n % 2 == 0 ? KeeperHarness.Id(n) : (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string Platform(int n) => n % 2 == 0 ? "youtube" : "twitch";
        var source = Source(users: new { users = Enumerable.Range(0, People).Select(n => User(Platform(n), Id(n), "Viewer" + n, "2026-02-20", "2025-02-20")).ToArray() },
            userGlobals: [.. Enumerable.Range(0, Values).Select(n => UserGlobal(Platform(n % People), Id(n % People), "value" + n / People, (long)n + 1))],
            commands: new { commands = new[] { Command(true, true) } }, usage: [.. Enumerable.Range(0, Used).Select(n => Use(Sb, Platform(n), Id(n)))]);
        var watch = Stopwatch.StartNew();
        List<StreamerBotPartDone> done = [];
        foreach (IStreamerBotPart part in new IStreamerBotPart[] { _c.ViewersPart, _c.VariablesPart, _c.CountersPart }) done.Add(await Write(part.Plan(source), ids: Ids));
        Assert.Equal((People, Values, (long)Used), (_c.H.Users.Count, _c.H.Variables.Snapshot().Count, _c.Commands.GetCounter(Mine)));
        foreach (var part in Enumerable.Reverse(done)) await part.Undo();
        Assert.Equal((0, 0L), (_c.H.Users.Count, _c.Commands.GetCounter(Mine)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed.TotalSeconds:0.0} s");
    }

    /// <summary>The layout of 1.0.7, from a clean Streamer.bot with made-up entries.</summary>
    [Fact]
    public async Task Quotes_and_groups_as_Streamer_bot_1_0_7_saves_them()
    {
        using var h = new CommunityHarness();
        var source = CommunityHarness.Source(
            users: new { groups = new[] { new { id = Guid.NewGuid(), name = "Test group one", bots = false, userIds = Array.Empty<string>() } }, users = Array.Empty<object>() },
            quotes: new
            {
                version = 3,
                quotes = new[]
                {
                    new { timestamp = "2025-12-28T23:05:04.3880202-06:00", id = 1, userId = (string?)null, user = "testviewer_a", platform = "twitch", gameName = "Test Game", quote = "First quote" },
                    new { timestamp = "2025-12-28T23:05:10.4540471-06:00", id = 2, userId = (string?)null, user = "testviewer_b", platform = "other", gameName = "", quote = "Second, with \u00fc and \"marks\"" },
                },
            });
        await CommunityHarness.Write(h.GroupsPart.Plan(source));
        await CommunityHarness.Write(h.QuotesPart.Plan(source));
        Assert.Contains("Test group one", h.File("groups.json"));
        var quotes = h.Quotes.All().OrderBy(q => q.Id).ToList();
        Assert.Equal([(1, "First quote", "testviewer_a", "Test Game"), (2, "Second, with \u00fc and \"marks\"", "testviewer_b", "")], quotes.Select(q => (q.Id, q.Text, q.User, q.Game)));
        Assert.Equal(new DateTimeOffset(2025, 12, 29, 5, 5, 4, TimeSpan.Zero), quotes[0].CreatedAt.ToUniversalTime(), TimeSpan.FromSeconds(1));
    }
}
