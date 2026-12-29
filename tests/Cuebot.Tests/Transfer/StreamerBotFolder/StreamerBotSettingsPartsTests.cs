using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Credits;
using Cuebot.Core.Events;
using Cuebot.Core.Storage;
using Cuebot.Core.SystemTools;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

/// <summary>Names of connections in imported steps, watchers, credits, emotes, files of steps, and the lists of what is left to do.</summary>
public sealed class StreamerBotSettingsPartsTests : IDisposable
{
    private const string WatcherId = "e0000000-0000-0000-0000-000000000001", TailId = "e0000000-0000-0000-0000-000000000002",
        ClientId = "e0000000-0000-0000-0000-000000000003", ServerId = "e0000000-0000-0000-0000-000000000004",
        FirstObs = "e0000000-0000-0000-0000-000000000005", SecondObs = "e0000000-0000-0000-0000-000000000006", VoiceId = "e0000000-0000-0000-0000-000000000007";

    private readonly SbFolder _folder = new();
    private readonly AppPaths _paths = new(Directory.CreateTempSubdirectory("cuebot-settingsparts-").FullName);
    private readonly TransferTestEnv _env;
    private readonly EventBus _bus;

    public StreamerBotSettingsPartsTests()
    {
        _env = new TransferTestEnv(_paths);
        _bus = new EventBus(_env.Log);
    }

    public void Dispose()
    {
        _env.Dispose();
        _folder.Dispose();
        Directory.Delete(_paths.Root, recursive: true);
    }

    private void Action(string triggers, string steps) => _folder.Basics().File("actions.json", $$"""
        {"version":24,"actions":[{"id":"{{SbFolder.ActionId}}","enabled":true,"name":"Hello","triggers":[{{triggers}}],"subActions":[{{steps}}]}]}
        """);

    private StreamerBotFolderImport Import(params IStreamerBotPart[] parts) => new(_env.Service, () => parts, _env.Log) { Backup = () => null };

    private async Task<(StreamerBotFolderPlan Plan, StreamerBotFolderResult Result)> RunAsync(bool replace, params IStreamerBotPart[] parts)
    {
        var import = Import(parts);
        var plan = import.Open(_folder.Root);
        plan.Replace = replace;
        return (plan, await import.ApplyAsync(plan));
    }

