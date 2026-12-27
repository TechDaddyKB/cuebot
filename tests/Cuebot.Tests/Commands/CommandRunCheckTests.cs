using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Points;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Commands;

/// <summary>"Run action" with "Check the rules of its command", over the app's own registration.</summary>
public sealed class CommandRunCheckTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private readonly ServiceProvider _services;
    private readonly ProfileService _profile;
    private readonly CommandStore _store;
    private readonly PointsService _points;
    private readonly GlobalVariables _globals;
    private readonly ActionEngine _engine;
    private readonly CommandDefinition _command = new()
    {
        Name = "Song", Commands = ["!song"],
        ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 4 }] },
    };

    public CommandRunCheckTests()
    {
        _services = new ServiceCollection().AddCuebotCore(new AppPaths(_dir.Path)).BuildServiceProvider();
        _profile = _services.GetRequiredService<ProfileService>();
        _store = _services.GetRequiredService<CommandStore>();
        _points = _services.GetRequiredService<PointsService>();
        _globals = _services.GetRequiredService<GlobalVariables>();
        _engine = _services.GetRequiredService<ActionEngine>();
        _points.Set("Twitch", "1", "alice", 10);
        _store.Save(_command);
        _globals.Set("ran", "0", persist: false);
        _profile.Profile.Actions.Clear();
        _profile.Profile.Actions.Add(new()
        {
            Name = "Song", Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = _command.Id.ToString() } }],
            SubActions =
            [
                Step("core.setGlobal", ("name", "ran"), ("mode", "Increment"), ("persisted", "false")),
                Step("core.setGlobal", ("name", "words"), ("value", "%rawInput%|%input0%|%input1%|%input2%|%inputCount%"), ("persisted", "false")),
            ],
        });
        _profile.NotifyChanged();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        _dir.Dispose();
    }

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] settings) =>
        new() { Type = type, Parameters = settings.ToDictionary(s => s.Key, s => s.Value) };

    private ActionDefinition Target => _profile.Profile.Actions.Single(a => a.Name == "Song");
    private long Balance => _points.Get("Twitch", "1");
    private string? Ran => _globals.Get("ran");

    private Task<bool> Run(BotEvent? from = null, params (string, string)[] settings) =>
        _engine.RunAsync(new ActionDefinition { Name = "Caller", SubActions = [Step("core.runAction", [("action", "Song"), .. settings])] },
            (from ?? Chat.Message("!go a b")).Args);

    [Fact]
    public async Task Without_the_setting_nothing_is_checked_or_charged()
    {
        Assert.True(await Run());
        Assert.Equal(("1", 10L), (Ran, Balance));
    }

    [Fact]
    public async Task The_viewer_pays_what_the_command_costs_and_is_refused_without_enough()
    {
        for (var i = 0; i < 3; i++) Assert.True(await Run(null, ("checkRules", "true")));
        Assert.Equal(("2", 2L), (Ran, Balance));
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("command off")]
    [InlineData("action off")]
    [InlineData("command gone")]
    [InlineData("unknown rule")]
    [InlineData("other group")]
    [InlineData("other platform")]
    public async Task What_may_not_run_costs_nothing(string why)
    {
        if (why == "locked") Target.Review = new ActionReview();
        if (why == "action off") Target.Enabled = false;
        _profile.NotifyChanged();
        if (why == "other platform") _command.Sources = ["YouTube"];
        if (why == "command off") _command.Enabled = false;
        if (why == "unknown rule") _command.ExtraRules!.Requirements!.Add(new() { Kind = RequirementKind.Unsupported, Name = "an item" });
        if (why == "other group") _command.ExtraRules!.Requirements!.Add(new() { Kind = RequirementKind.Roles, Groups = ["@Moderators"] });
        _store.Save(_command);
        if (why == "command gone") _store.Remove(_command.Id);

        await Run(null, ("checkRules", "true"));
        Assert.Equal(("0", 10L), (Ran, Balance));
    }

    [Fact]
    public async Task An_action_without_a_command_has_no_rules()
    {
        Target.Triggers.Clear();
        _profile.NotifyChanged();
        await Run(null, ("checkRules", "true"));
        Assert.Equal(("1", 10L), (Ran, Balance));
    }

    [Theory]
    [InlineData(false, 6)]
    [InlineData(true, 10)]
    public async Task A_failed_run_is_paid_back_only_when_the_command_says_so(bool refund, int expected)
    {
        _command.ExtraRules!.RefundOnFailure = refund;
        _store.Save(_command);
        Target.SubActions = [Step("test.missing")];
        _profile.NotifyChanged();
        Assert.False(await Run(null, ("checkRules", "true")));
        Assert.Equal(expected, Balance);
    }

    [Theory]
    [InlineData("points.add", "userName")]
    [InlineData("points.remove", "userName")]
    [InlineData("points.transfer", "toUserName")]
    public async Task A_missed_viewer_allows_the_next_step_and_still_refunds_the_cost(string type, string target)
    {
        _command.ExtraRules!.RefundOnFailure = true;
        _store.Save(_command);
        var step = Step(type, (target, "Nobody"), ("amount", "1"));
        step.AfterMiss = AfterMiss.NextStep;
        Target.SubActions.Insert(0, step);
        _profile.NotifyChanged();
        Assert.False(await Run(null, ("checkRules", "true")));
        Assert.Equal(("1", 10L), (Ran, Balance));
        Assert.Contains(_engine.History.Entries.Single(e => e.ActionName == "Song").Steps, s => s.Note == "Carried on");
    }

    [Fact]
    public async Task Typed_words_reach_the_action_by_name()
    {
        _command.ExtraRules!.Requirements = [new() { Kind = RequirementKind.Argument, Name = "count", Input = CommandInput.WholeNumber }];
        _store.Save(_command);
        Target.SubActions = [Step("core.setGlobal", ("name", "words"), ("value", "%count%"), ("persisted", "false"))];
        _profile.NotifyChanged();
        await Run(null, ("checkRules", "true"), ("input", "12 more"));
        Assert.Equal("12", _globals.Get("words"));
    }

    [Theory]
    [InlineData(null, "a b|a|b|%input2%|2")]                                   // the caller's own
    [InlineData("  x   y z ", "x y z|x|y|z|3")]
    [InlineData("%text%", "%user% ~ran~|%user%|~ran~|%input2%|2")]            // what a viewer typed is not filled in again
    [InlineData("one", "one|one|%input1%|%input2%|1")]                        // no words of the caller are left over
    public async Task Words_can_be_passed_as_if_a_viewer_typed_them(string? input, string expected)
    {
        var from = Chat.Message("x", extra: new() { ["rawInput"] = "a b", ["input0"] = "a", ["input1"] = "b", ["inputCount"] = 2, ["text"] = "%user% ~ran~" });
        await (input is null ? Run(from) : Run(from, ("input", input)));
        Assert.Equal(expected, _globals.Get("words"));
    }

    [Fact]
    public async Task The_viewer_who_joins_last_pays_for_one_run_and_the_others_keep_their_points()
    {
        _points.Set("Twitch", "2", "bob", 10);
        _command.ExtraRules!.Requirements!.Insert(0, new() { Kind = RequirementKind.Viewers, Amount = 2, RunForEachViewer = true });
        _store.Save(_command);
        await Run(null, ("checkRules", "true"));
        Assert.Equal("0", Ran);
        await Run(Chat.Message("!go", "bob", "2"), ("checkRules", "true"));
        Assert.Equal(("1", 10L, 6L), (Ran, Balance, _points.Get("Twitch", "2")));
    }

    [Fact]
    public async Task Turning_an_action_off_works_by_its_id_too()
    {
        var id = Target.Id;
        await _engine.RunAsync(new ActionDefinition { Name = "Caller", SubActions = [Step("core.setActionState", ("action", id.ToString()), ("state", "Disable"))] }, null);
        Assert.False(_profile.Snapshot.FindAction(id)!.Enabled);
    }
}
