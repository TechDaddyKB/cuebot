using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Points;
using Cuebot.Core.Variables;

namespace Cuebot.UiTests;

/// <summary>With the app's real registrations, a scheduled reset has a backup of the balances to make first.</summary>
public sealed class PointsResetBackupTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-points-reset-").FullName;
    private readonly AppHost _host;

    public PointsResetBackupTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void The_backup_before_a_reset_holds_the_balances()
    {
        var points = _host.Get<PointsService>();
        points.Set("twitch", "1", "Alice", 4321);
        _host.Get<UserVariables>().Flush();

        var name = points.BackupBeforeReset!();

        using var zip = ZipFile.OpenRead(Directory.EnumerateFiles(_dataDir, "*points-reset*.zip", SearchOption.AllDirectories).Single());
        Assert.Contains("points-reset", name);
        using var reader = new StreamReader(zip.GetEntry(UserVariables.FileName)!.Open());
        Assert.Contains("4321", reader.ReadToEnd());
    }
}
