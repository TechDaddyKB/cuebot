using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Store;
using Cuebot.Server.Api;
using Cuebot.Server.StreamerBot;

namespace Cuebot.Server.Tests;

/// <summary>The servers refuse a locked action before they answer, and nothing sent to them approves one.</summary>
public sealed class ActionReviewApiTests : IAsyncLifetime
{
    private ApiHost _host = null!;
    private TestBot Bot => _host.Bot;

    public async Task InitializeAsync()
    {
        _host = await ApiHost.StartAsync();
        Bot.Profile.Profile.Actions.Add(new ActionDefinition { Name = "Locked", Review = new ActionReview(), SubActions = [Capture()] });
        Bot.Profile.Profile.Actions.Add(new ActionDefinition { Name = "Caller", SubActions = [new() { Type = "core.runAction", Parameters = { ["action"] = "Locked" } }] });
        Bot.Profile.NotifyChanged();
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private static SubActionDefinition Capture() => new() { Type = CaptureSubAction.Id };
    private ActionDefinition Find(string name) => Bot.Profile.Snapshot.FindAction(name)!;

    [Theory]
    [InlineData("Locked")]
    [InlineData("Caller")]
    public async Task Running_and_testing_are_refused(string name)
    {
        var (status, body) = await _host.PostAsync($"/api/v1/actions/{name}/run");
        Assert.Equal(409, status);
        Assert.Contains("is locked", body!.ToJsonString());

        var test = await Assert.ThrowsAsync<ApiException>(() => new ApiOperations(Bot.Services).TestTriggerAsync(name, null, null));   // the assistant's tool
        Assert.Contains("is locked", test.Message);

        var requests = new StreamerBotRequests(Bot.Services);
        var error = Assert.Throws<RequestException>(() => requests.DoAction(JsonSerializer.SerializeToElement(new { action = new { name } })));
        Assert.Contains("is locked", error.Message);
        Assert.Empty(Bot.Runs);
    }

    [Fact]
    public async Task One_off_steps_cannot_be_used_to_run_it()
    {
        var steps = new JsonArray(new JsonObject { ["type"] = "core.runAction", ["parameters"] = new JsonObject { ["action"] = "Locked" } });

        var error = await Assert.ThrowsAsync<ApiException>(() => new ApiOperations(Bot.Services).RunSubActionsAsync(steps, null, null, 10, "test"));

        Assert.Contains("is locked", error.Message);
        Assert.Empty(Bot.Runs);
    }

    [Fact]
    public void Approving_a_purchase_of_a_locked_action_is_refused_with_the_reason()
    {
        Bot.Points.Add("Twitch", "ann-id", "Ann", 500);
        Bot.Store.Add(new StoreItem { Name = "Song", Cost = 100, NeedsApproval = true });
        var id = Bot.Store.Redeem("Song", "Twitch", "ann-id", "Ann").Redemption!.Id;
        var locked = Bot.Profile.Profile.Actions.Single(a => a.Name == "Locked");
        locked.Triggers.Add(new TriggerDefinition { Type = StoreEvents.Redeemed, Settings = { ["item"] = "Song" } });
        Bot.Profile.NotifyChanged();
        var ops = new ApiOperations(Bot.Services);

        var error = Assert.Throws<ApiException>(() => ops.ReviewRedemption(id, "approve"));

        Assert.Contains("is locked", error.Message);
        Assert.Single(Bot.Store.Pending);
        ops.ReviewRedemption(id, "reject");
        Assert.Empty(Bot.Store.Pending);
    }

    [Fact]
    public async Task An_update_keeps_the_review_and_cannot_forge_it()
    {
        var id = Find("Locked").Id;
        var forged = new JsonObject { ["approved"] = true, ["approvedSteps"] = new JsonArray(StepApproval.HashOf(Capture())) };
        var (status, _) = await _host.SendAsync(HttpMethod.Patch, $"/api/v1/actions/{id}", new JsonObject { ["group"] = "x", ["review"] = forged.DeepClone() });
        Assert.Equal(200, status);
        Assert.True(StepApproval.IsLocked(Find("Locked")));
        Assert.Equal("x", Find("Locked").Group);

        (status, _) = await _host.SendAsync(HttpMethod.Put, $"/api/v1/actions/{id}",
            new JsonObject { ["name"] = "Locked", ["subActions"] = new JsonArray(new JsonObject { ["type"] = CaptureSubAction.Id }) });
        Assert.Equal(200, status);
        Assert.True(StepApproval.IsLocked(Find("Locked")));

        (status, _) = await _host.PostAsync("/api/v1/actions",
            new JsonObject { ["name"] = "Made", ["review"] = forged, ["subActions"] = new JsonArray(new JsonObject { ["type"] = CaptureSubAction.Id }) });
        Assert.True(status is 200 or 201);
        Assert.True(StepApproval.IsLocked(Find("Made")));
    }

    [Fact]
    public async Task A_script_is_told_no_and_an_ordinary_action_runs()
    {
        var script = new ActionDefinition
        {
            Name = "Script",
            SubActions =
            [
                new()
                {
                    Type = "code.csharp",
                    Parameters = { ["code"] = """
                        using System;
                        public class CPHInline { public bool Execute() {
                            CPH.SetArgument("now", CPH.RunAction("Locked", true));
                            CPH.SetArgument("later", CPH.RunAction("Locked", false));
                            return true; } }
                        """ },
                },
                Capture(),
            ],
        };
        Assert.True(await Bot.Engine.RunAsync(script));
        var after = Bot.Engine.History.Entries.Single(e => e.ActionName == "Script").ArgsAfterRun!;
        Assert.Equal((false, false), (after["now"], after["later"]));
        Assert.Single(Bot.Runs);
    }
}
