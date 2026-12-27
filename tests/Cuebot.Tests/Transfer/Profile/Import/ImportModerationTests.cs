using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportModerationTests
{
    [Fact]
    public async Task Rules_only_watch_and_strike_commands_require_approval()
    {
        await using var w = new ImportWorld();
        var mod = w.Host.Get<AutoModService>();
        var s = w.Source.Json;
        s["FilteredWords"] = new JsonArray(@"pe\S*r", "fruit");
        s["BannedWords"] = new JsonArray("blocked");
        s["ModerationFilteredWordsExcemptUserRole"] = 500;
        s["ModerationFilteredWordsApplyStrikes"] = false;
        s["ModerationCapsBlockCount"] = 70;
        s["ModerationCapsBlockIsPercentage"] = true;
        s["ModerationPunctuationBlockCount"] = 3;
        s["ModerationPunctuationBlockIsPercentage"] = false;
        s["ModerationChatTextExcemptUserRole"] = 400;
        s["ModerationChatTextApplyStrikes"] = false;
        s["ModerationBlockLinks"] = true;
        s["ModerationBlockLinksExcemptUserRole"] = 300;
        s["ModerationBlockLinksApplyStrikes"] = false;
        s["ModerationChatInteractiveParticipation"] = 12;
        s["ModerationChatInteractiveParticipationExcemptUserRole"] = 601;
        s["ModerationResetStrikesOnLaunch"] = true;
        for (var i = 1; i <= 3; i++)
            s[$"ModerationStrike{i}CommandID"] = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = $"Level {i}" }, [Say("$moderationreason $usermoderationstrikes")]);
        w.Source.AddViewer("11", "viewer", fields: new() { ["IsSpecialtyExcluded"] = true });
        w.AddChat("Change", "change", [Strike(7), Strike(8), Strike(11)]);
        var source = await w.ReadAsync();
        var plan = w.Host.Import.Planner.Plan(source);
        Assert.Equal(AutoModMode.Off, mod.Mode);
        Assert.Equal(0, plan.Report.NotAccountedFor);
        Assert.Contains(plan.Items, i => i.Name == "Auto-moderation" && i.IsWritten && i.Notes.Any(n => n.Contains("ban")));
        await w.Host.Import.ApplyAsync(plan);
        var rules = mod.Settings;
        Assert.Equal((AutoModMode.WatchOnly, true, 0, true), (rules.Mode, rules.HasWatched, rules.StrikeDays, rules.ResetStrikesAtStart));
        Assert.Equal(["pe*r", "fruit"], rules.Words.Words);
        Assert.Equal(["blocked"], rules.SevereWords.Words);
        Assert.Equal(AutoModAction.HideOnly, rules.SevereWords.Action);
        Assert.Equal((69, true, 5), (rules.Capitals.Limit, rules.Capitals.IsPercent, rules.Capitals.MinLength));
        Assert.Equal((2, false, 2), (rules.Symbols.Limit, rules.Symbols.IsPercent, rules.Emotes.Limit));
        Assert.Equal(60, rules.WhoMayChat.WatchMinutes);
        Assert.Empty(rules.Links.Allowed);
        Assert.All(new AutoModRule[] { rules.Words, rules.SevereWords, rules.Capitals, rules.Symbols, rules.Emotes, rules.Links, rules.WhoMayChat }, rule =>
        {
            Assert.True(rule.Enabled);
            Assert.False(rule.Strike);
            Assert.Contains("Excluded", rule.Exempt);
        });
        Assert.Contains(BuiltInGroups.Regulars, rules.Emotes.Exempt);
        Assert.Contains(BuiltInGroups.Followers, rules.Links.Exempt);
        Assert.Contains(BuiltInGroups.Subscribers, rules.WhoMayChat.Exempt);
        Assert.Contains(BuiltInGroups.Vips, rules.SevereWords.Exempt);
        for (var i = 0; i < 3; i++)
        {
            var action = w.Host.Action($"Level {i + 1}");
            Assert.Equal(action.Id, rules.Strikes[i].ActionId);
            Assert.False(action.Enabled);
            Assert.False(action.Review!.Approved);
            Assert.Equal("%reason% %strikes%", action.SubActions.Single().Parameters["message"]);
        }
        var change = w.Host.Action("Change");
        Assert.Equal(["automod.addStrike", "automod.removeStrike", "automod.resetStrikes"], change.SubActions.Select(a => a.Type));
        Assert.Equal(3, StepApproval.Pending(change).Count());
        Assert.Equal("Everyone", change.SubActions[2].Parameters["who"]);
        Assert.Equal("%userId%", change.SubActions[0].Parameters["userId"]);
        Assert.Contains(plan.Report.Items, i => i.Name == "Change" && i.Outcome == MoveOutcome.NeedsYou);
        Assert.False(w.Host.Import.Planner.Plan(source).HasChanges);
        await w.Host.Import.UndoAsync();
        Assert.Equal(ImportJson.Write(new AutoModSettings()), ImportJson.Write(mod.Settings));

        static JsonObject Strike(int mode) => SourceFixture.Step("ModerationActionModel", 22, new() { ["ActionType"] = mode });
    }

    /// <summary>The source stopped a message that reached the number, and never took a share of a very short one.</summary>
    [Theory]
    [InlineData(3, false, "AAb", "AAA")]
    [InlineData(1, false, "abc", "Abc")]
    [InlineData(100, true, "AAAAb", "AAAAA")]
    [InlineData(50, true, "AAbbb", "AAAbbb")]
    [InlineData(50, true, "OK", "AAAAA")]
    public async Task Limits_stop_the_same_messages(int limit, bool share, string passes, string stopped)
    {
        await using var w = new ImportWorld();
        (w.Source.Json["ModerationCapsBlockCount"], w.Source.Json["ModerationCapsBlockIsPercentage"]) = (limit, share);
        await w.ImportAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.Empty(mod.Try(passes));
        Assert.Equal(AutoModRuleIds.Capitals, Assert.Single(mod.Try(stopped)).Rule);
    }

    [Theory]
    [InlineData(false, 300, "@Followers @Regulars @VIPs @Subscribers", true)]
    [InlineData(false, 400, "@Regulars @VIPs @Subscribers", true)]
    [InlineData(false, 500, "@VIPs @Subscribers", true)]
    [InlineData(false, 600, "@Subscribers", true)]
    [InlineData(false, 601, "@Subscribers", true)]
    [InlineData(false, 800, "", true)]
    [InlineData(false, 900, "", true)]
    [InlineData(false, 100, "", false)]
    [InlineData(false, 301, "", false)]
    [InlineData(false, 501, "", false)]
    [InlineData(true, 300, "@Followers", true)]
    [InlineData(true, 400, "@Regulars", true)]
    [InlineData(true, 500, "@VIPs", true)]
    [InlineData(true, 600, "@Subscribers", true)]
    [InlineData(true, 800, "", true)]
    public async Task Only_the_viewers_who_were_exempt_stay_exempt(bool only, int role, string groups, bool on)
    {
        await using var w = new ImportWorld();
        w.Source.Json["ExplicitUserRoleRequirements"] = only;
        w.Source.Json["ModerationBlockLinks"] = true;
        w.Source.Json["ModerationBlockLinksExcemptUserRole"] = role;
        var issues = new List<string>();
        var rule = ModerationImport.Read((await w.ReadAsync()).Settings, null, _ => null, issues.Add).Links;
        Assert.Equal((on, groups), (rule.Enabled, string.Join(' ', rule.Exempt)));
        Assert.Equal(role is 301 or 501 or 900, issues.Count > 0);
    }

    [Theory]
    [InlineData(false, "@Regulars @VIPs @Subscribers")]
    [InlineData(true, "")]
    public async Task Followers_only_lets_the_roles_above_followers_write(bool only, string groups)
    {
        await using var w = new ImportWorld();
        w.Source.Json["ExplicitUserRoleRequirements"] = only;
        w.Source.Json["ModerationChatInteractiveParticipation"] = 19;
        var rule = ModerationImport.Read((await w.ReadAsync()).Settings, null, _ => null, _ => { }).WhoMayChat;
        Assert.Equal((true, true, groups), (rule.Enabled, rule.FollowersOnly, string.Join(' ', rule.Exempt)));
    }

    [Fact]
    public async Task Each_participation_choice_and_unmapped_settings_are_reported()
    {
        await using var w = new ImportWorld();
        foreach (var (code, amount) in new Dictionary<int, int>
        {
            [0] = 0, [1] = 1, [2] = 24, [3] = 168, [4] = 720, [5] = 4320, [6] = 8760, [10] = 10, [11] = 30, [12] = 60, [13] = 120,
            [14] = 600, [19] = 0, [20] = 0, [30] = 0, [40] = 0, [41] = 0, [42] = 0, [999] = 0,
        })
        {
            w.Source.Json["ModerationChatInteractiveParticipation"] = code;
            var source = await w.ReadAsync();
            var issues = new List<string>();
            var rule = ModerationImport.Read(source.Settings, null, _ => null, issues.Add).WhoMayChat;
            Assert.Equal((code is > 0 and <= 20, code == 19, code == 20), (rule.Enabled, rule.FollowersOnly, rule.SubscribersOnly));
            Assert.Equal((code < 10 ? amount : 0, code >= 10 ? amount : 0), (rule.AccountHours, rule.WatchMinutes));
            Assert.Equal(code > 20, issues.Count > 0);
        }
        w.Source.Json["ModerationBlockLinks"] = true;
        w.Source.Json["ModerationBlockLinksExcemptUserRole"] = 100;
        w.Source.Json["ModerationCapsBlockCount"] = 101;
        w.Source.Json["ModerationPunctuationBlockCount"] = 35;
        w.Source.Json["ModerationChatTextExcemptUserRole"] = 200;
        w.Source.Json["ModerationStrike2CommandID"] = Guid.NewGuid().ToString();
        var result = await w.ImportAsync();
        var settings = w.Host.Get<AutoModService>().Settings;
        Assert.False(settings.Links.Enabled || settings.Capitals.Enabled || settings.Emotes.Enabled || settings.Symbols.Enabled);
        Assert.All(new[] { "strike 2", "exempt", "outside", "joining chat" }, part => Assert.Contains(result.Plan.Tasks, t => t.Text.Contains(part)));
    }

    [Fact]
    public async Task Existing_rules_and_later_edits_stay_as_the_streamer_made_them()
    {
        await using var w = new ImportWorld();
        w.Source.Json["ModerationBlockLinks"] = true;
        var mod = w.Host.Get<AutoModService>();
        mod.UpdateSettings(s => s.Words.Words = ["mine"]);
        Assert.Contains((await w.ImportAsync()).Plan.Items, i => i.Name == "Auto-moderation" && i.Status == ProfileImportStatus.Clash);
        Assert.Equal(["mine"], mod.Settings.Words.Words);
        mod.UpdateSettings(s => s.Words.Words.Clear());
        w.Source.Json["ModerationStrike1CommandID"] = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Warning" }, [Say("Hi")]);
        await w.ImportAsync();
        mod.UpdateSettings(s => s.Words.Words = ["changed"]);
        w.Source.Json["ModerationBlockLinks"] = false;
        Assert.Contains((await w.ImportAsync()).Plan.Items, i => i.Name == "Auto-moderation" && i.Status == ProfileImportStatus.YouChanged);
        Assert.Contains(w.Host.Import.PreviewUndo()!.Kept, k => k.Kind == "auto-moderation");
        Assert.Contains(w.Host.Import.PreviewUndo()!.StillUsing, k => k.Kind == "auto-moderation");
        await w.Host.Import.UndoAsync();
        Assert.Equal(["changed"], mod.Settings.Words.Words);
    }

    [Fact]
    public async Task Private_welcomes_wait_for_the_right_account_and_share_the_blocking_queue()
    {
        await using var w = new ViewerWorld();
        var host = w.Host;
        var id = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Personal", ["Unlocked"] = true }, [Say("Hello")]);
        w.Source.AddCommand("EventCommandModel", 2, new() { ["EventType"] = 59, ["Name"] = "General", ["Unlocked"] = true }, [Say("Hi")]);
        w.Source.AddViewer("12345", "alex", fields: new() { ["EntranceCommandID"] = id, ["ModerationStrikes"] = 3 });
        w.Source.AddViewer("12346", "alex", fields: new() { ["ModerationStrikes"] = 1 });
        w.Source.AddViewer("", "alex", fields: new() { ["EntranceCommandID"] = id, ["ModerationStrikes"] = 5 });
        var mod = host.Get<AutoModService>();
        mod.SetStrikes([new() { Platform = "Twitch", UserId = "12346", Count = 4 }]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Equal((1, 1, 1), (plan.Viewers!.StrikesWritten, plan.Viewers.StrikesWaiting, plan.Viewers.StrikesKept));
        Assert.Equal(5, Assert.Single(w.Viewers.Waiting()).Strikes);
        Assert.Equal(3, mod.GetStrikes("Twitch", "12345"));
        Assert.Equal(4, mod.GetStrikes("Twitch", "12346"));
        Assert.Equal(0, mod.GetStrikes("Kick", "12345", "alex"));
        var personal = host.Action("Personal");
        Assert.False(personal.Enabled || personal.Concurrent || personal.Review!.Approved);
        Assert.Equal(host.Action("General").Queue, personal.Queue);
        Assert.True(host.Profile.Snapshot.Queues.Single(q => q.Name == personal.Queue).Blocking);
        Assert.DoesNotContain("12345", ImportJson.Write(personal));
        host.Edit(p => p.Actions.ForEach(a => { a.Enabled = true; StepApproval.Approve(a, []); }));
        var engine = host.Get<ActionEngine>();
        bool Runs(string platform, string account) => engine.Explain(new BotEvent("users.firstWords", new Dictionary<string, object?>
            { ["platform"] = platform, ["userId"] = account, ["userName"] = "alex" }), host.Action("Personal")).WouldRun;
        Assert.True(Runs("Twitch", "12345"));
        Assert.False(Runs("Twitch", "12346"));
        Assert.False(Runs("Kick", "12345"));
        Assert.False(Runs("Twitch", ""));
        mod.RemoveStrike("Twitch", "12345", "alex");
        Assert.False((await w.PlanAsync()).HasChanges);
        Assert.Contains(host.Import.PreviewUndo()!.Lost, text => text.Contains("kept as they are: 1"));
        await host.Import.UndoAsync();
        Assert.Equal(2, mod.GetStrikes("Twitch", "12345"));
        Assert.Equal(4, mod.GetStrikes("Twitch", "12346"));
        Assert.Empty(host.Profile.Snapshot.Actions);
    }

    [Fact]
    public async Task A_waiting_viewer_gets_strikes_and_welcome_once_the_streamer_names_the_account()
    {
        await using var w = new ViewerWorld();
        var hello = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Hello" }, [Say("Hi")]);
        var other = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Other" }, [Say("Hey")]);
        w.Source.AddViewer("", "alex", fields: new() { ["ModerationStrikes"] = 3, ["EntranceCommandID"] = hello });
        w.Source.AddViewer("88", "kim", fields: new() { ["ModerationStrikes"] = 1, ["EntranceCommandID"] = other });
        w.Source.AddViewer("", "kim", fields: new() { ["ModerationStrikes"] = 9, ["EntranceCommandID"] = hello });
        w.Host.Get<AutoModService>().SetStrikes([new() { Platform = "Twitch", UserId = "99", Count = 2 }]);
        await w.ImportAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.Equal((0, 1), (mod.GetStrikes("Twitch", "77", "alex"), mod.GetStrikes("Twitch", "88")));
        var waiting = w.Viewers.Waiting();
        Assert.Equal([3, 9], waiting.Select(v => v.Strikes));
        Assert.All(waiting, v => Assert.True(v.HasWelcome));

        Assert.True(await w.Viewers.GiveAsync(waiting[0].Id, new("Twitch", "77", "alex")));
        Assert.False(await w.Viewers.GiveAsync(waiting[0].Id, new("Twitch", "77", "alex")));
        Assert.True(await w.Viewers.GiveAsync(waiting[1].Id, new("Twitch", "88", "kim")));
        // What belongs to exactly this account goes before what was matched by hand.
        Check();
        await w.ImportAsync();
        Check();
        mod.RemoveStrike("Twitch", "77", "alex");
        await w.ImportAsync();
        Assert.Equal(2, mod.GetStrikes("Twitch", "77"));

        void Check()
        {
            Assert.Equal((3, 1, 2), (mod.GetStrikes("Twitch", "77"), mod.GetStrikes("Twitch", "88"), mod.GetStrikes("Twitch", "99")));
            Assert.Equal("alex", mod.AllStrikes()[0].UserName);
            Assert.True(w.Viewers.Welcomes("Twitch", "77", IdOf("Hello")));
            Assert.True(w.Viewers.Welcomes("Twitch", "88", IdOf("Other")));
            Assert.False(w.Viewers.Welcomes("Twitch", "88", IdOf("Hello")));
        }

        Guid IdOf(string name) => Guid.Parse(w.Host.Action(name).Triggers.Single(t => t.Type == "users.firstWords").Settings["welcome"]);
    }

    [Fact]
    public async Task An_undo_after_a_gift_goes_back_to_the_strikes_before_the_import()
    {
        await using var w = new ViewerWorld();
        var kim = w.Source.AddViewer("88", "kim", fields: new() { ["ModerationStrikes"] = 2 });
        w.Source.AddViewer("", "kim", fields: new() { ["ModerationStrikes"] = 4 });
        await w.ImportAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.Equal(2, mod.GetStrikes("Twitch", "88"));
        var at = w.Source.Viewers.FindIndex(v => v.Id == kim);
        var json = JsonNode.Parse((string)w.Source.Viewers[at].Data!)!;
        json["ModerationStrikes"] = 0;
        w.Source.Viewers[at] = w.Source.Viewers[at] with { Data = json.ToJsonString() };
        await w.ImportAsync();
        Assert.Equal(0, mod.GetStrikes("Twitch", "88"));
        Assert.True(await w.Viewers.GiveAsync(Assert.Single(w.Viewers.Waiting()).Id, new("Twitch", "88", "kim")));
        Assert.Equal(4, mod.GetStrikes("Twitch", "88"));
        Assert.Contains(w.Host.Import.PreviewUndo()!.Lost, text => text.StartsWith("Strike counts restored: 1. ", StringComparison.Ordinal) && text.EndsWith(": 0.", StringComparison.Ordinal));
        await w.Host.Import.UndoAsync();
        Assert.Equal(2, mod.GetStrikes("Twitch", "88"));
    }

    [Fact]
    public async Task A_viewer_gets_one_welcome_and_left_out_viewers_only_their_own()
    {
        await using var w = new ViewerWorld();
        var own = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Own" }, [Say("Hello")]);
        w.Source.AddCommand("EventCommandModel", 2, new() { ["EventType"] = 59, ["Name"] = "General" }, [Say("Hi")]);
        w.Source.AddViewer("1", "own", fields: new() { ["EntranceCommandID"] = own });
        w.Source.AddViewer("2", "bot", fields: new() { ["IsSpecialtyExcluded"] = true });
        w.Source.AddViewer("3", "both", fields: new() { ["IsSpecialtyExcluded"] = true, ["EntranceCommandID"] = own });
        await w.ImportAsync();
        w.Links.Link(new("Twitch", "4", "four"), new("Kick", "5", "five"));
        w.Host.Edit(p =>
        {
            p.Actions.Add(new() { Name = "Mine", Triggers = [new() { Type = "users.firstWords" }] });
            foreach (var a in p.Actions)
            {
                a.Enabled = true;
                StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
            }
        });
        var engine = w.Host.Get<ActionEngine>();
        Assert.Equal("Own Mine", await Greets("Twitch", "1"));
        Assert.Equal("Mine", await Greets("Twitch", "1"));
        Assert.Equal("Mine", await Greets("Twitch", "2"));
        Assert.Equal("Own Mine", await Greets("Twitch", "3"));
        Assert.Equal("General Mine", await Greets("Twitch", "4"));
        Assert.Equal("Mine", await Greets("Kick", "5"));
        Assert.Equal("General Mine", await Greets("Kick", "1"));
        // A personal welcome that is off made room for the one for everybody.
        w.Host.Edit(p => p.Actions.Single(a => a.Name == "Own").Enabled = false);
        Assert.Equal("General Mine", await Greets("Twitch", "1"));

        async Task<string> Greets(string platform, string id)
        {
            var ran = new List<string>();
            void Note(ActionRunStart run) { lock (ran) ran.Add(run.Action.Name); }
            engine.RunStarted += Note;
            await Task.WhenAll(engine.Dispatch(new BotEvent("users.firstWords", new Dictionary<string, object?> { ["platform"] = platform, ["userId"] = id, ["userName"] = "x" + id })));
            engine.RunStarted -= Note;
            return string.Join(' ', ran.OrderBy(n => n == "Mine"));
        }
    }

    [Fact]
    public async Task Strikes_and_welcomes_are_exported_forgotten_and_follow_a_linked_account()
    {
        await using var w = new ViewerWorld();
        var hello = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Hello" }, [Say("Hi")]);
        foreach (var id in new[] { "11", "12" }) w.Source.AddViewer(id, "alex", fields: new() { ["ModerationStrikes"] = 3, ["EntranceCommandID"] = hello });
        await w.ImportAsync();
        IViewerDataStore store = w.Viewers;
        var mine = store.Export([new("Twitch", "11", "alex")])!["beforeTheImport"]![0]!;
        Assert.Equal((3, true), ((int)mine["strikesAtLastImport"]!, (bool)mine["hasWelcome"]!));
        var welcome = w.Viewers.State.Welcomes!["twitch:11"];
        store.MoveTo([new(new("Twitch", "11", "alex"), new("Kick", "5", "alex"))]);
        Assert.Equal((false, true), (w.Viewers.Welcomes("Twitch", "11", welcome), w.Viewers.Welcomes("Kick", "5", welcome)));
        store.Forget(v => v.UserId is "5" or "12");
        Assert.Empty(w.Viewers.State.Welcomes!);
        Assert.DoesNotContain("12", w.Viewers.State.Strikes!.Keys.Select(k => k[(k.IndexOf(':') + 1)..]));
    }

    /// <summary>Cuebot starts again after a crash, with the setting that clears all strikes at every start.</summary>
    [Fact]
    public async Task Strikes_are_whole_after_a_crash_at_any_step()
    {
        await using var w = new ViewerWorld();
        string[] steps = ["record", "marker", "points", "minutes", "links", "groups", "notes", "strikes", "state", "done"];
        var mod = w.Host.Get<AutoModService>();
        mod.SetStrikes([new() { Platform = "Twitch", UserId = "456", Count = 2 }]);
        mod.UpdateSettings(s => s.ResetStrikesAtStart = true);
        mod.Flush();
        w.Source.AddViewer("123", "test", coins: 5, fields: new() { ["ModerationStrikes"] = 3 });
        w.Source.AddViewer("", "alex", coins: 5, fields: new() { ["ModerationStrikes"] = 4 });
        var phase = "import";
        w.Viewers.Written = step => w.World.Copy(phase + step);
        await w.ImportAsync();
        phase = "gift";
        Assert.True(await w.Viewers.GiveAsync(Assert.Single(w.Viewers.Waiting()).Id, new("Twitch", "77", "alex")));
        phase = "undo";
        await w.Host.Import.UndoAsync();
        Assert.Equal((2, 0, 0), Of(w.Host));
        foreach (var step in steps)
        {
            foreach (var (during, before) in new[] { ("import", (2, 0, 0)), ("undo", (2, 3, 4)) })
            {
                var host = w.World.Open(during + step);
                host.Import.Recover();
                Assert.Equal((during, step, before), (during, step, Of(host)));
            }
            // Outside an import only a write that was cut off holds back the clearing.
            var gift = w.World.Open("gift" + step);
            gift.Get<ImportedViewers>();
            Assert.Equal((step, step is "record" or "done" ? (0, 0, 0) : step == "state" ? (2, 3, 4) : (2, 3, 0)), (step, Of(gift)));
        }

        static (int, int, int) Of(ImportHost host) => host.Get<AutoModService>() is var m ? (m.GetStrikes("Twitch", "456"), m.GetStrikes("Twitch", "123"), m.GetStrikes("Twitch", "77")) : default;
    }

    [Fact]
    public async Task After_the_switch_a_later_import_leaves_strikes_alone()
    {
        await using var w = new ViewerWorld();
        w.Source.AddViewer("1", "one", fields: new() { ["ModerationStrikes"] = 3 });
        w.Source.AddViewer("", "two", fields: new() { ["ModerationStrikes"] = 5 });
        await w.ImportAsync();
        w.Viewers.SetSwitched(true);
        w.Source.AddViewer("3", "three", fields: new() { ["ModerationStrikes"] = 1 });
        w.Source.Json["ModerationBlockLinks"] = true;
        await w.ImportAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.True(mod.Settings.Links.Enabled);
        Assert.Equal((3, 0), (mod.GetStrikes("Twitch", "1"), mod.GetStrikes("Twitch", "3")));
        Assert.True(await w.Viewers.GiveAsync(Assert.Single(w.Viewers.Waiting()).Id, new("Twitch", "2", "two")));
        Assert.Equal(5, mod.GetStrikes("Twitch", "2"));
        w.Viewers.SetSwitched(false);
        await w.ImportAsync();
        Assert.Equal((3, 5, 1), (mod.GetStrikes("Twitch", "1"), mod.GetStrikes("Twitch", "2"), mod.GetStrikes("Twitch", "3")));
    }

    [Fact]
    public async Task Confirmed_channels_get_their_waiting_strikes_once_and_undo_takes_them_back()
    {
        await using var w = new ViewerWorld();
        var channel = ViewerWorld.Channel(1);
        w.Source.AddViewer("", "alex", fields: new()
        {
            ["ModerationStrikes"] = 2, ["LastActivity"] = ViewerWorld.Ago(1),
            ["PlatformData"] = new JsonObject { ["YouTube"] = new JsonObject { ["Platform"] = 3, ["ID"] = channel, ["Username"] = "alex" } },
        });
        await w.ImportAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.Empty(mod.AllStrikes());
        await w.Viewers.ContinueAsync();
        Assert.Equal(2, mod.GetStrikes("YouTube", channel));
        await w.Host.Import.UndoAsync();
        Assert.Empty(mod.AllStrikes());
    }
}
