using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Store;
using Cuebot.Core.Transfer;
using Cuebot.Core.Variables;
using Cuebot.Tests.Transfer;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>
/// The ways around starting a locked action that the engine's own refusal does not cover: paying for it first, and
/// replacing it from outside.
/// </summary>
public sealed class ActionLockPathTests : IDisposable
{
    private readonly EngineHarness _h = new();
    private readonly PointsService _points;
    private readonly PointsStore _store;
    private readonly List<BotEvent> _sold = [];

    public ActionLockPathTests()
    {
        _points = new PointsService(new UserVariables(null, _h.Log), null, _h.Bus, _h.Log);
        _store = new PointsStore(null, _h.Log, _h.Bus, _points, profile: _h.Profile);
        _h.Bus.Subscribe(e => { if (e.Type is StoreEvents.Redeemed or StoreEvents.Pending) _sold.Add(e); });
        _points.Add("Twitch", "ann-id", "Ann", 1000);
    }

    public void Dispose()
    {
        _store.Dispose();
        _points.Dispose();
        _h.Dispose();
    }

    private long Balance => _points.Get("Twitch", "ann-id");

    private ActionDefinition Bound(string name, string eventType, string item, bool locked)
    {
        _h.Add(name, x => x.Review = locked ? new ActionReview() : null, Record(name));
        var live = _h.Profile.Profile.Actions.Single(a => a.Name == name);
        live.Triggers = [new TriggerDefinition { Type = eventType, Settings = { ["item"] = item } }];
        _h.Profile.NotifyChanged();
        return live;
    }

    private void Approve(ActionDefinition action)
    {
        StepApproval.Approve(action, StepApproval.Pending(action).Select(s => s.Hash));
        _h.Profile.NotifyChanged();
    }

    private StoreItem Sell(bool needsApproval = false) =>
        _store.Add(new StoreItem { Name = "Song", Cost = 100, Stock = 2, GlobalCooldownSeconds = 600, NeedsApproval = needsApproval });

    private (StoreRedemption? Redemption, PointsStore.Refusal Refusal) Buy() => _store.Redeem("Song", "Twitch", "ann-id", "Ann");

    private void SoldNothing(PointsStore.Refusal refusal)
    {
        Assert.Equal(PointsStore.Refusal.Locked, refusal);
        Assert.Equal((1000L, 2), (Balance, _store.Find("Song")!.Stock));
        Assert.Empty(_sold);
        Assert.Empty(_store.Pending);
        Assert.Empty(_store.History);
        Assert.Contains(_h.Log.Recent(), e => e.Message.Contains("is locked"));
    }

    [Theory]
    [InlineData(StoreEvents.Redeemed, "Song", false)]
    [InlineData(StoreEvents.Redeemed, "sOnG", false)]
    [InlineData(StoreEvents.Redeemed, "", false)]
    [InlineData(StoreEvents.Redeemed, "Song", true)]
    [InlineData(StoreEvents.Pending, "Song", true)]
    public void Nothing_is_charged_for_an_item_whose_action_is_locked(string eventType, string item, bool needsApproval)
    {
        var action = Bound("Play", eventType, item, locked: true);
        Sell(needsApproval);

        SoldNothing(Buy().Refusal);

        Approve(action);
        Assert.Equal(PointsStore.Refusal.None, Buy().Refusal);   // no cooldown was used up
        Assert.Equal(900, Balance);
    }

    [Fact]
    public void An_item_whose_action_runs_a_locked_one_is_not_sold_either()
    {
        _h.Add("Locked", x => x.Review = new ActionReview(), Record("locked"));
        var caller = Bound("Play", StoreEvents.Redeemed, "Song", locked: false);
        caller.SubActions.Add(Step("core.runAction", ("action", "Locked")));
        _h.Profile.NotifyChanged();
        Sell();

        SoldNothing(Buy().Refusal);
    }

