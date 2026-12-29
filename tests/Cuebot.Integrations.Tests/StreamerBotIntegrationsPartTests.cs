using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.Integrations.Tests;

public sealed class StreamerBotIntegrationsPartTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vtube_studio_and_the_HypeRate_id_come_over_off_once_and_can_be_put_back(bool replace)
    {
        using var folder = new SbFolder().Basics().File("settings.json", """
            {"vTubeStudioSettings":{"autoConnect":true,"address":"127.0.0.1","port":8002},"hypeRate":{"hypeRateId":"9Z9Z","autoConnect":true},
             "voiceModSettings":{"autoConnect":true},"pulsoid":{"autoConnect":false},"streamLoots":{"autoConnect":true},"crowdcontrol":{"autoConnect":false}}
            """);
        using var log = new AppLog();
        var dir = Directory.CreateTempSubdirectory("cuebot-intpart-").FullName;
        using var file = new JsonFile<IntegrationsSettings>(Path.Combine(dir, "integrations.json"), log);
        (file.Value.HypeRate.SessionId, file.Value.HypeRate.AutoConnect) = ("1A1A", true);
        file.SaveNow();
        var before = File.ReadAllText(file.FilePath);

        var plan = new StreamerBotIntegrationsPart(file).Plan(folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        var done = await plan.Write(SbFolder.Write(replace));
        Assert.Equal(("localhost", 8002, false), (file.Value.VTubeStudio.Host, file.Value.VTubeStudio.Port, file.Value.VTubeStudio.AutoConnect));
        Assert.Equal(replace ? ("9Z9Z", false) : ("1A1A", true), (file.Value.HypeRate.SessionId, file.Value.HypeRate.AutoConnect));
        Assert.Equal(replace ? 4 : 3, done.ToDo!.Count);   // VTube Studio, Voicemod, StreamLoots (and HypeRate)
        Assert.DoesNotContain("9Z9Z", SbFolder.Says(plan, done));

        var after = File.ReadAllText(file.FilePath);
        await new StreamerBotIntegrationsPart(file).Plan(folder.Open())!.Write(SbFolder.Write(replace));
        Assert.Equal(after, File.ReadAllText(file.FilePath));
        await done.Undo();
        Assert.Equal(before, File.ReadAllText(file.FilePath));
        file.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
