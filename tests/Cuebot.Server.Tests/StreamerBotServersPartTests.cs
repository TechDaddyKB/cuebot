using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.Server.Tests;

public sealed class StreamerBotServersPartTests : IAsyncDisposable
{
    private const string Secret = "made-up-password-2";
    private const string ClientId = "b0000000-0000-0000-0000-000000000001", ServerId = "b0000000-0000-0000-0000-000000000002";
    private readonly SbFolder _folder = new();
    private readonly AppPaths _paths = new(Directory.CreateTempSubdirectory("cuebot-serverspart-").FullName);
    private readonly TestBot _bot = new();
    private readonly JsonFile<ServerSettings> _file;
    private readonly ServerManager _manager;

    public StreamerBotServersPartTests()
    {
        _file = new JsonFile<ServerSettings>(_paths.File("servers.json"), _bot.Log);
        _manager = new ServerManager(_file, _bot.Services);
        _file.SaveNow();
        Settings();
        Put("web/index.html", "<p>hi</p>");
        Put("web/js/app.js", "1");
        Put("web/users.db", "x");
        Put("web/.env", "x");
        Put("web/token.json", "x");
    }

    private void Settings(string mapping = """ "donothon":"web" """) => _folder.Basics().File("settings.json", $$"""
        {"websockets":{"autoStart":true,"address":"0.0.0.0","port":8090,"endpoint":"/","enableAuth":true,"authEnforce":false,"authPassword":"{{Secret}}",
          "connections":[{"id":"{{ClientId}}","name":"Scores","endpoint":"ws://10.0.0.5:9001/feed","autoConnect":true,"reconnectOnDisconnect":true,"retryInterval":30},{"name":"Broken","endpoint":""}],
          "servers":[{"id":"{{ServerId}}","name":"Game","address":"127.0.0.1","port":9100,"endpoint":"/game","autoStart":true}]},
         "udp":{"autoStart":true,"port":4243},"http":{"autoStart":true,"address":"127.0.0.1","port":7475,"mapping":{ {{mapping}} } } }
        """);

