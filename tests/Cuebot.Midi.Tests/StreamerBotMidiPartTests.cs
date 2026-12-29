using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Tests.Transfer.StreamerBotFolder;

namespace Cuebot.Midi.Tests;

public sealed class StreamerBotMidiPartTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Devices_come_over_closed_once_and_can_be_put_back(bool replace)
    {
        using var folder = new SbFolder().Basics().File("midi.json", """
            {"inDevices":[{"id":"c0000000-0000-0000-0000-000000000001","name":"Pads","interface":"","productId":27,"deviceName":"nanoPAD2","autoOpen":true,"retryInterval":9}],
             "outDevices":[{"name":"Lights","interface":"","productId":27,"deviceName":"APC"},{"name":"lights","interface":"","productId":27,"deviceName":"Other"},{"note":1}]}
            """);
        using var log = new AppLog();
        var dir = Directory.CreateTempSubdirectory("cuebot-midipart-").FullName;
        using var file = new JsonFile<MidiSettings>(Path.Combine(dir, "midi.json"), log);
        await using var midi = new MidiService(file, new EventBus(log), log, new FakeMidiBackend(), new ManualTime());
        await midi.StartAsync();
        midi.AddDevice(Backends.MidiDirection.Output, new MidiDeviceConfig { Name = "Lights", Device = "Mine", AutoOpen = false });
        file.SaveNow();
        var before = File.ReadAllText(file.FilePath);

        var plan = new StreamerBotMidiPart(midi, file).Plan(folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        Assert.StartsWith("2 MIDI devices have", Assert.Single(plan.Notes));
        var done = await plan.Write(SbFolder.Write(replace));
        var pads = Assert.Single(midi.Inputs);
        Assert.Equal(("Pads", "nanoPAD2", false, 9, false), (pads.Name, pads.Device, pads.Config.AutoOpen, pads.Config.RetryIntervalSeconds, pads.IsOpen));
        Assert.Equal(replace ? "APC" : "Mine", Assert.Single(midi.Outputs).Device);

        var after = File.ReadAllText(file.FilePath);
        await new StreamerBotMidiPart(midi, file).Plan(folder.Open())!.Write(SbFolder.Write(replace));
        Assert.Equal(after, File.ReadAllText(file.FilePath));

        await done.Undo();
        Assert.Equal(before, File.ReadAllText(file.FilePath));
        Assert.Empty(midi.Inputs);
        file.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
