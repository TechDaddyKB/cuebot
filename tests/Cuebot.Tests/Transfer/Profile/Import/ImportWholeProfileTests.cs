using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Whole made-up profiles: everything is accounted for, the report and the import agree, nothing private leaks.</summary>
public sealed class ImportWholeProfileTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData("normal")]
    [InlineData("old")]
    [InlineData("empty")]
    [InlineData("damaged")]
    public async Task Every_row_and_step_is_accounted_for_and_no_login_is_kept(string variant)
    {
        using var f = new SourceFixture();
        var made = ProfileMaker.Write(f.Folder, new ProfileOptions(Version: variant == "old" ? 7 : 8, ViewerCount: variant == "empty" ? 0 : 8,
            Unknowns: variant == "damaged", DamagedRow: variant == "damaged"));
        await using var host = new ImportHost(_dir.Path);
        using var source = await f.Reader().ReadAsync(made.BackupPath);
        var first = host.Import.Planner.Plan(source);
        var report = first.Report;

        var result = await host.Import.ApplyAsync(first);

        // The same rows with the same answers as in the report.
        var plan = result.Plan;
        Assert.Equal(report.Items.Select(i => (i.Section, i.Name, i.Outcome, i.Count)),
            plan.Items.Take(report.Items.Count).Select(i => (i.Source.Section, i.Name, i.Outcome, i.Count)));
        Assert.All(plan.Items.Where(i => !i.IsWritten), i => Assert.NotEqual("", i.Why));
        // Nothing that stays out or has to stay off is promised, and no line says a thing twice.
        var promised = plan.Items.Where(i => i.Name != "Settings you did not use" && i.Outcome is MoveOutcome.Ready or MoveOutcome.Differs && (i.KeptOff.Count > 0 || i.Status is ProfileImportStatus.Skipped or ProfileImportStatus.YouDeleted or ProfileImportStatus.Clash))
            .Select(i => $"{i.Source.Section} {i.Name}: {i.Status} {i.Outcome}. {i.Why} {string.Join(' ', i.KeptOff)}").ToList();
        Assert.True(promised.Count == 0, string.Join('\n', promised));
        var twice = plan.Report.Items.SelectMany(i => i.Reasons.GroupBy(r => (r.Where, r.Text)).Where(g => g.Count() > 1).Select(g => $"{i.Name}: {g.Key}")).ToList();
        Assert.True(twice.Count == 0, string.Join('\n', twice));
        Assert.Equal(0, plan.Report.NotAccountedFor);
        foreach (var command in source.Commands.Where(CommandImport.HasAction))
        {
            var item = plan.Items.Single(i => i.Source == command.Id);
            Assert.Equal(ProfileImportStatus.New, item.Status);
            var action = host.Profile.Snapshot.FindAction(SourceProfileIds.Derive(source.Info.Id.ToString("D"), $"Commands/{command.Id.Key}/action"))!;
            Assert.Equal(command.Steps.Count, action.SubActions.Count);   // no step is lost
            Assert.False(action.Enabled);
            Assert.True(StepApproval.IsLocked(action) || action.SubActions.Count == 0 || StepApproval.Pending(action).Count == 0);
            Assert.NotNull(action.Review);
        }

        // Steps nobody can do yet say what they were and cannot run.
        var steps = host.Profile.Snapshot.Actions.SelectMany(a => TransferReferences.Walk(a.SubActions)).ToList();
        var notes = steps.Where(s => s.Parameters.ContainsKey(BundleImporter.PlaceholderMarkerKey)).ToList();
        Assert.True(notes.Count > 40);
        Assert.All(notes, n => Assert.Equal(("core.comment", false, SourceStepTranslators.PlaceholderSource), (n.Type, n.Enabled, n.Parameters[BundleImporter.PlaceholderMarkerKey])));
        Assert.All(notes, n => Assert.StartsWith("Not brought over: ", n.Parameters["text"], StringComparison.Ordinal));
        if (variant == "damaged") Assert.Contains(notes, n => n.Parameters["text"].Contains("Unknown step", StringComparison.Ordinal));

        // A second version, so that the undo data holds imported things too.
        host.Import.SetDone(host.Import.ToDo[0].Id, true);
        Assert.False(host.Import.Planner.Plan(source).HasChanges);
        host.Edit(p => p.Actions.RemoveAll(a => a.Group != "Mine"));
        await host.ImportAsync(source, new() { TakeBackupVersion = plan.Items.Select(i => i.Source).ToHashSet() });
        host.Save();

        var files = Directory.GetFiles(_dir.Path, "*", SearchOption.AllDirectories).ToDictionary(p => Path.GetRelativePath(_dir.Path, p), ImportWorld.ReadShared);
        files["log"] = string.Join('\n', host.Log.Recent());
        Assert.Contains(ImportLedger.FileName, files.Keys);
        Assert.Contains(ImportJournal.UndoName, files.Keys);
        Assert.Contains(ImportToDoList.FileName, files.Keys);
        foreach (var (file, text) in files)
        {
            Assert.Equal([], made.Secrets.Where(s => text.Contains(s.Value, StringComparison.OrdinalIgnoreCase)).Select(s => $"{file}: {s.Key}"));
            // Viewers are named only where Cuebot keeps viewers, and their notes are only where notes are.
            var keepsNotes = file == ViewerNotes.FileName || file.StartsWith("import-viewers", StringComparison.Ordinal);
            var keepsNames = keepsNotes || file is "user-variables.json" or "watch-time-viewers.json" or AutoModService.DataFile;
            Assert.Equal([], made.PrivateMarkers.Where(m => m.StartsWith("PRIVATE-NOTE", StringComparison.Ordinal) ? !keepsNotes : !keepsNames).Where(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)).Select(m => $"{file}: {m}"));
        }

        // The ledger and the list hold no names or texts of the source at all.
        var names = source.Commands.Select(c => c.Name).Concat(source.Counters.Select(c => c.Name)).Concat(source.CommandGroups.Select(g => g.Name)).Where(n => n.Length > 4);
        foreach (var name in names)
        {
            Assert.DoesNotContain($"\"{name}\"", files[ImportLedger.FileName], StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain($"\"{name}\"", files[ImportToDoList.FileName], StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain(source.Info.Id.ToString(), files[ImportLedger.FileName], StringComparison.OrdinalIgnoreCase);
    }
}