    [Fact]
    public async Task Steps_and_triggers_name_what_the_folder_knows_by_id()
    {
        Action($$"""
            {"type":805,"enabled":true,"clientId":"{{ClientId}}"},{"type":2003,"enabled":true,"serverId":"{{ServerId}}"},{"type":501,"enabled":true,"watcherId":"{{WatcherId}}"},
            {"type":511,"enabled":true,"fileTailId":"{{TailId}}"},{"type":302,"enabled":true,"commandId":"{{VoiceId}}"},{"type":703,"enabled":true,"processName":"game.exe"},
            {"type":14001,"enabled":true,"obsId":"{{SecondObs}}"},{"type":14002,"enabled":true,"obsId":"{{FirstObs}}"}
            """, $$"""
            {"type":38,"index":0,"sceneName":"Main","sourceName":"Web","url":"https://example.invalid","connectionId":"{{SecondObs}}"},
            {"type":1030,"index":1,"fileTailId":"{{TailId}}","state":0},
            {"type":99901,"index":2,"subActions":[{"type":38,"index":0,"sceneName":"Main","sourceName":"Web","url":"https://example.invalid","connectionId":"{{SecondObs}}"}]}
            """);
        _folder.File("obs.json", $$"""{"connections":[{"id":"{{FirstObs}}","name":"Main PC","default":true},{"id":"{{SecondObs}}","name":"Second PC"}]}""")
            .File("settings.json", $$"""
            {"websockets":{"connections":[{"id":"{{ClientId}}","name":"Scores"}],"servers":[{"id":"{{ServerId}}","name":"Game"}]},"speechToText":{"commands":[{"id":"{{VoiceId}}","name":"Countdown"}]},
             "fileWatcherSettings":{"watchers":[{"id":"{{WatcherId}}","folderPath":"C:\\x\\Drops"}]},"fileTails":{"fileTails":[{"id":"{{TailId}}","name":"Log"}]} }
            """);
        var (plan, _) = await RunAsync(false);

        var action = Assert.Single(_env.Profile.Profile.Actions);
        Assert.Equal(["Scores", "Game", "Drops", "Log", "Countdown", "game.exe", "Second PC", ""], action.Triggers.Select(t => Assert.Single(t.Settings).Value));
        Assert.All(TransferReferences.Walk(action.SubActions).Where(s => s.Type.StartsWith("obs.", StringComparison.Ordinal)), s => Assert.Equal("Second PC", s.Parameters["connection"]));
        Assert.Equal("Log", action.SubActions[1].Parameters["watcher"]);
        Assert.DoesNotContain(plan.Items!.Report.Warnings, w => w.Contains("e0000000", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Watchers_come_over_switched_off_once_and_can_be_put_back(bool replace)
    {
        Action("""{"type":703,"enabled":true,"processName":"game.exe"},{"type":704,"enabled":true,"processName":"Game.exe"}""", "");
        _folder.File("settings.json", $$"""
            {"fileWatcherSettings":{"watchers":[{"id":"{{WatcherId}}","enabled":true,"asJson":true,"addChangedData":true,"folderPath":"Drops","filter":"*.txt","includeSubdirectories":true},{"id":"e0000000-0000-0000-0000-000000000009"}]},
             "fileTails":{"fileTails":[{"id":"{{TailId}}","name":"Log","enabled":true,"filePath":"game.log"}]} }
            """);
        using var file = new JsonFile<WatcherSettings>(_paths.File("watchers.json"), _env.Log);
        await using var watchers = new WatcherService(file, _bus, _env.Log);
        await watchers.StartAsync();
        watchers.Save(new FileTailDefinition { Name = "log", FilePath = _paths.File("mine.log") });
        file.SaveNow();
        var before = File.ReadAllText(file.FilePath);
        var part = new StreamerBotWatchersPart(watchers);

        var plan = part.Plan(_folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        Assert.Equal(2, plan.Notes.Count);
        Assert.StartsWith("1 watcher has", plan.Notes[0]);
        var done = await plan.Write(SbFolder.Write(replace));
        var drops = Assert.Single(watchers.FileWatchers);
        Assert.Equal((Guid.Parse(WatcherId), "Drops", Path.Combine(_folder.Root, "Drops"), "*.txt", true, false), (drops.Id, drops.Name, drops.Folder, drops.Filter, drops.IncludeSubfolders, drops.Enabled));
        Assert.Equal(("game.exe", false), (Assert.Single(watchers.ProcessWatchers).Name, watchers.ProcessWatchers[0].Enabled));
        var tail = Assert.Single(watchers.FileTails);
        Assert.Equal((replace ? Path.Combine(_folder.Root, "game.log") : _paths.File("mine.log"), !replace), (tail.FilePath, tail.Enabled));
        Assert.Equal(replace, watchers.GetStatus(tail.Id).State == WatcherState.Stopped);

        var after = File.ReadAllText(file.FilePath);
        await part.Plan(_folder.Open())!.Write(SbFolder.Write(replace));
        Assert.Equal(after, File.ReadAllText(file.FilePath));

        await done.Undo();
        Assert.Equal(before, File.ReadAllText(file.FilePath));
        Assert.NotEqual(WatcherState.Stopped, watchers.GetStatus(tail.Id).State);
    }

    [Theory]
    [InlineData(null, false, 6)]
    [InlineData(3, false, 3)]
    [InlineData(3, true, 6)]
    public async Task Credits_and_emotes_come_over(int? mine, bool replace, int expected)
    {
        _folder.Basics().File("settings.json", """{"credits":{"autoReset":6,"topEvents":["x"]},"twitch":{"emoteHandlerSevenTv":true,"emoteHandlerBetterTtv":false}}""");
        using var credits = new CreditsCollector(_paths, _bus, _env.Log);
        if (mine is { } hours) credits.UpdateSettings(s => s.AutoResetHours = hours);
        using var emotes = new JsonFile<EmoteSettings>(_paths.File("emotes.json"), _env.Log);
        emotes.Value.SevenTv = false;
        var source = _folder.Open();

        var plan = new StreamerBotCreditsPart(credits).Plan(source)!;
        Assert.Equal(mine is null ? 0 : 1, plan.Clashes);
        Assert.Single(plan.Notes);
        var done = await plan.Write(SbFolder.Write(replace));
        Assert.Equal(expected, credits.Settings.AutoResetHours);
        await done.Undo();
        Assert.Equal(mine ?? 12, credits.Settings.AutoResetHours);

        var emotePlan = new StreamerBotEmotesPart(emotes).Plan(source)!;
        Assert.Equal(1, emotePlan.Clashes);
        await emotePlan.Write(SbFolder.Write(replace));
        Assert.Equal((replace, true), (emotes.Value.SevenTv, emotes.Value.Bttv));
        if (replace) Assert.Null(new StreamerBotEmotesPart(emotes).Plan(source));
    }

    private static string Sound(string file) => $$"""{"type":1,"index":0,"soundFile":"{{file.Replace(@"\", @"\\", StringComparison.Ordinal)}}","volume":1}""";

    private void Put(string path)
    {
        var file = Path.Combine(_folder.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, path);
    }

    [Fact]
    public async Task Sounds_in_the_folder_are_copied_and_the_steps_use_the_copies()
    {
        Put("sounds/hi.mp3");
        Put("data/secret.mp3");
        var elsewhere = _paths.File("else.mp3");
        Action("", string.Join(",", Sound("sounds/hi.mp3"), Sound(Path.Combine(_folder.Root, "sounds", "hi.mp3")), Sound("data/secret.mp3"), Sound("sounds/gone.mp3"), Sound(elsewhere),
            """{"type":3,"index":5,"file":"notes.txt","text":"x"}"""));
        var (_, result) = await RunAsync(false, new StreamerBotFilesPart(_env.Profile, _paths));

        var copy = Path.Combine(_paths.Root, StreamerBotFilesPart.MediaFolder, "sounds", "hi.mp3");
        Assert.Equal([copy, copy, "data/secret.mp3", "sounds/gone.mp3", elsewhere], Assert.Single(_env.Profile.Profile.Actions).SubActions.Take(5).Select(s => s.Parameters["file"]));
        Assert.True(File.Exists(copy) && File.Exists(Path.Combine(_folder.Root, "sounds", "hi.mp3")));
        Assert.Contains("1 file copied for 2 steps", Assert.Single(result.Lines));
        Assert.StartsWith("3 imported steps use", Assert.Single(result.ToDo));
    }

    [Theory]   // the folder was moved, or copied from another computer
    [InlineData(@"Q:\Tools\Streamer.bot-x64-1.0.7\sounds\hi.mp3", true)]
    [InlineData("/home/someone/streamer.bot/sounds/hi.mp3", true)]
    [InlineData(@"Q:\Music\sounds\hi.mp3", false)]
    [InlineData(@"Q:\Streamer.bot\..\sounds\hi.mp3", false)]
    [InlineData(@"Q:\Streamer.bot\sounds\gone.mp3", false)]
    public void An_old_full_path_is_found_in_the_folder(string path, bool found)
    {
        Put("sounds/hi.mp3");
        var file = StreamerBotFiles.Resolve(_folder.Root, path);
        Assert.Equal(found, file == Path.Combine(_folder.Root, "sounds", "hi.mp3"));
        Assert.Equal(found, file is not null && File.Exists(file));
    }

    [Fact]
    public async Task When_a_later_part_fails_the_copies_are_gone_again()
    {
        Put("sounds/hi.mp3");
        Action("", Sound("sounds/hi.mp3"));
        var import = Import(new StreamerBotFilesPart(_env.Profile, _paths), new Failing());
        await Assert.ThrowsAsync<ImportFailedException>(() => import.ApplyAsync(import.Open(_folder.Root)));
        Assert.False(Directory.Exists(Path.Combine(_paths.Root, StreamerBotFilesPart.MediaFolder)));
        Assert.Empty(_env.Profile.Profile.Actions);
    }

    [Fact]
    public async Task A_zip_only_counts_the_steps_that_need_the_folder()
    {
        Action("", string.Join(",", Sound("sounds/hi.mp3"), Sound(@"C:\Tools\Streamer.bot\sounds\a.mp3"), Sound(@"C:\Music\a.mp3")));
        var import = Import(new StreamerBotFilesPart(_env.Profile, _paths));
        var result = await import.ApplyAsync(import.Open(_folder.Zip("")));
        Assert.Empty(result.Lines);
        Assert.StartsWith("2 imported steps use", Assert.Single(result.ToDo));
    }

    [Fact]
    public async Task Leftovers_and_sign_ins_are_listed_without_any_value()
    {
        const string secret = "made-up-secret-4";
        Action("""{"type":101,"enabled":true},{"type":7001,"enabled":true}""", "");
        _folder.File("settings.json", $$"""
            {"twitch":{"autoConnect":true},"youTube":{"autoConnect":true,"botAutoConnect":true},"kick":{"autoConnect":false},"donorDrives":{"settings":[{"token":"{{secret}}"}]},"tipeeeStream":{"autoConnect":true},
             "streamDeckSettings":{"autoStart":true},"speakerbot":{"autoConnect":true},"compilerSettings":{"commonReferences":["{{secret}}"]},"audioUseSystemDefault":false,"defaultAudioDevice":"{{secret}}","volume":0.5}
            """).File("hotkeys.json", """{"hotKeys":[{},{}]}""");
        var accounts = new ImportAccount[] { new("Twitch", () => true), new("YouTube", () => false) };
        var (plan, result) = await RunAsync(false, new StreamerBotLeftoversPart(), new StreamerBotSignInsPart(_env.Profile, () => accounts));

        Assert.DoesNotContain(result.ToDo, t => t.Contains("Sign in to Twitch", StringComparison.Ordinal));
        foreach (var wanted in new[] { "Sign in to YouTube", "YouTube bot", "TipeeeStream", "DonorDrive", "Set up Ko-fi", "Stream Deck", "1 extra library", "default device" })
            Assert.Contains(result.ToDo, t => t.Contains(wanted, StringComparison.Ordinal));
        Assert.DoesNotContain(result.ToDo, t => t.Contains("Kick", StringComparison.Ordinal));
        Assert.Contains(plan.Parts.SelectMany(p => p.Notes), n => n.Contains("Speaker.bot", StringComparison.Ordinal));
        Assert.Contains(plan.Parts.SelectMany(p => p.Notes), n => n.StartsWith("2 hotkeys", StringComparison.Ordinal));
        Assert.DoesNotContain(secret, string.Join("\n", [.. result.ToDo, .. result.Lines, .. plan.Parts.SelectMany(p => p.Notes), .. _env.Log.Recent().Select(e => e.Message)]));
    }

    private sealed class Failing : IStreamerBotPart
    {
        public string Id => "failing";
        public int Order => 99;
        public StreamerBotPartPlan Plan(StreamerBotSource source) => new() { Title = "x", Text = "x", Write = _ => throw new IOException("disk full") };
    }
}
