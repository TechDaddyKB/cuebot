using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.StreamApps.Tests;

public sealed class StreamerBotStreamAppsPartTests
{
    private const string Token = "made-up-token-3";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Addresses_come_over_off_once_and_can_be_put_back(bool replace)
    {
        using var folder = new SbFolder().Basics().File("settings.json", $$"""
            {"polyPopServerSettings":{"autoStart":true,"address":"127.0.0.1","port":9652,"endpoint":"/"},
             "throwingSystemSettings":{"autoConnect":true,"autoReconnect":false,"address":"10.0.0.4","port":42070},"lumiaStream":{"socketToken":"{{Token}}","autoConnect":true} }
            """).File("meld_studio.json", """{"connections":[{"name":"Meld","host":"10.0.0.3","autoConnect":true}]}""");
        using var log = new AppLog();
        var dir = Directory.CreateTempSubdirectory("cuebot-appspart-").FullName;
        using var file = new JsonFile<StreamAppsSettings>(Path.Combine(dir, "streamapps.json"), log);
        (file.Value.Tits.Host, file.Value.Tits.AutoConnect) = ("10.0.0.1", true);
        file.SaveNow();
        var before = File.ReadAllText(file.FilePath);

        var plan = new StreamerBotStreamAppsPart(file).Plan(folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        var done = await plan.Write(SbFolder.Write(replace));
        var s = file.Value;
        Assert.Equal(("Meld", "10.0.0.3", 13376, false), (s.Meld.Name, s.Meld.Host, s.Meld.Port, s.Meld.AutoConnect));
        Assert.Equal((PolyPopMode.Server, 9652, false), (s.PolyPop.Mode, s.PolyPop.Port, s.PolyPop.AutoStart));
        Assert.Equal(replace ? ("10.0.0.4", 42070, false, false) : ("10.0.0.1", 42069, true, true), (s.Tits.Host, s.Tits.Port, s.Tits.AutoConnect, s.Tits.AutoReconnect));
        Assert.Equal("", s.Lumia.Token);
        Assert.Contains(done.ToDo!, t => t.Contains("Lumia Stream", StringComparison.Ordinal));
        Assert.DoesNotContain(Token, SbFolder.Says(plan, done) + File.ReadAllText(file.FilePath));

        var after = File.ReadAllText(file.FilePath);
        await new StreamerBotStreamAppsPart(file).Plan(folder.Open())!.Write(SbFolder.Write(replace));
        Assert.Equal(after, File.ReadAllText(file.FilePath));
        await done.Undo();
        Assert.Equal(before, File.ReadAllText(file.FilePath));
        file.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
