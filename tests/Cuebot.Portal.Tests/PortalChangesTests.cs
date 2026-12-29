using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Portal.Changes;
using Cuebot.Portal.Crypto;
using Cuebot.Portal.Members;

namespace Cuebot.Portal.Tests;

public sealed class PortalPolicyTests
{
    private static PortalRole Role(Guid id) => DefaultRoles.Create().Single(r => r.Id == id);
    private static readonly PortalRole Standard = Role(DefaultRoles.StandardModId);
    private static readonly PortalRole Lead = Role(DefaultRoles.LeadModId);
    private static readonly PortalRole Tech = Role(DefaultRoles.TechLeadId);

    [Theory]
    [InlineData("Hi %user%", true)]
    [InlineData("Key: ~apiKey~", false)]
    [InlineData("$readfile(secret.txt)$", false)]
    public void A_mod_can_write_a_reply_but_not_read_stored_values_into_chat(string reply, bool allowed)
    {
        var before = new CommandDefinition { Name = "c", Commands = ["!c"] };
        var after = new CommandDefinition { Id = before.Id, Name = "c", Commands = ["!c"], Reply = reply };
        Assert.Equal(allowed, PortalPolicy.CheckCommand(Standard, before, after).Count == 0);
    }

    [Fact]
    public void A_reply_the_streamer_wrote_with_a_global_survives_a_mods_other_edits()
    {
        var before = new CommandDefinition { Name = "c", Commands = ["!c"], Reply = "~discord~" };
        var after = new CommandDefinition { Id = before.Id, Name = "renamed", Commands = ["!c"], Reply = "~discord~" };
        Assert.Empty(PortalPolicy.CheckCommand(Standard, before, after));
    }

    [Fact]
    public void A_mod_cannot_change_the_reply_account_or_preset_arguments()
    {
        var before = new CommandDefinition { Name = "c", Commands = ["!c"] };
        var account = new CommandDefinition { Id = before.Id, Name = "c", Commands = ["!c"], ReplyAs = CommandReplyAccount.Broadcaster };
        var preset = new CommandDefinition { Id = before.Id, Name = "c", Commands = ["!c"], Arguments = new() { ["a"] = "b" } };
        Assert.NotEmpty(PortalPolicy.CheckCommand(Standard, before, account));
        Assert.NotEmpty(PortalPolicy.CheckCommand(Standard, before, preset));
    }

    private static SubActionDefinition Step(string type) => new() { Type = type, Parameters = { ["text"] = "hi" } };

    private static ActionDefinition Action(params SubActionDefinition[] steps) => new() { Name = "a", SubActions = [.. steps] };

    [Fact]
    public void Creating_needs_the_permission_and_steps_within_the_level()
    {
        Assert.NotEmpty(PortalPolicy.CheckAction(Standard, null, Action(Step("twitch.sendMessage"))));   // no CreateActions
        Assert.Empty(PortalPolicy.CheckAction(Lead, null, Action(Step("twitch.sendMessage"), Step("obs.setScene"), Step("twitch.ban"))));
        Assert.Contains("level 4", PortalPolicy.CheckAction(Lead, null, Action(Step("core.setGlobal"))).Single());
        Assert.Empty(PortalPolicy.CheckAction(Tech, null, Action(Step("core.setGlobal"), Step("core.httpRequest"))));
        Assert.Contains("never", PortalPolicy.CheckAction(Tech, null, Action(Step("core.runProgram"))).Single());
        Assert.Contains("never", PortalPolicy.CheckAction(Tech, null, Action(Step("someplugin.unknown"))).Single());
    }

    [Fact]
    public void Steps_above_the_level_inside_branches_count_too()
    {
        var ifStep = Step("core.if");
        ifStep.Branch("True").Add(Step("twitch.ban"));
        Assert.Empty(PortalPolicy.CheckAction(Tech, null, Action(ifStep)));
        var modRole = new PortalRole { MaxRisk = StepRisk.StreamControl, Permissions = [PortalPermission.CreateActions] };
        Assert.Contains("twitch.ban", PortalPolicy.CheckAction(modRole, null, Action(ifStep)).Single());
    }

