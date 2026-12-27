using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Tests.Commands;
using Cuebot.Tests.Engine;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>An imported action nobody approved cannot run or charge, whichever way it is started.</summary>
public sealed class ImportLockTests : IAsyncLifetime
{
    /// <summary>Stands for the part of the move that brings the points over.</summary>
    private sealed class Points : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => "";
    }

    private readonly ImportWorld _w = new(s => s.AddSingleton<IImportLinks, Points>());

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;
    private long Balance => H.Points.Get("Twitch", "1");
    private object? Wins => H.Globals.GetValue("wins");

    private IReadOnlyList<BotEvent> Say(string text) => H.Get<CommandService>().Handle(Chat.Message(text));

    private static SubActionDefinition Run(string action, params (string Key, string Value)[] settings) =>
        new() { Type = "core.runAction", Parameters = new(settings.Select(s => KeyValuePair.Create(s.Key, s.Value))) { ["action"] = action } };

    private async Task ImportAsync()
    {
        JsonArray Count() => [SourceFixture.Step("CounterActionModel", 8, new() { ["CounterName"] = "wins", ["ActionType"] = 0, ["Amount"] = "1" })];
        JsonArray Cost() => [Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = SourceFixture.Coins, ["RequirementType"] = 0, ["MinAmount"] = 4 })];
        var id = _w.AddChat("Win", "win", Count(), Cost());
        _w.AddChat("Again", "again", [SourceFixture.Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = id, ["WaitForCommandToFinish"] = true })], Cost());
        _w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Timer" }, Count());
        await _w.ImportAsync();
        H.Points.Set("Twitch", "1", "alice", 10);
        H.Get<ActionEngine>().Start();
    }

    /// <summary>The streamer switches everything on without reading it.</summary>
    private void SwitchOn()
    {
        H.Edit(p =>
        {
            p.Actions.ForEach(a => a.Enabled = true);
            p.TimerGroups!.ForEach(g => g.Enabled = true);
        });
        foreach (var command in H.Commands.Snapshot) H.Commands.SetEnabled(command.Id, true);
    }

    private async Task TryEveryWayAsync()
    {
        var engine = H.Get<ActionEngine>();
        Assert.DoesNotContain(Say("!win").Concat(Say("!again")), e => e.Type == CommandService.TriggeredEvent);
        var args = Chat.Message("!go").Args;
        foreach (var name in new[] { "Win", "Again", "Timer" })
        {
            await engine.RunAsync(H.Action(name), args);
            await engine.RunAsync(new ActionDefinition { Name = "Caller", SubActions = [Run(name, ("wait", "true"))] }, args);
            await engine.RunAsync(new ActionDefinition { Name = "Caller", SubActions = [Run(name, ("wait", "true"), (CommandRunCheck.Setting, "true"))] }, args);
            await engine.RunAsync(new ActionDefinition { Name = "Caller", SubActions = [Run(H.Action(name).Id.ToString(), ("useQueue", "true"))] }, args);
        }
        Assert.Equal(0, engine.Queues.GetPendingCount(null));
        Assert.DoesNotContain(engine.History.Entries, e => e.ActionName != "Caller");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nothing_runs_and_nothing_is_paid(bool switchedOn)
    {
        await ImportAsync();
        if (switchedOn) SwitchOn();
        await TryEveryWayAsync();
        Assert.Equal((7L, 10L), (Wins, Balance));
    }

    [Fact]
    public async Task An_action_listening_to_every_command_cannot_charge_for_a_locked_import()
    {
        await ImportAsync();
        H.Edit(p => p.Actions.Add(new() { Name = "Watcher", Triggers = [new() { Type = CommandService.TriggeredEvent }] }));
        H.Commands.SetEnabled(H.Command("Win").Id, true);
        Assert.DoesNotContain(Say("!win"), e => e.Type == CommandService.TriggeredEvent);
        Assert.Equal(10L, Balance);
    }

    [Fact]
    public async Task After_approval_the_command_works_and_costs_what_it_did()
    {
        await ImportAsync();
        SwitchOn();
        H.Edit(p => p.Actions.ForEach(a => StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash))));
        Say("!win");
        await EngineHarness.Until(() => Wins is 8L, "the first run");
        Assert.Equal(6L, Balance);
        Say("!again");   // pays for itself, but then there is not enough left for the command it runs
        await EngineHarness.Until(() => H.Get<ActionEngine>().History.Entries.Any(e => e.ActionName == "Again" && e.State == ActionRunState.Completed), "the second run");
        Assert.Equal((8L, 2L), (Wins, Balance));
    }
}
