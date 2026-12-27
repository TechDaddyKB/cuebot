using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Reports;

/// <summary>How single items are judged.</summary>
public sealed class MoveReportBuilderTests : IDisposable
{
    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    private async Task<MoveReport> ReportAsync()
    {
        using var profile = await _f.ReadAsync();
        return MoveReportBuilder.Build(profile);
    }

    private string Chat(string name, params JsonObject[] steps) => _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = name, ["Triggers"] = new JsonArray(name) }, new JsonArray([.. steps]));

    private static JsonObject Wait() => Step("WaitActionModel", 7, new() { ["Amount"] = "2" });
    private static JsonObject Sound(int mode = 0) => Step("SoundActionModel", 6, new() { ["ActionType"] = mode, ["FilePath"] = "C:\\Sounds\\horn.mp3" });
    private static JsonObject Text(string text) => Step("ChatActionModel", 1, new() { ["ChatText"] = text });
    private static MoveItem Item(MoveReport report, string name) => Assert.Single(report.Items, i => i.Name == name);

    [Fact]
    public async Task Public_replies_share_one_note_but_whispers_and_other_differences_still_count()
    {
        var streamer = Text("hello");
        streamer["SendAsStreamer"] = true;
        Chat("own", streamer);
        Chat("bot", Text("hi"));
        Chat("private", Step("ChatActionModel", 1, new() { ["IsWhisper"] = true }));
        Chat("different", Text("hi"), Wait());
        var report = await ReportAsync();
        Assert.Equal(2, report.Commands(MoveOutcome.Ready));
        Assert.Equal(2, report.Commands(MoveOutcome.Differs));
        Assert.Single(report.Notes, n => n.Contains("bot account", StringComparison.Ordinal));
        Assert.Empty(Item(report, "own").Reasons);
        Assert.Empty(Item(report, "bot").Reasons);
    }

    [Fact]
    public async Task The_report_explains_what_will_work_and_which_settings_will_not_move()
    {
        _f.Json["StreamingPlatformAuthentications"] = new JsonObject { ["Twitch"] = new JsonObject { ["UserID"] = "1" } };
        _f.Json["PixelChatOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef56" };
        _f.Json["Counters"] = new JsonObject { ["wins"] = new JsonObject { ["Name"] = "wins", ["Amount"] = 3 } };
        var report = await ReportAsync();
        foreach (var text in new[] { MoveReportText.Text(report), MoveReportText.Html(report) })
        {
            Assert.Contains("when the move is available", text);
            Assert.Contains("Your streaming accounts", text);
            Assert.Contains("Not moved", text);
            Assert.DoesNotContain("Moves when", text);
        }
    }

    [Fact]
    public async Task The_worst_part_decides_and_says_which_step_it_was()
    {
        Chat("horn", Wait(), Sound());
        Chat("group", Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(Wait(), Step("RepeatActionModel", 40, new() { ["Amount"] = "2", ["Actions"] = new JsonArray(Step("FutureActionModel", 901)) })) }));
        Chat("plain", Wait());
        var report = await ReportAsync();
        Assert.Equal(MoveOutcome.Differs, Item(report, "plain").Outcome);
        var horn = Item(report, "horn");
        Assert.Equal(MoveOutcome.NeedsYou, horn.Outcome);
        Assert.Contains(horn.Reasons, r => r is { Outcome: MoveOutcome.NeedsYou, Where: "Step 2 (Sound)" });
        var group = Item(report, "group");
        Assert.Equal(MoveOutcome.NeedsALook, group.Outcome);
        Assert.Contains(group.Reasons, r => r is { Outcome: MoveOutcome.NeedsALook, Where: "Step 1.2.1 (a step Cuebot does not know)" });
        Assert.Equal(1, report.UnknownCount);
        Assert.Contains("Commands: 1 part not known to Cuebot. Not taken over.", report.Unknown);
    }

    [Fact]
    public async Task A_sound_step_from_before_it_had_modes_plays_its_file()
    {
        var old = Sound();
        old.Remove("ActionType");
        Chat("old", old);
        Chat("odd", Step("CounterActionModel", 8, new() { ["CounterName"] = "a" }));
        var report = await ReportAsync();
        Assert.Equal(MoveOutcome.NeedsYou, Item(report, "old").Outcome);
        Assert.Equal(MoveOutcome.NeedsALook, Item(report, "odd").Outcome);
    }

    [Fact]
    public async Task Steps_that_are_switched_off_do_not_hold_a_command_back()
    {
        var off = Sound();
        off["Enabled"] = false;
        Chat("quiet", off);
        var item = Item(await ReportAsync(), "quiet");
        Assert.Equal(MoveOutcome.Ready, item.Outcome);
        Assert.Contains(item.Reasons, r => r.Text.StartsWith("Switched off in the other bot", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_command_is_only_as_good_as_the_commands_it_runs()
    {
        JsonObject Run(string id) => Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = id });
        var last = Chat("last", Sound());
        var middle = Chat("middle", Run(last));
        Chat("first", Run(middle));
        Chat("lost", Run("e0000000-0000-4000-8000-00000000dead"));
        // Two that run each other do not go round for ever.
        const string a = "e0000000-0000-4000-8000-00000000000a", b = "e0000000-0000-4000-8000-00000000000b";
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "ping" }, [Run(b)], a);
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "pong" }, [Run(a), Step("FutureActionModel", 901)], b);
        var report = await ReportAsync();
        Assert.Equal(MoveOutcome.NeedsYou, Item(report, "middle").Outcome);
        Assert.Equal(MoveOutcome.NeedsYou, Item(report, "first").Outcome);
        Assert.Contains(Item(report, "first").Reasons, r => r.Text == "It runs \"middle\", and for that one the answer is: Needs you.");
        Assert.Contains(Item(report, "lost").Reasons, r => r is { Outcome: MoveOutcome.NeedsALook } && r.Text.Contains("no longer in this backup", StringComparison.Ordinal));
        Assert.Equal(MoveOutcome.NeedsALook, Item(report, "ping").Outcome);
    }

    [Fact]
    public async Task The_same_thing_to_do_is_named_once_with_all_items()
    {
        Chat("one", Sound(), Sound());
        Chat("two", Sound());
        var task = Assert.Single((await ReportAsync()).Tasks, t => t.Kind == MoveTaskKind.PickFile);
        Assert.Equal(["one", "two"], task.Items);
    }

    [Fact]
    public async Task Signing_in_is_asked_for_real_accounts_and_known_services_only()
    {
        _f.Json["StreamingPlatformAuthentications"] = new JsonObject
        {
            ["Twitch"] = new JsonObject { ["UserID"] = "1", ["UserOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef12" } },
        };
        _f.Json["StreamlabsOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef34" };
        _f.Json["PixelChatOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef56" };
        var report = await ReportAsync();
        var texts = report.Tasks.Where(t => t.Kind == MoveTaskKind.SignIn).Select(t => t.Text).ToList();
        Assert.Contains("Sign in to Twitch in Cuebot.", texts);
        Assert.Contains("Connect Streamlabs again in Cuebot, if you still use it.", texts);
        Assert.DoesNotContain(texts, t => t.Contains("Pixel", StringComparison.Ordinal));
        Assert.Equal(MoveOutcome.StaysOff, Item(report, "Sign-in for Pixel Chat").Outcome);
    }

    [Fact]
    public async Task Text_codes_are_judged_and_unknown_ones_are_named()
    {
        _f.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 3 } };
        Chat("known", Text("$username has $userdisplayname and $deaths deaths, that is $5"));
        Chat("strange", Text("Hello $gibberishword"));
        var report = await ReportAsync();
        var known = Item(report, "known");
        Assert.All(known.TextCodes, c => Assert.Equal(TextCodeStatus.Answered, c.Status));
        Assert.Contains(known.TextCodes, c => c.Name == "deaths");
        var strange = Item(report, "strange");
        Assert.Equal(MoveOutcome.NeedsALook, strange.Outcome);
        Assert.Contains(strange.Reasons, r => r.Where == "$gibberishword");
        Assert.Contains(report.Tasks, t => t.Kind == MoveTaskKind.Look && t.Items.Contains("$gibberishword"));
    }

    [Fact]
    public async Task Viewers_are_counted_by_what_happens_to_them()
    {
        _f.AddViewer("1", "one", 5);
        _f.AddViewer("2", "two", 6);
        _f.AddViewer("2", "two again", 7);
        _f.AddViewer("", "nobody", fields: new() { ["PlatformData"] = new JsonObject() });
        var report = await ReportAsync();
        Assert.Equal(4, report.Count(MoveGroup.Viewers));
        Assert.Equal(1, report.Count(MoveGroup.Viewers, MoveOutcome.Ready));
        Assert.Equal(2, report.Count(MoveGroup.Viewers, MoveOutcome.Differs));
        Assert.Equal(1, report.Count(MoveGroup.Viewers, MoveOutcome.NeedsALook));
        Assert.DoesNotContain("two again", MoveReportText.Text(report), StringComparison.Ordinal);
        Assert.Equal("18 in total across 4 viewers", Item(report, "Coins").Detail);
    }

    [Fact]
    public async Task Unclear_quote_dates_are_one_question()
    {
        _f.Quotes.Add((1, "a", null, "01/02/2024 10:00:00 +01:00"));
        _f.Quotes.Add((2, "b", null, "03/04/2024 10:00:00 +01:00"));
        _f.Quotes.Add((3, "c", null, null));
        var report = await ReportAsync();
        Assert.Equal(3, report.Count(MoveGroup.Quotes));
        Assert.Single(report.Tasks, t => t.Kind == MoveTaskKind.Question);
    }

    [Fact]
    public async Task Unused_settings_ask_for_nothing()
    {
        _f.Json["OBSStudioServerPassword"] = "";
        _f.Json["NotificationChatMessageSoundFilePath"] = "";
        var report = await ReportAsync();
        Assert.Empty(report.Tasks);
        Assert.All(report.Items.Where(i => i.Group == MoveGroup.Settings), i => Assert.NotEqual(MoveOutcome.NeedsYou, i.Outcome));
    }

    [Fact]
    public void A_missing_row_is_shown_and_not_hidden()
    {
        var total = new MoveSectionTotal(SourceSection.Commands, SourceSectionState.Read, 5, 4);
        var report = new MoveReport { CuebotVersion = "1", ProfileName = "", PrivacyNotice = "", Totals = [total, new(SourceSection.Quotes, SourceSectionState.Read, 1, 2)] };
        Assert.Equal(2, report.NotAccountedFor);
        Assert.Contains("Commands: found 5, in this report 4, not accounted for 1", MoveReportText.Text(report), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NotificationSoundFilePath", "Notification sound file path")]
    [InlineData("SAMMI", "SAMMI")]
    [InlineData("TextToSpeech", "Text to speech")]
    public void Names_of_fields_become_words(string name, string words) => Assert.Equal(words, MoveTexts.Words(name));
}