    private void Put(string path, string text)
    {
        var file = Path.Combine(_folder.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private StreamerBotServersPart Part => new(_manager, _file, _paths);
    private string Saved => File.ReadAllText(_paths.File("servers.json"));
    private string Web => Path.Combine(_paths.Shared, StreamerBotServersPart.WebFolder);

    public async ValueTask DisposeAsync()
    {
        await _manager.DisposeAsync();
        _file.Dispose();
        await _bot.DisposeAsync();
        _folder.Dispose();
        Directory.Delete(_paths.Root, recursive: true);
    }

    [Fact]
    public async Task Servers_clients_and_web_folders_come_over_switched_off()
    {
        var plan = Part.Plan(_folder.Open())!;
        Assert.Equal(0, plan.Clashes);
        var done = await plan.Write(SbFolder.Write());

        var s = _manager.Settings;
        Assert.Equal((false, "0.0.0.0", 8090, true, false, Secret), (s.WebSocket.Enabled, s.WebSocket.Address, s.WebSocket.Port, s.WebSocket.AuthenticationEnabled, s.WebSocket.EnforceAuthentication, s.WebSocket.Password));
        Assert.Equal((false, 7475, false, 4243), (s.Http.Enabled, s.Http.Port, s.Udp.Enabled, s.Udp.Port));
        Assert.False(s.AllowLan);
        var client = Assert.Single(s.CustomClients);
        Assert.Equal((Guid.Parse(ClientId), "Scores", "ws://10.0.0.5:9001/feed", false, true, 30), (client.Id, client.Name, client.Url, client.AutoConnect, client.AutoReconnect, client.ReconnectSeconds));
        var server = Assert.Single(s.CustomServers);
        Assert.Equal((Guid.Parse(ServerId), "Game", 9100, "/game", false), (server.Id, server.Name, server.Port, server.Endpoint, server.AutoStart));
        var mapping = Assert.Single(s.Http.Mappings);
        Assert.Equal(("/donothon", Path.Combine(Web, "web")), (mapping.Path, mapping.Folder));
        Assert.Equal(["index.html", "js/app.js"], Directory.GetFiles(mapping.Folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(mapping.Folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(_manager.Statuses, x => x.Running);

        var says = SbFolder.Says(plan, done);
        Assert.DoesNotContain(Secret, says + Saved);
        Assert.DoesNotContain(_bot.Log.Recent(), e => e.Message.Contains(Secret, StringComparison.Ordinal));
        foreach (var wanted in new[] { "Close Streamer.bot first", "allow LAN", "file://", "same port as one of Cuebot's own", "3 files and folders", "no usable address" }) Assert.Contains(wanted, says);
    }

    [Fact]
    public async Task A_web_folder_comes_out_of_a_zip_of_the_whole_folder_too()
    {
        var zip = _folder.ZipAll();
        using (var source = StreamerBotSource.Open(zip)) await Part.Plan(source)!.Write(SbFolder.Write());
        var folder = Assert.Single(_manager.Settings.Http.Mappings).Folder;
        Assert.Equal(Path.Combine(Web, "web"), folder);
        Assert.True(File.Exists(Path.Combine(folder, "js", "app.js")));   // the private copy of the zip is gone, this one stays

        using (var again = StreamerBotSource.Open(zip)) Assert.Equal(0, Part.Plan(again)!.Clashes);
        File.Delete(zip);
    }

    [Fact]
    public async Task A_second_time_nothing_changes_and_nothing_is_copied_again()
    {
        await Part.Plan(_folder.Open())!.Write(SbFolder.Write());
        _manager.Settings.WebSocket.Enabled = true;   // the user switched it on meanwhile
        _file.SaveNow();
        var before = Saved;
        var plan = Part.Plan(_folder.Open())!;
        Assert.Equal(0, plan.Clashes);
        await plan.Write(SbFolder.Write(replace: true));
        Assert.Equal(before, Saved);
        Assert.Single(Directory.GetDirectories(Web));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_the_user_set_in_Cuebot_is_a_clash(bool replace)
    {
        var s = _manager.Settings;
        (s.WebSocket.Port, s.WebSocket.Enabled) = (8099, true);
        s.CustomClients.Add(new CustomWebSocketClientDefinition { Name = "scores", Url = "ws://127.0.0.1:1/", AutoConnect = true });
        s.Http.Mappings.Add(new HttpMapping { Path = "/donothon/", Folder = _paths.Logs });
        var plan = Part.Plan(_folder.Open())!;
        Assert.Equal(3, plan.Clashes);
        await plan.Write(SbFolder.Write(replace));
        Assert.Equal(replace ? (8090, false) : (8099, true), (s.WebSocket.Port, s.WebSocket.Enabled));
        Assert.Equal(replace ? ("ws://10.0.0.5:9001/feed", false) : ("ws://127.0.0.1:1/", true), (Assert.Single(s.CustomClients).Url, s.CustomClients[0].AutoConnect));
        Assert.Equal(replace ? Path.Combine(Web, "web") : _paths.Logs, Assert.Single(s.Http.Mappings).Folder);
        Assert.Equal(replace, Directory.Exists(Web));
    }

    [Fact]
    public async Task Undo_and_a_failed_save_put_everything_back()
    {
        var (before, webSocket) = (Saved, _manager.Settings.WebSocket);
        await (await Part.Plan(_folder.Open())!.Write(SbFolder.Write())).Undo();
        Assert.Equal(before, Saved);
        Assert.Same(webSocket, _manager.Settings.WebSocket);   // the server holds on to it
        Assert.Equal("", webSocket.Password);
        Assert.Empty(Directory.GetDirectories(Web));

        Directory.CreateDirectory(_paths.File("servers.json.tmp"));
        await Assert.ThrowsAsync<IOException>(() => Part.Plan(_folder.Open())!.Write(SbFolder.Write()));
        Directory.Delete(_paths.File("servers.json.tmp"));
        Assert.Empty(_manager.Settings.Http.Mappings);
        Assert.Empty(Directory.GetDirectories(Web));
    }

    [Theory]
    [InlineData(""" "all":"." """, "its data and logins")]
    [InlineData(""" "all":"data" """, "its data and logins")]
    [InlineData(""" "gone":"nowhere" """, "cannot be found")]
    public async Task Streamer_bots_own_folders_and_missing_ones_stay_out(string mapping, string why)
    {
        Settings(mapping);
        var done = await Part.Plan(_folder.Open())!.Write(SbFolder.Write());
        Assert.Empty(_manager.Settings.Http.Mappings);
        Assert.Contains(done.ToDo!, t => t.Contains(why, StringComparison.Ordinal));
        Assert.False(Directory.Exists(Web));
    }

    [Fact]
    public async Task A_folder_elsewhere_keeps_its_path_and_a_zip_cannot_give_the_files()
    {
        Settings($$""" "logs":"{{_paths.Logs.Replace(@"\", @"\\", StringComparison.Ordinal)}}","donothon":"web" """);
        var done = await Part.Plan(StreamerBotSource.Open(_folder.Zip("")))!.Write(SbFolder.Write());
        Assert.Equal(("/logs", _paths.Logs), (Assert.Single(_manager.Settings.Http.Mappings).Path, _manager.Settings.Http.Mappings[0].Folder));
        Assert.Contains(done.ToDo!, t => t.Contains("this zip does not have", StringComparison.Ordinal));
        Assert.False(Directory.Exists(Web));
    }

    [Fact]
    public async Task Links_are_not_followed()
    {
        if (OperatingSystem.IsWindows()) return;   // making a link needs rights there
        Directory.CreateSymbolicLink(Path.Combine(_folder.Root, "web", "more"), _folder.Data);
        File.CreateSymbolicLink(Path.Combine(_folder.Root, "web", "settings.html"), Path.Combine(_folder.Data, "settings.json"));
        await Part.Plan(_folder.Open())!.Write(SbFolder.Write());
        Assert.Equal(2, Directory.GetFiles(Path.Combine(Web, "web"), "*", SearchOption.AllDirectories).Length);

        // A mapping that is a link itself is used where it is.
        Directory.CreateSymbolicLink(Path.Combine(_folder.Root, "linked"), Path.Combine(_folder.Root, "web"));
        Settings(""" "linked":"linked" """);
        var done = await Part.Plan(_folder.Open())!.Write(SbFolder.Write());
        Assert.Contains(done.ToDo!, t => t.Contains("Do not delete", StringComparison.Ordinal));
        Assert.Single(Directory.GetDirectories(Web));
    }

    [Fact]
    public async Task Too_many_files_are_not_copied()
    {
        var many = Directory.CreateDirectory(Path.Combine(_folder.Root, "web", "many")).FullName;
        for (var i = 0; i <= StreamerBotFiles.MostFiles; i++) File.Create(Path.Combine(many, i + ".txt")).Dispose();
        var done = await Part.Plan(_folder.Open())!.Write(SbFolder.Write());
        Assert.Contains(done.ToDo!, t => t.Contains("too big to copy", StringComparison.Ordinal));
        Assert.Equal(Path.Combine(_folder.Root, "web"), Assert.Single(_manager.Settings.Http.Mappings).Folder);
        Assert.False(Directory.Exists(Web));
    }
}
