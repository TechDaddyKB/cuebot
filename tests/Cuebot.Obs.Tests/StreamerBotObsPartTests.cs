using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Obs.Streamlabs;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.Obs.Tests;

public sealed class StreamerBotObsPartTests : IAsyncDisposable
{
    private const string Secret = "made-up-password-1";
    private readonly SbFolder _folder = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-obspart-").FullName;
    private readonly AppLog _log = new();
    private readonly JsonFile<ObsSettings> _file;
    private readonly ObsService _obs;

    public StreamerBotObsPartTests()
    {
        _folder.Basics().File("obs.json", $$"""
            {"connections":[
             {"id":"a0000000-0000-0000-0000-000000000001","name":"Second PC","host":"10.0.0.9","port":4456,"autoConnect":true,"password":"{{Secret}}","default":false},
             {"id":"a0000000-0000-0000-0000-000000000002","name":"Main","host":"127.0.0.1","port":4460,"autoConnect":true,"password":"{{Secret}}","default":true},
             {"id":"a0000000-0000-0000-0000-000000000003","name":"","host":"10.0.0.8"}]}
            """);
        _file = new JsonFile<ObsSettings>(Path.Combine(_dir, "obs.json"), _log);
        _obs = new ObsService(_file, new EventBus(_log), _log);
    }

    private StreamerBotObsPart Part => new(_obs, _file);
    private string Saved => File.ReadAllText(Path.Combine(_dir, "obs.json"));

    public async ValueTask DisposeAsync()
    {
        await _obs.DisposeAsync();
        _file.Dispose();
        _folder.Dispose();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task The_default_and_the_others_come_over_without_connecting_and_a_second_time_changes_nothing()
    {
        var plan = Part.Plan(_folder.Open())!;
        Assert.Equal(0, plan.Clashes);
        Assert.Contains(plan.Notes, n => n.Contains("no name", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("number", StringComparison.Ordinal));   // the default was not the first
        var done = await plan.Write(SbFolder.Write());

        Assert.Equal(["Main", "Second PC"], _obs.ConnectionNames);
        Assert.Equal(("127.0.0.1", 4460, Secret, false), (_obs.Default.Settings.Host, _obs.Default.Settings.Port, _obs.Default.Settings.Password, _obs.Default.Settings.AutoConnect));
        Assert.Equal(("10.0.0.9", 4456, false), (_obs.Get("Second PC").Settings.Host, _obs.Get("Second PC").Settings.Port, _obs.Get("Second PC").Settings.AutoConnect));
        Assert.DoesNotContain(Secret, Saved);
        Assert.DoesNotContain(Secret, SbFolder.Says(plan, done));
        Assert.DoesNotContain(_log.Recent(), e => e.Message.Contains(Secret, StringComparison.Ordinal));
        using (var again = new JsonFile<ObsSettings>(Path.Combine(_dir, "obs.json"), _log)) Assert.Equal(Secret, Assert.Single(again.Value.Connections).Password);

        var before = Saved;
        var second = Part.Plan(_folder.Open())!;
        Assert.Equal(0, second.Clashes);
        await second.Write(SbFolder.Write(replace: true));
        Assert.Equal(before, Saved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_connection_the_user_set_up_is_a_clash(bool replace)
    {
        (_obs.Default.Settings.Host, _obs.Default.Settings.Password, _obs.Default.Settings.AutoConnect) = ("10.0.0.1", "mine", true);
        var plan = Part.Plan(_folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        await plan.Write(SbFolder.Write(replace));
        Assert.Equal(replace ? ("127.0.0.1", Secret, false) : ("10.0.0.1", "mine", true), (_obs.Default.Settings.Host, _obs.Default.Settings.Password, _obs.Default.Settings.AutoConnect));
        Assert.Equal("OBS", _obs.Default.Name);   // steps may use the name
        Assert.Equal(2, _obs.Connections.Count);
    }

    [Fact]
    public async Task Undo_and_a_failed_save_leave_everything_as_it_was()
    {
        _file.SaveNow();
        var before = Saved;
        await (await Part.Plan(_folder.Open())!.Write(SbFolder.Write())).Undo();
        Assert.Equal(before, Saved);
        Assert.Equal(["OBS"], _obs.ConnectionNames);

        Directory.CreateDirectory(Path.Combine(_dir, "obs.json.tmp"));   // the file cannot be written
        await Assert.ThrowsAsync<IOException>(() => Part.Plan(_folder.Open())!.Write(SbFolder.Write()));
        Assert.Equal(["OBS"], _obs.ConnectionNames);
        Assert.Empty(_file.Value.Connections);
        Assert.Equal("", _file.Value.Password);
        Directory.Delete(Path.Combine(_dir, "obs.json.tmp"));
    }

    [Fact]
    public async Task Streamlabs_Desktop_keeps_its_token_protected()
    {
        _folder.File("settings.json", $$"""{"slobsSettings":{"connections":[{"name":"SD","host":"10.0.0.7","port":59651,"token":"{{Secret}}","autoConnect":true}]} }""");
        using var file = new JsonFile<StreamlabsSettings>(Path.Combine(_dir, "streamlabs-desktop.json"), _log);
        var plan = new StreamerBotStreamlabsPart(file).Plan(_folder.Open())!;
        var done = await plan.Write(SbFolder.Write());
        Assert.Equal(("10.0.0.7", 59651, Secret, false), (file.Value.Host, file.Value.Port, file.Value.Token, file.Value.AutoConnect));
        Assert.DoesNotContain(Secret, File.ReadAllText(file.FilePath) + SbFolder.Says(plan, done));
        Assert.Single(done.ToDo!);
        await done.Undo();
        Assert.Equal(("127.0.0.1", ""), (file.Value.Host, file.Value.Token));
    }
}