    [Fact]
    public void Steps_above_the_level_may_stay_but_not_change_or_go()
    {
        var role = new PortalRole { MaxRisk = StepRisk.Basic, Permissions = [PortalPermission.EditActions] };
        var ban = Step("twitch.ban");
        var before = Action(Step("twitch.sendMessage"), ban);
        var after = Json(before);
        after.SubActions[0].Parameters["text"] = "changed reply";
        Assert.Empty(PortalPolicy.CheckAction(role, before, after));

        var changedBan = Json(before);
        changedBan.SubActions[1].Parameters["text"] = "other";
        Assert.Contains("add or change", PortalPolicy.CheckAction(role, before, changedBan).Single());

        var removed = Json(before);
        removed.SubActions.RemoveAt(1);
        Assert.Contains("remove", PortalPolicy.CheckAction(role, before, removed).Single());
    }

    [Fact]
    public void Actions_with_never_steps_cannot_be_changed_by_anyone()
    {
        var before = Action(Step("twitch.sendMessage"), Step("code.csharp"));
        var after = Json(before);
        after.SubActions[0].Parameters["text"] = "x";
        Assert.Contains("streamer's computer", PortalPolicy.CheckAction(Tech, before, after).Single());
        Assert.NotEmpty(PortalPolicy.CheckAction(Tech, before, null));
    }

    [Fact]
    public void Group_scope_and_risky_triggers()
    {
        var scoped = new PortalRole { MaxRisk = StepRisk.Basic, Permissions = [PortalPermission.CreateActions, PortalPermission.RunActions], Groups = ["Mods"] };
        Assert.NotEmpty(PortalPolicy.CheckAction(scoped, null, Grouped(Action(Step("chat.send")), "Other")));
        Assert.Empty(PortalPolicy.CheckAction(scoped, null, Grouped(Action(Step("chat.send")), "mods")));
        Assert.NotEmpty(PortalPolicy.CheckRun(scoped, Grouped(Action(), "Other")));
        Assert.Empty(PortalPolicy.CheckRun(scoped, Grouped(Action(), "Mods")));
        Assert.Contains("level", PortalPolicy.CheckRun(scoped, Grouped(Action(Step("chat.send"), Step("obs.setScene")), "Mods")).Single());
        Assert.Contains("never", PortalPolicy.CheckRun(Tech, Action(Step("core.runProgram"))).Single());

        var watch = Action(Step("chat.send"));
        watch.Triggers.Add(new TriggerDefinition { Type = "core.fileTailLine" });
        Assert.Contains("never", PortalPolicy.CheckAction(Tech, null, watch).Single());
    }

    [Fact]
    public void Commands_follow_their_permissions()
    {
        var cmd = new CommandDefinition { Name = "!so", Group = "" };
        Assert.Empty(PortalPolicy.CheckCommand(Standard, null, cmd));
        Assert.Empty(PortalPolicy.CheckCommand(Standard, cmd, cmd));
        Assert.NotEmpty(PortalPolicy.CheckCommand(Standard, cmd, null));
        Assert.Empty(PortalPolicy.CheckCommand(Lead, cmd, null));
    }

    [Fact]
    public void Stamping_marks_only_new_and_changed_steps()
    {
        var keep = Step("chat.send");
        var before = Action(keep, Step("chat.send"));
        var after = Json(before);
        after.SubActions[1].Parameters["text"] = "new";
        after.SubActions.Add(Step("audio.playSound"));
        var member = Guid.NewGuid();
        PortalPolicy.StampEdits(before, after, member);
        Assert.Null(after.SubActions[0].EditedBy);
        Assert.Equal(member, after.SubActions[1].EditedBy);
        Assert.Equal(member, after.SubActions[2].EditedBy);
    }

