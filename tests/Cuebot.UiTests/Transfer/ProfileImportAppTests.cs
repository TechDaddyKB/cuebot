using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Cuebot.App;
using Cuebot.App.ViewModels.Actions;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Tests.Transfer.Profile;
using Cuebot.Tests.Transfer.Profile.Import;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.UiTests.Transfer;

/// <summary>The move from another bot over the whole app: its steps exist there, a backup is made, a cut-off import is repaired at the start.</summary>
public sealed class ProfileImportAppTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-import-").FullName;
    private readonly SourceFixture _source = new();

    public void Dispose()
    {
        _source.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Every form the steps can take.</summary>
    private void Fill()
    {
        JsonObject Count(string amount, int mode = 0) => Step("CounterActionModel", 8, new() { ["CounterName"] = "wins", ["ActionType"] = mode, ["Amount"] = amount });
        JsonObject If(int clauses, int combine, bool repeat, int compare = 0) => Step("ConditionalActionModel", 17, new()
        {
            ["Operator"] = combine, ["RepeatWhileTrue"] = repeat, ["CaseSensitive"] = clauses > 1, ["Actions"] = new JsonArray(Count("1")),
            ["Clauses"] = new JsonArray([.. Enumerable.Range(0, clauses).Select(_ => (JsonNode)new JsonObject { ["ComparisionType"] = compare, ["Value1"] = "%a%", ["Value2"] = "1", ["Value3"] = "2" })]),
        });
        _source.Json["Counters"] = new JsonObject { ["wins"] = new JsonObject { ["Name"] = "wins", ["Amount"] = 1 } };
        var target = _source.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "Target", ["Triggers"] = new JsonArray("target") });
        var steps = new JsonArray
        {
            Step("ChatActionModel", 1, new() { ["ChatText"] = "a" }), Step("ChatActionModel", 1, new() { ["ChatText"] = "a", ["SendAsStreamer"] = true }),
            Step("ChatActionModel", 1, new() { ["ChatText"] = "a", ["IsWhisper"] = true }), Step("WaitActionModel", 7, new() { ["Amount"] = "1" }),
            Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(Count("1")) }),
            Step("RepeatActionModel", 40, new() { ["Amount"] = "2", ["Actions"] = new JsonArray(Count("1")) }),
            Step("RepeatActionModel", 40, new() { ["Amount"] = "%n%", ["Actions"] = new JsonArray(Count("1")) }),
            Step("RandomActionModel", 37, new() { ["Amount"] = "1", ["PersistNoDuplicates"] = true, ["Actions"] = new JsonArray(Count("1")) }),
            Count("1", 1), Count("1", 2),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "one", ["ReplacementText"] = "1" }),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "two", ["ReplacementText"] = "1", ["MakeGloballyUsable"] = true }),
            If(9, 0, false), If(9, 1, true), If(3, 2, false), If(1, 0, true),
            Step("InputActionModel", 4), Step("FutureActionModel", 901, new() { ["Actions"] = new JsonArray(Count("1")) }),
        };
        for (var compare = 0; compare <= 13; compare++) steps.Add(If(1, 0, false, compare));
        for (var mode = 0; mode <= 12; mode++)
            steps.Add(Step("CommandActionModel", 20, new() { ["ActionType"] = mode, ["CommandID"] = target, ["CommandGroupName"] = "g", ["Arguments"] = mode == 10 ? "5" : "a" }));
        steps.Add(Step("CommandActionModel", 20, new() { ["ActionType"] = 10, ["CommandID"] = target }));
        _source.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "All", ["Triggers"] = new JsonArray("all") }, steps);
        _source.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "Services", ["Triggers"] = new JsonArray("services") }, [.. ServiceStepTable.Rows.Select(r => r.Step())]);
        _source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Timer" });
    }

    [AvaloniaFact]
    public async Task Every_imported_step_is_one_the_app_has_and_there_is_a_backup_first()
    {
        Fill();
        await using var host = AppHost.Create(new AppPaths(_dir));
        var service = host.Get<ProfileImportService>();
        using var source = await _source.ReadAsync();
        var result = await service.ApplyAsync(service.Planner.Plan(source));

        Assert.Contains(host.Backups.List(), b => Path.GetFileName(b.Name) == Path.GetFileName(result.Backup));
        var registry = host.Get<Registry>();
        var steps = host.Get<ProfileService>().Snapshot.Actions.SelectMany(a => TransferReferences.Walk(a.SubActions)).ToList();
        Assert.True(steps.Select(s => s.Type).Distinct().Count() >= 100, string.Join(' ', steps.Select(s => s.Type).Distinct()));
        foreach (var step in steps.Where(s => !BundleImporter.IsPlaceholder(s)))
        {
            var handler = registry.GetSubAction(step.Type);
            Assert.True(handler is not null, $"no sub-action {step.Type}");
            foreach (var (key, value) in step.Parameters)
            {
                var parameter = handler!.Parameters.FirstOrDefault(p => p.Key == key);
                Assert.True(parameter is not null, $"{step.Type} has no parameter '{key}'");
                if (parameter!.Kind == ParameterKind.Choice && parameter.Choices.Count > 0 && !value.Contains('%'))
                    Assert.True(parameter.Choices.Contains(value, StringComparer.OrdinalIgnoreCase), $"{step.Type}: '{value}' is no option of '{key}'");
            }
        }
        foreach (var trigger in host.Get<ProfileService>().Snapshot.Actions.SelectMany(a => a.Triggers)) Assert.NotNull(registry.GetTrigger(trigger.Type));
    }

    [AvaloniaFact]
    public async Task A_copy_of_an_approved_profile_action_starts_off_and_needs_review()
    {
        Fill();
        await using var host = AppHost.Create(new AppPaths(_dir));
        var service = host.Get<ProfileImportService>();
        using var source = await _source.ReadAsync();
        await service.ApplyAsync(await service.Planner.PlanAsync(source));
        var action = host.Get<ProfileService>().Profile.Actions.Single(a => a.Name == "Timer");
        StepApproval.Approve(action, []);
        action.Enabled = true;
        var copy = Assert.Single(EditorClip.Of(action).CloneWithNewIds().Actions);
        Assert.True(StepApproval.IsLocked(copy));
        Assert.False(copy.Enabled);
        Assert.True(action.Enabled);
        Assert.False(StepApproval.IsLocked(action));
    }

    [AvaloniaFact]
    public async Task An_import_that_was_cut_off_is_gone_at_the_next_start()
    {
        Fill();
        var crashed = Directory.CreateDirectory(Path.Combine(_dir, "crashed")).FullName;
        await using (var host = AppHost.Create(new AppPaths(Path.Combine(_dir, "first"))))
        {
            var service = host.Get<ProfileImportService>();
            service.Transaction.Written = step =>
            {
                if (step != ActionStore.Id) return;
                foreach (var file in Directory.GetFiles(host.Get<AppPaths>().Root))
                    if (!file.EndsWith(".tmp", StringComparison.Ordinal)) File.Copy(file, Path.Combine(crashed, Path.GetFileName(file)));
            };
            using var source = await _source.ReadAsync();
            await service.ApplyAsync(service.Planner.Plan(source));
        }
        Assert.Contains("\"Target\"", File.ReadAllText(Path.Combine(crashed, "actions.json")));

        await using var again = AppHost.Create(new AppPaths(crashed));
        Assert.DoesNotContain(again.Get<ProfileService>().Snapshot.Actions, a => a.Name is "Target" or "All");
        Assert.False(File.Exists(Path.Combine(crashed, ImportJournal.RunningName)));
    }
}
