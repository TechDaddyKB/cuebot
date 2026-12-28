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

    [Fact]
    public async Task Trial_warns_about_replies_even_before_imported_commands_are_enabled()
    {
        var report = await ReportAsync();
        Assert.Contains(report.Warnings, w => w.Contains("both bots") && w.Contains("!points") && w.Contains("!top") && w.Contains("!slots"));
    }

    [Fact]
    public async Task A_service_command_that_is_never_read_stays_only_in_the_backup()
    {
        Chat("music", Step("InfiniteAlbumActionModel", 33, new()
        {
            ["ActionType"] = 0, ["Command"] = new JsonObject { ["data"] = "private-setting" },
        }));
        var report = await ReportAsync();
        Assert.Contains(Item(report, "music").Reasons, r => r.Text.Contains("only in your original backup", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Notes, n => n.Contains("fetches them again", StringComparison.Ordinal));
        Assert.DoesNotContain("private-setting", MoveReportText.Text(report));
    }

    private string Chat(string name, params JsonObject[] steps) => _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = name, ["Triggers"] = new JsonArray(name) }, new JsonArray([.. steps]));

    private static JsonObject Wait() => Step("WaitActionModel", 7, new() { ["Amount"] = "2" });
    private static JsonObject Sound(int mode = 0) => Step("SoundActionModel", 6, new() { ["ActionType"] = mode, ["FilePath"] = "C:\\Sounds\\horn.mp3" });
    private static JsonObject Text(string text) => Step("ChatActionModel", 1, new() { ["ChatText"] = text });
    private static MoveItem Item(MoveReport report, string name) => Assert.Single(report.Items, i => i.Name == name);

    [Fact]
    public async Task Unknown_settings_count_once_without_their_names_and_an_empty_command_needs_a_look()
    {
        _f.Json["PrivateOption"] = "any text";
        _f.Json["PrivateOptionTwo"] = 12;
        Chat("empty");
        using var profile = await _f.ReadAsync();
        var report = MoveReportBuilder.Build(profile);
        Assert.Equal(MoveOutcome.NeedsALook, Item(report, "empty").Outcome);
        var found = profile.Settings.Count + 2;
        Assert.Equal(found, report.Count(MoveGroup.Settings));
        Assert.Equal(0, report.NotAccountedFor);
        var plain = MoveReportText.Text(report);
        var html = MoveReportText.Html(report);
        var summary = MoveReportText.Anonymous(report);
        foreach (var text in new[] { plain, html, summary })
        {
            Assert.Contains($"Settings: {found}", text);
            Assert.DoesNotContain("PrivateOption", text);
        }
    }

    [Fact]
    public async Task A_step_using_the_default_streaming_app_follows_that_choice()
    {
        _f.Json["DefaultStreamingSoftware"] = 2;
        Chat("scene", Step("StreamingSoftwareActionModel", 18, new() { ["ActionType"] = 0, ["StreamingSoftwareType"] = 0 }));
        Assert.Equal(MoveOutcome.StaysOff, Item(await ReportAsync(), "scene").Outcome);
    }

    [Fact]
    public async Task A_disabled_step_in_another_command_cannot_supply_a_text_code()
    {
        Chat("disabled", Step("SpecialIdentifierActionModel", 12, new() { ["Enabled"] = false, ["SpecialIdentifierName"] = "onlyhere" }));
        Chat("message", Text("$onlyhere"));
        Assert.Equal(MoveOutcome.NeedsALook, Item(await ReportAsync(), "message").Outcome);
    }

    [Fact]
    public async Task Missing_rules_platforms_and_media_need_a_decision_and_file_review_is_not_an_extra_step()
    {
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "unknown rules", ["Requirements"] = new JsonObject { ["FutureRules"] = 1 } });
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "no mode", ["Requirements"] = new JsonObject
        {
            ["Requirements"] = new JsonArray(new JsonObject { ["$type"] = "CooldownRequirementModel" }),
        } });
        Chat("wrong chat", Step("PlatformMessageActionModel", 47, new() { ["Platform"] = 8 }));
        Chat("image", Step("OverlayActionModel", 5, new() { ["Duration"] = "4", ["OverlayItemV3"] = new JsonObject
            { ["$type"] = "OverlayImageV3Model", ["Type"] = 1, ["FilePath"] = "Z:\\flowers.png" } }));
        Chat("post", Step("DiscordActionModel", 14, new() { ["ActionType"] = 0, ["FilePath"] = "Z:\\file.txt" }));
        var report = await ReportAsync();
        foreach (var name in new[] { "unknown rules", "no mode" })
            Assert.Equal(MoveOutcome.StaysOff, Item(report, name).Outcome);
        Assert.Equal(MoveOutcome.NeedsALook, Item(report, "wrong chat").Outcome);
        Assert.Equal(MoveOutcome.NeedsYou, Item(report, "image").Outcome);
        Assert.DoesNotContain(report.Kinds, k => k.Key.Contains("File/0 Save", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Loops_disabled_targets_and_unknown_fields_do_not_promise_a_working_command()
    {
        JsonObject Run(string id) => Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = id });
        const string a = "e0000000-0000-4000-8000-00000000000a", b = "e0000000-0000-4000-8000-00000000000b";
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "a" }, [Run(b)], a);
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "b" }, [Run(a)], b);
        Chat("caller", Run(a));
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "self" }, [Run(Coins)], Coins);
        var off = _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "off", ["IsEnabled"] = false }, [Text("hi")]);
        Chat("calls off", Run(off));
        Chat("nested", Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(Step("ChatActionModel", 1, new() { ["FutureOption"] = true })) }));
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "unknown", ["FutureOption"] = "private" });
        var report = await ReportAsync();
        Assert.Equal(8, report.Commands());
        Assert.All(report.Items.Where(i => MoveReport.IsCommand(i.Group)), i => Assert.True(i.Outcome >= MoveOutcome.NeedsALook, i.Name));
        Assert.DoesNotContain("FutureOption", MoveReportText.Text(report));
    }

    [Fact]
    public async Task Unknown_comparisons_and_unknown_rule_numbers_are_not_guessed()
    {
        Chat("condition", Step("ConditionalActionModel", 17, new()
        {
            ["Operator"] = 0, ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 500 }),
        }));
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "role", ["Requirements"] = new JsonObject
        {
            ["Requirements"] = new JsonArray(new JsonObject { ["$type"] = "RoleRequirementModel", ["UserRole"] = 91234 }),
        } });
        var report = await ReportAsync();
        Assert.Equal((MoveOutcome.NeedsALook, MoveOutcome.StaysOff), (Item(report, "condition").Outcome, Item(report, "role").Outcome));
    }

    [Fact]
    public async Task A_long_chain_a_broken_group_and_a_missing_mode_are_not_safe_to_run()
    {
        var next = Chat("last", Text("hello"));
        for (var i = 0; i < 20; i++) next = Chat("link" + i, Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = next }));
        Chat("bad group", Step("GroupActionModel", 39, new() { ["Actions"] = "lost" }));
        Chat("no mode", Step("StreamingSoftwareActionModel", 18, new() { ["StreamingSoftwareType"] = 4 }));
        Chat("missing comparison", Step("ConditionalActionModel", 17, new() { ["Clauses"] = new JsonArray(new JsonObject()) }));
        Chat("odd token", Text("$x"));
        Chat("outside", Text("$" + new string('z', 90)));
        var report = await ReportAsync();
        Assert.Equal(MoveOutcome.Ready, Item(report, "link0").Outcome);
        foreach (var name in new[] { "link19", "bad group", "no mode", "missing comparison", "odd token", "outside" })
            Assert.Equal(MoveOutcome.NeedsALook, Item(report, name).Outcome);
    }

    [Fact]
    public async Task New_steps_keep_their_limits_and_connections_files_and_bulk_changes_need_attention()
    {
        Chat("edit", Step("FileActionModel", 13, new() { ["ActionType"] = 7, ["FilePath"] = "Z:\\old.txt" }));
        Chat("post", Step("DiscordActionModel", 14, new() { ["ActionType"] = 0, ["ChannelID"] = "1", ["FilePath"] = "Z:\\old.txt" }));
        Chat("wheel", Step("StreamlabsActionModel", 19, new() { ["ActionType"] = 0 }));
        Chat("bulk", Step("ConsumablesActionModel", 2, new() { ["ActionType"] = 3, ["CurrencyID"] = Coins }));
        Chat("purge", Step("ModerationActionModel", 22, new() { ["ActionType"] = 1 }));
        Chat("reset", Step("CommandActionModel", 20, new() { ["ActionType"] = 10, ["CommandID"] = Chat("other") }));
        Chat("random", Step("RandomActionModel", 37, new() { ["NoDuplicates"] = true, ["Amount"] = "2" }));
        Chat("if", Step("ConditionalActionModel", 17, new() { ["Operator"] = 2, ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 9 }) }));
        var report = await ReportAsync();
        foreach (var name in new[] { "edit", "post", "wheel", "bulk" })
            Assert.Equal(MoveOutcome.NeedsYou, Item(report, name).Outcome);
        Assert.Equal(MoveOutcome.Differs, Item(report, "purge").Outcome);
        // These do what they did, so they need no words.
        Assert.Equal(MoveOutcome.Ready, Item(report, "reset").Outcome);
        Assert.Equal(MoveOutcome.Ready, Item(report, "if").Outcome);
        Assert.Equal(MoveOutcome.NeedsYou, Item(report, "random").Outcome);
        Assert.Contains(report.Tasks, t => t.Kind == MoveTaskKind.SignIn && t.Text.Contains("Streamlabs"));
        Assert.DoesNotContain("old.txt", MoveReportText.Text(report));
    }

    [Fact]
    public async Task Public_replies_share_one_note_but_whispers_and_other_differences_still_count()
    {
        var streamer = Text("hello");
        streamer["SendAsStreamer"] = true;
        Chat("own", streamer);
        Chat("bot", Text("hi"));
        Chat("private", Step("ChatActionModel", 1, new() { ["IsWhisper"] = true }));
        Chat("different", Text("hi"), Step("CommandActionModel", 20, new() { ["ActionType"] = 6 }));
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
            Assert.Contains("Cuebot can do the same", text);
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
        Assert.Equal(MoveOutcome.Ready, Item(report, "plain").Outcome);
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
    public async Task A_ranked_currency_reports_the_same_codes_the_action_can_answer()
    {
        _f.Json["Currency"]![Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Gold", ["Amount"] = 100 });
        Chat("ranks", Text("$usercoinsrank $targetusercoinsnextrank $usercoinsnext $usercoinsnextdisplay $coinsrankcountgold"));
        var item = Item(await ReportAsync(), "ranks");
        foreach (var name in new[] { "usercoinsrank", "targetusercoinsnextrank", "usercoinsnext", "usercoinsnextdisplay" })
            Assert.Contains(item.TextCodes, c => c.Name == name && c.Status == TextCodeStatus.Answered);
        Assert.Contains(item.TextCodes, c => c.Name == "coinsrankcountgold" && c.Status == TextCodeStatus.NotYet);
    }

    [Fact]
    public async Task Unsupported_names_and_ranks_cannot_hide_behind_a_shorter_working_code()
    {
        Chat("check", Text("$usernamex $usercoinsrank $userroles $musicplayertitle $arg0text"));
        var item = Item(await ReportAsync(), "check");
        Assert.NotEqual(MoveOutcome.Ready, item.Outcome);
        Assert.Contains(item.TextCodes, c => c.Name == "username" && c.Status == TextCodeStatus.Answered);
        foreach (var missing in new[] { "usercoinsrank", "userroles", "musicplayertitle", "arg0text" })
            Assert.Contains(item.TextCodes, c => c.Name == missing && c.Status == TextCodeStatus.NotYet);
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
