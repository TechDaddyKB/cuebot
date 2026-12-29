using System.Text;
using Avalonia.Headless.XUnit;
using Cuebot.App;
using Cuebot.App.ViewModels.Servers;
using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Obs;
using Cuebot.Server;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.UiTests.Transfer;

/// <summary>The settings of a made-up Streamer.bot folder in the full app: every module brings its part, and nothing gets going.</summary>
public sealed class StreamerBotFolderSettingsTests : IDisposable
{
    private const string Secret = "made-up-password-9";
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-sbsettings-").FullName;
    private readonly SbFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [AvaloniaFact]
    public async Task Every_module_brings_its_settings_and_nothing_connects_or_listens()
    {
        _folder.Basics().File("obs.json", $$"""{"connections":[{"id":"f0000000-0000-0000-0000-000000000001","name":"Main","host":"10.0.0.2","port":4455,"password":"{{Secret}}","autoConnect":true,"default":true}]}""")
            .File("meld_studio.json", """{"connections":[{"name":"Meld","host":"10.0.0.3"}]}""")
            .File("midi.json", """{"inDevices":[{"name":"Pads","device":"nanoPAD2"}],"outDevices":[]}""")
            .File("settings.json", $$"""
            {"websockets":{"autoStart":true,"port":8090,"enableAuth":true,"authPassword":"{{Secret}}","connections":[{"id":"f0000000-0000-0000-0000-000000000002","name":"Scores","endpoint":"ws://10.0.0.5:1/","autoConnect":true}]},
             "http":{"autoStart":true,"port":7474},"udp":{"autoStart":true,"port":4242},"vTubeStudioSettings":{"autoConnect":true,"address":"127.0.0.1","port":8002},
             "slobsSettings":{"connections":[{"name":"SD","token":"{{Secret}}"}]},"speechToText":{"commands":[{"name":"Go","command":"go"}]},"credits":{"autoReset":6},
             "fileTails":{"fileTails":[{"name":"Log","filePath":"game.log"}]},"twitch":{"autoConnect":true} }
            """);
        await using var host = AppHost.Create(new AppPaths(_dir));
        var servers = new ServersViewModel(host.Get<ServerManager>());
        var import = host.Get<StreamerBotFolderImport>();
        import.Backup = () => null;
        var plan = import.Open(_folder.Root);
        string[] ids = ["obs", "streamlabs-desktop", "stream-apps", "apps", "servers", "midi", "voice-control", "watchers", "credits", "other-settings", "files", "sign-ins"];
        Assert.Empty(ids.Except(plan.Parts.Select(p => p.PartId)));
        Assert.Equal(0, plan.Parts.Sum(p => p.Clashes));

        var result = await import.ApplyAsync(plan);

        Assert.Equal((Secret, false), (host.Get<ObsService>().Default.Settings.Password, host.Get<ObsService>().Default.Settings.AutoConnect));
        Assert.Equal((Secret, false), (host.Get<ServerManager>().Settings.WebSocket.Password, host.Get<ServerManager>().Settings.WebSocket.Enabled));
        Assert.DoesNotContain(host.Get<ServerManager>().Statuses, s => s.Running);
        Assert.DoesNotContain(host.GetAll<IConnectionStatus>(), c => c.State is ConnectionState.Connected or ConnectionState.Connecting);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("Scores", Assert.Single(servers.CustomClients).Name);   // the open page shows it

        var texts = plan.Parts.SelectMany(p => p.Notes.Append(p.Title).Append(p.Text)).Concat(result.Lines).Concat(result.ToDo).ToList();
        Assert.DoesNotContain(texts, t => t.Contains(Secret, StringComparison.Ordinal) || t.Contains('—') || t.Trim().Length == 0);
        Assert.DoesNotContain(host.Get<AppLog>().Recent(), e => e.Message.Contains(Secret, StringComparison.Ordinal));
        foreach (var file in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            Assert.DoesNotContain(Secret, await reader.ReadToEndAsync());
        }

        Assert.Equal(0, import.Open(_folder.Root).Parts.Sum(p => p.Clashes));
    }
}
