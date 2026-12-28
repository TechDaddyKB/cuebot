using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Chat commands that deleted the message that ran them.</summary>
public sealed class ImportDeleteMessageTests : IAsyncDisposable
{
    private sealed class Moderator(string platform) : IChatModerator
    {
        public List<string> Deleted { get; } = [];
        public bool Fails { get; set; }
        public string Platform => platform;
        public ChatModerationActions Available => ChatModerationActions.DeleteMessage;
        public Task DeleteMessageAsync(string messageId, CancellationToken ct = default)
        {
            if (Fails) throw new InvalidOperationException("gone already");
            Deleted.Add(messageId);
            return Task.CompletedTask;
        }
        public Task TimeoutAsync(string userId, string userName, TimeSpan duration, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
        public Task BanAsync(string userId, string userName, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private readonly Moderator _twitch = new("Twitch"), _youtube = new("YouTube"), _kick = new("Kick"), _rumble = new("Rumble");
    private readonly ImportWorld _w;

    public ImportDeleteMessageTests() => _w = new ImportWorld(s => s.AddSingleton<IChatModerator>(_twitch).AddSingleton<IChatModerator>(_youtube).AddSingleton<IChatModerator>(_kick).AddSingleton<IChatModerator>(_rumble));
    public ValueTask DisposeAsync() => _w.DisposeAsync();

    private static JsonObject Save(string text) => Step("SpecialIdentifierActionModel", 12, new()
    {
        ["SpecialIdentifierName"] = "result", ["ReplacementText"] = text, ["MakeGloballyUsable"] = true,
    });

    private static JsonArray Rule(JsonObject? fields = null) => [ImportWorld.Rule("SettingsRequirementModel", fields)];
    private static JsonArray Deletes() => Rule(new() { ["DeleteChatMessageWhenRun"] = true });
    private static bool HasStep(ActionDefinition action) => Cuebot.Core.Transfer.TransferReferences.Walk(action.SubActions).Any(s => s.Type == ModerateSubAction.Id);

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, true)]
    public async Task The_command_and_the_setting_for_all_commands_decide_as_before(bool all, bool delete, bool keep, bool deletes)
    {
        _w.Source.Json["DeleteChatCommandsWhenRun"] = all;
        _w.AddChat("Go", "go", [Save("ran")], Rule(new() { ["DeleteChatMessageWhenRun"] = delete, ["DontDeleteChatMessageWhenRun"] = keep }));
        _w.AddChat("Bare", "bare", [Save("ran")]);   // no such rule at all: the other bot never deleted anything
        var plan = (await _w.ImportAsync()).Plan;
        var item = plan.Items.Single(i => i.Name == "Go");
        Assert.Equal(deletes, HasStep(_w.Host.Action("Go")));
        Assert.Equal(deletes, item.Notes.Contains(DeleteMessageRule.Note));
        Assert.Equal(deletes, plan.Report.Items.Single(i => i.Name == "Go").Reasons.Any(r => r.Text == DeleteMessageRule.Note));
        Assert.False(HasStep(_w.Host.Action("Bare")));
    }

    [Fact]
    public async Task The_step_is_first_waits_for_approval_and_stays_the_same_in_the_next_import()
    {
        _w.AddChat("Go", "go", [Save("ran")], Deletes());
        var report = (await _w.ImportAsync()).Plan.Report;
        Assert.Contains(report.Tasks, t => t.Kind == MoveTaskKind.Review && t.Items.Contains("Go") && t.Text.Contains("Delete the chat message", StringComparison.Ordinal));
        Assert.Contains(report.Items.Single(i => i.Name == "Go").Reasons, r => r.Outcome == MoveOutcome.NeedsYou && r.Text.Contains("approve", StringComparison.OrdinalIgnoreCase));
        var action = _w.Host.Action("Go");
        Assert.Equal((GroupSubAction.Id, DeleteMessageRule.StepName), (action.SubActions[0].Type, action.SubActions[0].Parameters["name"]));
        Assert.Equal(2, action.SubActions.Count);
        Assert.True(StepApproval.IsLocked(action));
        Assert.False(action.Enabled);
        Assert.False(_w.Host.Import.Planner.Plan(await _w.ReadAsync()).HasChanges);
        await _w.Host.Import.UndoAsync();
        Assert.Empty(_w.Host.Profile.Snapshot.Actions);
    }