    [Fact]
    public void A_mod_cannot_make_a_step_carry_on_after_a_miss()
    {
        var before = Action(Step("chat.send"), Step("chat.send"));
        before.SubActions[0].AfterMiss = AfterMiss.NextStep;
        var after = Json(before);
        after.SubActions[0].AfterMiss = null;
        after.SubActions[1].AfterMiss = AfterMiss.EndList;
        after.SubActions.Add(Step("chat.send"));
        after.SubActions[2].AfterMiss = AfterMiss.NextStep;
        PortalPolicy.StampEdits(before, after, Guid.NewGuid());
        Assert.Equal([AfterMiss.NextStep, null, null], after.SubActions.Select(s => s.AfterMiss));
    }

    private static ActionDefinition Grouped(ActionDefinition a, string group)
    {
        a.Group = group;
        return a;
    }

    private static ActionDefinition Json(ActionDefinition a) => PortalChanges.FromNode<ActionDefinition>(PortalChanges.ToNode(a));
}

public sealed class PortalChangesTests
{
    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly ManualTime _time = new(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
    private readonly AppLog _log = new();
    private readonly ProfileService _profile;
    private readonly CommandStore _commands;
    private readonly PortalDirectory _dir;
    private readonly PortalChanges _changes;
    private readonly List<PortalChange> _notices = [];

    public PortalChangesTests()
    {
        _profile = new ProfileService(null, _log);
        _commands = new CommandStore(null, _log);
        _dir = new PortalDirectory(new PortalSettings(), () => { }, _time);
        _changes = new PortalChanges(new PortalChangeLog(), () => { }, _dir, [new ActionArea(_profile), new CommandArea(_commands)], _time);
        _changes.StreamerNotice += _notices.Add;
    }

    private PortalMember Member(Guid role)
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var invite = _dir.CreateInvite(role);
        return _dir.RedeemInvite(invite.Secret, new ProviderIdentity(IdentityProvider.Twitch, Guid.NewGuid().ToString(), "m", "Mod"),
            PortalKeys.RawPublicKey(k.ExportParameters(false)), "phone").Member;
    }

    private static JsonNode Command(Guid id, string name) => PortalChanges.ToNode(new CommandDefinition { Id = id, Name = name, Commands = [name] });

    [Fact]
    public async Task Live_members_apply_at_once_and_can_undo_their_own()
    {
        var tech = Member(DefaultRoles.TechLeadId);
        var id = Guid.NewGuid();
        var (result, change) = await _changes.SubmitAsync(tech, CommandArea.AreaName, id, Command(id, "!hi"));
        Assert.Equal(ChangeResult.Applied, result);
        Assert.Equal(ChangeKind.Create, change.Kind);
        Assert.Equal("!hi", _commands.Get(id)!.Name);
        Assert.Empty(_notices);

        Assert.Equal(ChangeResult.Applied, await _changes.UndoAsync(change.Id, tech));
        Assert.Null(_commands.Get(id));
        Assert.Equal(ChangeStatus.Undone, _changes.Find(change.Id)!.Status);
    }

    [Fact]
    public async Task Approval_members_wait_and_the_streamer_decides()
    {
        var mod = Member(DefaultRoles.StandardModId);
        var id = Guid.NewGuid();
        var (result, change) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!socials"));
        Assert.Equal(ChangeResult.Pending, result);
        Assert.Null(_commands.Get(id));
        Assert.Single(_notices);
        Assert.Single(_changes.Pending);

        Assert.Equal(ChangeResult.Applied, await _changes.ApproveAsync(change.Id));
        Assert.Equal("!socials", _commands.Get(id)!.Name);
        Assert.Equal(ChangeResult.NotPending, await _changes.ApproveAsync(change.Id));

        var (_, second) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!links"));
        Assert.Equal(ChangeResult.Rejected, await _changes.RejectAsync(second.Id));
        Assert.Equal("!socials", _commands.Get(id)!.Name);
    }

