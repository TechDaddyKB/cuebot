using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Speech;
using Cuebot.Core;
using Cuebot.Speech;

namespace Cuebot.UiTests.Speech;

/// <summary>The VoxCPM2 card with the real composition root: what it offers before and after installing, without binding errors.</summary>
public sealed class VoxCpm2PanelTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-voxcpm2-").FullName;
    private AppHost? _host;

    /// <summary>What an installation and two voices leave on disk; the programs in it are empty files.</summary>
    internal static void PretendInstalled(string dataDir)
    {
        var folder = Path.Combine(dataDir, VoxCpm2Runtime.FolderName);
        var program = Path.Combine(folder, "r-12345678", OperatingSystem.IsWindows() ? "env/Scripts/python.exe" : "env/bin/python");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        var revision = VoxCpm2Pins.Current.ModelRevision;
        Directory.CreateDirectory(Path.Combine(folder, "model-" + revision[..8]));
        File.WriteAllText(Path.Combine(folder, "installed.json"), JsonSerializer.Serialize(new
        {
            runtime = VoxCpm2Pins.RuntimesForThisComputer().FirstOrDefault() ?? "linux-x64-cuda", stamp = "12345678", modelRevision = revision,
            devices = new[] { new { id = "cuda:0", name = "NVIDIA GeForce RTX 4090" }, new { id = "cpu", name = "Processor" } },
        }));
        foreach (var (id, name, recordings) in new[] { ("my-voice", "My voice", new[] { "neutral", "hype" }), ("my-old-wizard", "Old wizard", ["neutral"]) })
        {
            var voice = Directory.CreateDirectory(Path.Combine(dataDir, VoxCpm2Voices.FolderName, id)).FullName;
            File.WriteAllText(Path.Combine(voice, "voice.json"), JsonSerializer.Serialize(new { name, style = "neutral" }));
            foreach (var recording in recordings) File.WriteAllBytes(Path.Combine(voice, recording + ".wav"), [0]);
        }
    }

    private (Window Window, EngineCardViewModel Card) Open()
    {
        TestApp.BindingErrors.Clear();
        _host = AppHost.Create(new AppPaths(_dataDir));
        var vm = new SpeechViewModel(_host.Get<SpeechService>(), new FakeInput());
        var window = SpeechWindow.Show(vm, height: 3200);
        vm.SelectedTab = 1; // Engines
        UiPump.Pump();
        window.OpenCards();
        return (window, vm.Engines.Cards.Single(c => c.Id == VoxCpm2Engine.EngineId));
    }

    private static bool Shows(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == text && b.IsEffectivelyVisible);

    [AvaloniaFact]
    public void Offers_only_the_installation_before_it_is_installed()
    {
        var (window, card) = Open();
        var panel = card.VoxCpm2!;
        Assert.False(card.IsAvailable);
        Assert.False(card.IsCloud);
        Assert.Equal(VoxCpm2Pins.RuntimesForThisComputer().Count > 0, Shows(window, "Install"));
        Assert.All(panel.Choices, c => Assert.Matches(@"\d[.,]\d GB$", c.Display));
        Assert.False(Shows(window, "From this description"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_dataDir, VoxCpm2Runtime.FolderName))); // looking downloads nothing
        UiPump.Save(window, "speech-voxcpm2-not-installed");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Shows_the_voices_and_where_it_runs_once_installed()
    {
        PretendInstalled(_dataDir);
        var (window, card) = Open();
        var panel = card.VoxCpm2!;
        for (var i = 0; i < 200 && !card.HasVoices; i++)
        {
            await Task.Delay(10);
            UiPump.Pump();
        }
        Assert.True(card.IsAvailable);
        Assert.True(panel.HasUpdate); // the pretend one is not what this Cuebot would install
        Assert.True(Shows(window, "Update VoxCPM2"));
        Assert.False(Shows(window, "Install"));
        Assert.Equal(["My voice", "Old wizard"], panel.Voices.Select(v => v.Name));
        Assert.Equal(["2 recordings (neutral, hype)", "1 recording"], panel.Voices.Select(v => v.Detail));
        Assert.Equal(["auto", "cuda:0", "cpu"], panel.Devices.Select(d => d.Value));
        Assert.Equal("auto", panel.Device!.Value);

        // The test row has the styles; its first entry is the voice's own.
        Assert.True(card.HasStyles);
        Assert.Equal(["", .. VoxCpm2Styles.All], card.SelectedVoice!.StyleChoices.Select(s => s.Value));
        Assert.Equal("", card.SelectedStyle!.Value);
        Assert.Contains(window.GetVisualDescendants().OfType<ComboBox>(), c => (c.SelectedItem as Choice)?.Label == "Its own style" && c.IsEffectivelyVisible);

        // Nothing is copied before the user says they may.
        await panel.ImportAsync([Path.Combine(_dataDir, "x.wav")]);
        Assert.Contains("permission", panel.Error);

        panel.Voices[1].DefaultStyle = "whisper";
        UiPump.Pump();
        Assert.Equal("whisper", panel.Voices[1].DefaultStyle);
        panel.Error = "";
        UiPump.Pump();
        UiPump.Save(window, "speech-voxcpm2");
        panel.Voices[1].DeleteCommand.Execute(null);
        UiPump.Pump();
        Assert.Equal("My voice", Assert.Single(panel.Voices).Name);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); }
        catch (IOException) { }
    }
}