    [Fact]
    public async Task Only_the_message_that_ran_the_command_is_deleted()
    {
        var go = _w.AddChat("Go", "go", [Save("ran")], Deletes());
        _w.AddChat("Other", "other", [Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = go, ["WaitForCommandToFinish"] = true })]);
        await _w.ImportAsync();
        Allow();
        await SayAsync("!go", "m1");
        Assert.Equal(["m1"], _twitch.Deleted);

        await SayAsync("!other", "m2");   // the other bot deletes nothing for a command that another one runs
        Assert.True(await _w.Host.Get<ActionEngine>().RunAsync(_w.Host.Action("Go")));
        foreach (var role in new[] { ChatRoles.Broadcaster, ChatRoles.Moderator, ChatRoles.Vip }) await SayAsync("!go", "m3", role);
        await SayAsync("!go", "m4", platform: "Rumble");
        Assert.Equal(["m1"], _twitch.Deleted);
        Assert.Empty(_rumble.Deleted);
    }

    [Fact]
    public async Task The_other_steps_run_when_the_message_cannot_be_deleted()
    {
        _w.AddChat("Go", "go", [Save("ran")], Deletes());
        await _w.ImportAsync();
        Allow();
        _twitch.Fails = true;
        await SayAsync("!go", "m1");
        Assert.Equal("ran", _w.Host.Globals.Get("result"));
    }

    [Fact]
    public async Task A_command_without_a_message_says_that_there_is_none()
    {
        _w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Clock", ["Requirements"] = new JsonObject { ["Requirements"] = Deletes() } }, [Save("ran")]);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.False(HasStep(_w.Host.Action("Clock")));
        Assert.Contains(DeleteMessageRule.OnlyChat, plan.Items.Single(i => i.Name == "Clock").Notes);
        Assert.Contains(plan.Report.Items.Single(i => i.Name == "Clock").Reasons, r => r.Text == DeleteMessageRule.OnlyChat);
    }

    [Fact]
    public async Task Accepted_commands_only_delete_the_triggering_message_on_its_own_platform()
    {
        _w.AddChat("Go", "go", [Save("ran")], Deletes());
        _w.AddChat("Staff", "staff", [Save("staff")], [Deletes()[0]!.DeepClone(), ImportWorld.Rule("RoleRequirementModel", new() { ["UserRole"] = 800 })]);
        await _w.ImportAsync();
        Allow();
        foreach (var mod in new[] { _twitch, _youtube, _kick })
        {
            var refused = Commands.Chat.Message("!staff", platform: mod.Platform, extra: new() { ["messageId"] = "refused" });
            Assert.DoesNotContain(_w.Host.Get<CommandService>().Handle(refused), e => e.Type == CommandService.TriggeredEvent);
            await SayAsync("!go", "", platform: mod.Platform);
            Assert.Equal("ran", _w.Host.Globals.Get("result"));
            foreach (var role in new[] { ChatRoles.Broadcaster, ChatRoles.Moderator, ChatRoles.Vip })
                await SayAsync("!go", "protected", role, mod.Platform);
            await SayAsync("!go", mod.Platform + "-only", platform: mod.Platform);
            Assert.Equal([mod.Platform + "-only"], mod.Deleted);
        }
    }

    private void Allow()
    {
        _w.Host.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        foreach (var command in _w.Host.Commands.Snapshot) _w.Host.Commands.SetEnabled(command.Id, true);
        _w.Host.Get<ActionEngine>().Start();
    }

    private async Task SayAsync(string text, string message, ChatRoles roles = ChatRoles.None, string platform = "Twitch")
    {
        var engine = _w.Host.Get<ActionEngine>();
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var name = text.TrimStart('!');
        void Done(ActionRunRecord run) { if (run.ActionName.Equals(name, StringComparison.OrdinalIgnoreCase)) ran.TrySetResult(); }
        engine.RunCompleted += Done;
        Assert.Contains(_w.Host.Get<CommandService>().Handle(Commands.Chat.Message(text, platform: platform, roles: roles, extra: new() { ["messageId"] = message })), e => e.Type == CommandService.TriggeredEvent);
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(5));
        engine.RunCompleted -= Done;
    }
}