    [Fact]
    public async Task A_newer_change_to_the_same_thing_replaces_the_one_still_waiting()
    {
        // 2026-11-14: a mod's first "!discord" stayed waiting after their second try went live; approving it would
        // have created the command again.
        var mod = Member(DefaultRoles.StandardModId);
        var lead = Member(DefaultRoles.TechLeadId);
        var id = Guid.NewGuid();
        var (_, first) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!discord"));
        var (_, second) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!discord2"));
        Assert.Equal(ChangeStatus.Replaced, _changes.Find(first.Id)!.Status);
        Assert.Equal(second.Id, Assert.Single(_changes.Pending).Id);

        await _changes.SubmitAsync(lead, CommandArea.AreaName, id, Command(id, "!discord"));
        Assert.Empty(_changes.Pending);
        Assert.Equal(ChangeStatus.Replaced, _changes.Find(second.Id)!.Status);
        Assert.Equal(ChangeResult.NotPending, await _changes.ApproveAsync(second.Id));
    }

    [Fact]
    public void A_saved_log_with_an_out_of_date_request_is_tidied_on_load()
    {
        var id = Guid.NewGuid();
        var log = new PortalChangeLog();
        log.Changes.Add(new PortalChange { At = _time.GetUtcNow(), Area = CommandArea.AreaName, TargetId = id, Status = ChangeStatus.Pending, MemberName = "jasmin" });
        log.Changes.Add(new PortalChange { At = _time.GetUtcNow().AddMinutes(3), Area = CommandArea.AreaName, TargetId = id, Status = ChangeStatus.Applied, MemberName = "jasmin" });
        var changes = new PortalChanges(log, () => { }, _dir, [new CommandArea(_commands)], _time);
        Assert.Empty(changes.Pending);
        Assert.Equal(ChangeStatus.Replaced, log.Changes[0].Status);
    }

    [Fact]
    public async Task Approve_and_undo_refuse_when_the_thing_changed_since()
    {
        var mod = Member(DefaultRoles.StandardModId);
        var id = Guid.NewGuid();
        _commands.Save(new CommandDefinition { Id = id, Name = "!old", Commands = ["!old"] });
        var (_, change) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!new"));
        _commands.Save(new CommandDefinition { Id = id, Name = "!streamer", Commands = ["!streamer"] });
        Assert.Equal(ChangeResult.Conflict, await _changes.ApproveAsync(change.Id));
        Assert.Equal(ChangeResult.Applied, await _changes.ApproveAsync(change.Id, force: true));
        Assert.Equal("!new", _commands.Get(id)!.Name);

        _commands.Save(new CommandDefinition { Id = id, Name = "!again", Commands = ["!again"] });
        Assert.Equal(ChangeResult.Conflict, await _changes.UndoAsync(change.Id));
    }

    [Fact]
    public async Task Undoing_someone_elses_change_needs_the_permission_and_notify_members_notify()
    {
        var tech = Member(DefaultRoles.TechLeadId);
        var standard = Member(DefaultRoles.StandardModId);
        var lead = Member(DefaultRoles.LeadModId);
        var id = Guid.NewGuid();
        var (_, change) = await _changes.SubmitAsync(tech, CommandArea.AreaName, id, Command(id, "!x"));
        Assert.Equal(ChangeResult.NotAllowed, await _changes.UndoAsync(change.Id, standard));
        Assert.Equal(ChangeResult.Applied, await _changes.UndoAsync(change.Id, lead));

        await _changes.SubmitAsync(lead, CommandArea.AreaName, id, Command(id, "!y"));
        Assert.Single(_notices);
        Assert.Equal("!y", _commands.Get(id)!.Name);
    }

