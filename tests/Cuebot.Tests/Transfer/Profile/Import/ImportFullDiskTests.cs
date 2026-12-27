using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Opt in with an empty 2 MiB test volume. Fill only that volume, never the normal test folder.</summary>
public sealed class ImportFullDiskTests
{
    [Fact]
    public async Task A_full_disk_at_each_store_leaves_the_previous_state_after_restart()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_IMPORT_TEST_VOLUME") is not { } volume) return;
        var root = Directory.CreateDirectory(Path.Combine(volume, Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await using var w = new ImportWorld();
            w.AddChat("Hello", "hi", [ImportWorld.Say("Message")]);
            w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Reminder" }, [ImportWorld.Say("Welcome")]);
            var source = await w.ReadAsync();
            foreach (var undo in new[] { false, true })
            foreach (var stop in new[] { "before", "begin", "queue", "action", "command", "timerGroup", "global", "todo" })
            {
                var dir = Path.Combine(root, stop);
                string before;
                var filler = Path.Combine(root, "full");
                void Fill() => Assert.Throws<IOException>(() => File.WriteAllBytes(filler, new byte[3 * 1024 * 1024]));
                await using (var host = new ImportHost(dir))
                {
                    if (undo) await host.ImportAsync(source);
                    before = host.State();
                    if (stop == "before") Fill();
                    host.Import.Transaction.Written = step => { if (step == stop) Fill(); };
                    await Assert.ThrowsAsync<ImportFailedException>(async () => { if (undo) await host.Import.UndoAsync(); else await host.ImportAsync(source); });
                    Assert.True(before == host.State(), stop);
                    Assert.False(File.Exists(Path.Combine(dir, "import-running.json.tmp")));
                }
                File.Delete(filler);
                await using (var host = new ImportHost(dir))
                {
                    host.Import.Recover();
                    Assert.True(before == host.State(), stop);
                    Assert.Equal(undo, host.Import.PreviewUndo() is not null);
                }
                Directory.Delete(dir, true);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
