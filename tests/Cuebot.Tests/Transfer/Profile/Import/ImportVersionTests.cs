using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportVersionTests
{
    [Fact]
    public async Task An_older_backup_cannot_silently_replace_a_newer_version_after_restart()
    {
        await using var w = new ImportWorld();
        var id = w.AddChat("Hello", "hello", [Say("First")]);
        using var first = await Backup(1);
        await w.Host.ImportAsync(first);
        w.Change(id, c => c["Actions"] = new JsonArray(Say("Second")));
        using var second = await Backup(2);
        await w.Host.ImportAsync(second);
        await w.RestartAsync();
        var plan = (await w.Host.ImportAsync(first)).Plan;
        Assert.False(plan.HasChanges);
        var item = plan.Items.Single(i => i.Name == "Hello");
        Assert.Contains("older", item.Why);
        Assert.Equal("Second", Message());
        await w.Host.ImportAsync(first, new() { TakeBackupVersion = new HashSet<SourceId> { item.Source } });
        Assert.Equal("First", Message());
        await w.Host.Import.UndoAsync();
        Assert.Equal("Second", Message());
        Assert.False((await w.Host.ImportAsync(second)).Plan.HasChanges);

        string Message() => w.Host.Action("Hello").SubActions.Single().Parameters["message"];
        async Task<SourceProfile> Backup(int day)
        {
            w.Source.Write();
            var path = w.Source.Backup();
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
            return await w.Source.Reader().ReadAsync(path);
        }
    }

    [Fact]
    public async Task A_host_opened_before_another_import_must_reopen_before_writing()
    {
        await using var w = new ImportWorld();
        var second = w.Open("cuebot");
        var stale = second.Import.Planner.Plan(await w.ReadAsync());
        w.AddChat("Hello", "hello", [Say("Hi")]);
        await w.ImportAsync();
        await Assert.ThrowsAsync<ImportStaleException>(() => second.Import.ApplyAsync(stale));
        await w.RestartAsync();
        Assert.NotNull(w.Host.Action("Hello"));
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task A_new_backup_that_disables_a_command_stops_its_approved_action()
    {
        await using var w = new ImportWorld();
        var id = w.AddChat("Hello", "hello", [Say("Hi")]);
        await w.ImportAsync();
        w.Host.Commands.SetEnabled(w.Host.Command("Hello").Id, true);
        w.Host.Edit(p =>
        {
            var action = p.Actions.Single();
            action.Enabled = true;
            Core.Actions.StepApproval.Approve(action, []);
        });
        w.Change(id, c => c["IsEnabled"] = false);
        await w.ImportAsync();
        Assert.False(w.Host.Action("Hello").Enabled);
        Assert.False(w.Host.Command("Hello").Enabled);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
    }
}