    [Fact]
    public async Task Pending_changes_expire_after_seven_days()
    {
        var mod = Member(DefaultRoles.StandardModId);
        var id = Guid.NewGuid();
        var (_, change) = await _changes.SubmitAsync(mod, CommandArea.AreaName, id, Command(id, "!late"));
        _time.Now += PortalChanges.PendingLifetime + TimeSpan.FromMinutes(1);
        Assert.Empty(_changes.Pending);
        Assert.Equal(ChangeStatus.Expired, _changes.Find(change.Id)!.Status);
        Assert.Equal(ChangeResult.NotPending, await _changes.ApproveAsync(change.Id));
    }

    [Fact]
    public async Task Actions_are_replaced_and_deleted_through_the_profile()
    {
        var tech = Member(DefaultRoles.TechLeadId);
        var action = new ActionDefinition { Name = "Hello", SubActions = [new SubActionDefinition { Type = "chat.send" }] };
        await _changes.SubmitAsync(tech, ActionArea.AreaName, action.Id, PortalChanges.ToNode(action));
        Assert.Equal("Hello", _profile.Snapshot.Actions.Single().Name);
        action.Name = "Hello again";
        await _changes.SubmitAsync(tech, ActionArea.AreaName, action.Id, PortalChanges.ToNode(action));
        Assert.Equal("Hello again", _profile.Snapshot.Actions.Single().Name);
        await _changes.SubmitAsync(tech, ActionArea.AreaName, action.Id, null);
        Assert.Empty(_profile.Snapshot.Actions);
    }

    [Fact]
    public async Task The_rest_api_queue_lists_and_decides_pending_changes()
    {
        var approvals = new PortalApprovals(_changes);
        var mod = Member(DefaultRoles.StandardModId);
        var first = Guid.NewGuid();
        await _changes.SubmitAsync(mod, CommandArea.AreaName, first, Command(first, "!first"));
        _time.Now += TimeSpan.FromMinutes(1);
        var second = Guid.NewGuid();
        await _changes.SubmitAsync(mod, CommandArea.AreaName, second, Command(second, "!second"));

        var pending = approvals.Pending()["changes"]!.AsArray();
        Assert.Equal(["!first", "!second"], pending.Select(c => c!["target"]!.GetValue<string>()));
        var one = pending[0]!;
        Assert.Equal(("Mod", "command", "create", "Mod created the command '!first'"),
            (one["member"]!.GetValue<string>(), one["area"]!.GetValue<string>(), one["kind"]!.GetValue<string>(), one["summary"]!.GetValue<string>()));
        Assert.Equal(_time.Now.AddMinutes(-1).AddDays(7).ToUnixTimeMilliseconds(), one["expires"]!.GetValue<long>());

        var firstChange = Guid.Parse(one["id"]!.GetValue<string>());
        Assert.Equal("applied", await approvals.DecideAsync(firstChange, approve: true, force: false));
        Assert.Equal("!first", _commands.Get(first)!.Name);
        Assert.Equal("notPending", await approvals.DecideAsync(firstChange, approve: false, force: false));
        Assert.Equal("notFound", await approvals.DecideAsync(Guid.NewGuid(), approve: true, force: false));

        // The streamer made the same command meanwhile: approving says so first, and force uses the mod's version.
        var secondChange = Guid.Parse(pending[1]!["id"]!.GetValue<string>());
        _commands.Save(new CommandDefinition { Id = second, Name = "!mine", Commands = ["!mine"] });
        Assert.Equal("conflict", await approvals.DecideAsync(secondChange, approve: true, force: false));
        Assert.Equal("!mine", _commands.Get(second)!.Name);
        Assert.Equal("applied", await approvals.DecideAsync(secondChange, approve: true, force: true));
        Assert.Equal("!second", _commands.Get(second)!.Name);
        Assert.Empty(approvals.Pending()["changes"]!.AsArray());
    }
}