    [Theory]
    [InlineData("another item")]
    [InlineData("action off")]
    [InlineData("trigger off")]
    [InlineData("pending trigger, no approval needed")]
    [InlineData("any item, and the item has its own action")]
    public void Locks_that_the_purchase_would_not_reach_leave_it_alone(string how)
    {
        var locked = Bound("Other", how.StartsWith("pending", StringComparison.Ordinal) ? StoreEvents.Pending : StoreEvents.Redeemed,
            how == "another item" ? "Hat" : how.StartsWith("any", StringComparison.Ordinal) ? "" : "Song", locked: true);
        if (how == "action off") locked.Enabled = false;
        if (how == "trigger off") locked.Triggers[0].Enabled = false;
        if (how.StartsWith("any", StringComparison.Ordinal)) Bound("Mine", StoreEvents.Redeemed, "Song", locked: false);
        _h.Profile.NotifyChanged();
        Sell();

        Assert.Equal(PointsStore.Refusal.None, Buy().Refusal);
        Assert.Equal(900, Balance);
    }

    [Fact]
    public void A_waiting_purchase_stays_waiting_while_its_action_is_locked()
    {
        var action = Bound("Play", StoreEvents.Redeemed, "Song", locked: false);
        Sell(needsApproval: true);
        var id = Buy().Redemption!.Id;
        action.Review = new ActionReview();
        _h.Profile.NotifyChanged();

        Assert.False(_store.Approve(id));
        Assert.Contains("is locked", _store.HeldBack(id)!.Message);
        Assert.Single(_store.Pending);
        Assert.DoesNotContain(_sold, e => e.Type == StoreEvents.Redeemed);

        Approve(action);
        Assert.Null(_store.HeldBack(id));
        Assert.True(_store.Approve(id));
        Assert.Single(_sold, e => e.Type == StoreEvents.Redeemed);
    }

    [Fact]
    public void A_waiting_purchase_can_always_be_refunded()
    {
        var action = Bound("Play", StoreEvents.Redeemed, "Song", locked: false);
        Sell(needsApproval: true);
        var id = Buy().Redemption!.Id;
        action.Review = new ActionReview();
        _h.Profile.NotifyChanged();

        Assert.True(_store.Reject(id));
        Assert.Equal(1000, Balance);
    }

    // ---- replacing from outside ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_import_that_replaces_a_reviewed_action_has_to_be_approved_again(bool approvedBefore)
    {
        using var source = new TransferTestEnv();
        using var target = new TransferTestEnv();
        var id = Guid.NewGuid();
        source.Edit(p => p.Actions.Add(new ActionDefinition { Id = id, Name = "Post", SubActions = [Step("chat.send", ("message", "new"))] }));
        var mine = new ActionDefinition { Id = id, Name = "Post", Review = new ActionReview(), SubActions = [Step("chat.send", ("message", "old"))] };
        if (approvedBefore) StepApproval.Approve(mine, []);
        target.Edit(p => p.Actions.Add(mine));
        var selection = new ExportSelection();
        selection.ActionIds.Add(id);

        var plan = target.Service.Preview(source.Service.ExportString(selection));
        plan.Items.Single(i => i.Kind == TransferKind.Action).Mode = ImportMode.Overwrite;
        var changes = await target.Service.ApplyAsync(plan);

        Assert.Equal(1, changes.Overwritten);
        var replaced = target.Profile.Snapshot.Actions.Single();
        Assert.Equal("new", replaced.SubActions[0].Parameters["message"]);
        Assert.True(StepApproval.IsLocked(replaced));
        Assert.False(replaced.Review!.Approved);
    }

    [Fact]
    public async Task An_import_that_replaces_an_ordinary_action_stays_unlocked()
    {
        using var source = new TransferTestEnv();
        using var target = new TransferTestEnv();
        var id = Guid.NewGuid();
        source.Edit(p => p.Actions.Add(new ActionDefinition { Id = id, Name = "Post" }));
        target.Edit(p => p.Actions.Add(new ActionDefinition { Id = id, Name = "Post" }));
        var selection = new ExportSelection();
        selection.ActionIds.Add(id);

        var plan = target.Service.Preview(source.Service.ExportString(selection));
        plan.Items.Single(i => i.Kind == TransferKind.Action).Mode = ImportMode.Overwrite;
        await target.Service.ApplyAsync(plan);

        Assert.Null(target.Profile.Snapshot.Actions.Single().Review);
    }
}
