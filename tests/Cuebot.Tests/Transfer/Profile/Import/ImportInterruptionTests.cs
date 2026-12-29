using System.Security.AccessControl;
using System.Security.Principal;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportInterruptionTests : IAsyncLifetime
{
    private readonly ImportWorld _world = new();
    private ImportHost Host => _world.Host;

    public Task InitializeAsync()
    {
        _world.AddChat("Hello", "hello", [Say("Welcome")]);
        _world.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Tip" }, [Say("Drink water")]);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _world.DisposeAsync().AsTask();

    [Fact]
    public async Task Only_the_owner_can_read_the_journal_and_no_temporary_copy_survives()
    {
        if (OperatingSystem.IsWindows())
        {
            var folder = Directory.CreateDirectory(Host.Folder);
            var acl = folder.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                FileSystemRights.Read, InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow));
            folder.SetAccessControl(acl);
        }
        var running = Path.Combine(Host.Folder, ImportJournal.RunningName);
        File.WriteAllText(running + ".tmp", "abandoned");
        Host.Import.Recover();
        Assert.False(File.Exists(running + ".tmp"));
        Host.Import.Transaction.Written = step =>
        {
            if (step == "begin") Check(running);
        };
        await _world.ImportAsync();
        Check(Path.Combine(Host.Folder, ImportJournal.UndoName));
        await Host.Import.UndoAsync();
        Assert.Empty(Directory.GetFiles(Host.Folder, "import-undo*"));

        static void Check(string file)
        {
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
                return;
            }

            using var user = WindowsIdentity.GetCurrent();
            var allowed = new[]
            {
                user.User!,
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            };
            var acl = new FileInfo(file).GetAccessControl();
            Assert.True(acl.AreAccessRulesProtected);
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow)
                    Assert.Contains((SecurityIdentifier)rule.IdentityReference, allowed);
        }
    }

    [Fact]
    public async Task A_switch_between_writes_stops_the_import()
    {
        var before = Host.State();
        var switching = false;
        Host.Import.ActiveProfile = () => ("main", switching);
        Host.Import.Transaction.Written = step => switching |= step == "action";
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _world.ImportAsync());
        await _world.RestartAsync();
        Host.Import.Recover();
        Assert.Equal(before, Host.State());
    }

    [Fact]
    public async Task A_second_host_cannot_take_back_an_import_that_is_still_running()
    {
        Host.Import.Transaction.Written = step =>
        {
            if (step != "action") return;
            var other = _world.Open("cuebot");
            Assert.Null(other.Import.Recover());
            Assert.True(File.Exists(Path.Combine(Host.Folder, ImportJournal.RunningName)));
        };
        await _world.ImportAsync();
        await _world.RestartAsync();
        Assert.NotNull(Host.Action("Hello"));
        Assert.NotNull(Host.Import.PreviewUndo());
    }

    [Fact]
    public async Task Taking_the_backup_version_does_not_consent_to_replacing_later_edits()
    {
        var first = await _world.ImportAsync();
        var id = first.Plan.Items.Single(i => i.Name == "Hello").Source;
        Host.Edit(p => p.Actions.Single(a => a.Name == "Hello").Group = "Edited");
        var options = new ProfileImportOptions { TakeBackupVersion = new HashSet<SourceId> { id } };
        var plan = Host.Import.Planner.Plan(await _world.ReadAsync(), options: options);
        Host.Edit(p => p.Actions.Single(a => a.Name == "Hello").Group = "New work");
        await Assert.ThrowsAsync<ImportStaleException>(() => Host.Import.ApplyAsync(plan));
        Assert.Equal("New work", Host.Action("Hello").Group);
    }

    [Fact]
    public async Task The_backup_error_does_not_repeat_private_data()
    {
        const string marker = "PRIVATE-MARKER";
        Host.Import.Backup = () => throw new IOException(marker);
        var error = await Assert.ThrowsAsync<ImportBackupException>(() => _world.ImportAsync());
        Assert.DoesNotContain(marker, error.ToString());
        Assert.DoesNotContain(marker, string.Join('\n', Host.Log.Recent()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_crash_after_each_recovery_write_is_safe(bool undo)
    {
        if (undo) await _world.ImportAsync();
        Host.Edit(p => p.Actions.Add(new() { Name = "Mine" }));
        Host.Commands.Save(new() { Name = "Mine", Commands = ["!mine"] });
        Host.Save();
        var before = Host.State();
        var cuts = new List<string>();
        Host.Import.Transaction.Written = step =>
        {
            if (step is not ("ledger" or "complete")) cuts.Add(_world.Copy(step));
        };
        if (undo) await Host.Import.UndoAsync();
        else await _world.ImportAsync();
        foreach (var cut in cuts)
        {
            var first = _world.Open(cut);
            var restarts = new List<string>();
            first.Import.Transaction.Written = step =>
            {
                var name = cut + "-" + step.Replace(':', '-');
                restarts.Add(_world.Copy(name, first));
            };
            Assert.False(first.Import.Recover()!.Finished);
            Assert.NotEmpty(restarts);
            foreach (var restart in restarts)
            {
                var second = _world.Open(restart);
                second.Import.Recover();
                Assert.True(before == second.State(), restart);
                Assert.Equal(undo, second.Import.PreviewUndo() is not null);
            }
        }
    }
}
