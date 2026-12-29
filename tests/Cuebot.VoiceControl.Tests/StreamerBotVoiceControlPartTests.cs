using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Tests.Transfer.StreamerBotFolder;
using Cuebot.VoiceControl.Models;
using Cuebot.VoiceControl.Tests.Support;

namespace Cuebot.VoiceControl.Tests;

public sealed class StreamerBotVoiceControlPartTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Commands_come_over_once_without_listening_and_can_be_put_back(bool replace)
    {
        using var folder = new SbFolder().Basics().File("settings.json", """
            {"speechToText":{"autoStart":true,"confidenceThreshold":0.7,"locale":"en-GB","logSpokenText":false,"commands":[
             {"id":"d0000000-0000-0000-0000-000000000001","name":"Countdown","enabled":true,"command":"start the countdown","type":1,"overrideGlobalConfidence":true,"confidenceThreshold":0.8,"stopAfter":true},
             {"name":"Scene","command":"next scene","type":2},{"name":"Empty"}]}}
            """);
        using var log = new AppLog();
        var dir = Directory.CreateTempSubdirectory("cuebot-voicepart-").FullName;
        using var file = new JsonFile<VoiceControlSettings>(Path.Combine(dir, "voicecontrol.json"), log);
        file.Value.Commands.Add(new VoiceCommand { Name = "scene", Phrase = "switch scene" });
        file.SaveNow();
        var before = File.ReadAllText(file.FilePath);
        await using var voice = new VoiceControlService(file, [new FakeEngine()], new FakeMicrophone(), new ModelStore(Path.Combine(dir, "models"), new HttpClient(), log), new EventBus(log), log);

        var plan = new StreamerBotVoiceControlPart(voice, file).Plan(folder.Open())!;
        Assert.Equal(1, plan.Clashes);
        Assert.StartsWith("1 voice command has", Assert.Single(plan.Notes));
        var done = await plan.Write(SbFolder.Write(replace));
        Assert.Single(done.ToDo!);
        Assert.Equal((false, "en-GB", 70), (file.Value.AutoStart, file.Value.Locale, file.Value.ConfidenceThreshold));
        Assert.False(voice.IsListening);
        var countdown = voice.FindCommand("d0000000-0000-0000-0000-000000000001")!;
        Assert.Equal(("Countdown", "start the countdown", CommandLocation.Start, true, true, 80), (countdown.Name, countdown.Phrase, countdown.Location, countdown.StopAfter, countdown.OverrideGlobal, countdown.ConfidenceThreshold));
        Assert.Equal(replace ? ("next scene", CommandLocation.Anywhere) : ("switch scene", CommandLocation.Exact), (file.Value.Commands[0].Phrase, file.Value.Commands[0].Location));

        file.Flush();
        var after = File.ReadAllText(file.FilePath);
        await new StreamerBotVoiceControlPart(voice, file).Plan(folder.Open())!.Write(SbFolder.Write(replace));
        file.Flush();
        Assert.Equal(after, File.ReadAllText(file.FilePath));

        await done.Undo();
        file.Flush();
        Assert.Equal(before, File.ReadAllText(file.FilePath));
        file.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
