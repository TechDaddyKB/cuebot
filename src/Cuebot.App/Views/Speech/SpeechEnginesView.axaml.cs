using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cuebot.App.ViewModels.Speech;

namespace Cuebot.App.Views.Speech;

public partial class SpeechEnginesView : UserControl
{
    private static readonly FilePickerFileType VoiceFiles = new("Voices and voice packages")
    {
        Patterns = ["*.onnx", "*.onnx.json", "*.json", "*.tar.bz2", "*.tbz2", "*.tar.gz", "*.tgz", "*.bz2", "*.gz"],
    };

    private static readonly FilePickerFileType Recordings = new("Sound files") { Patterns = ["*.wav", "*.flac", "*.mp3", "*.ogg"] };

    private static readonly FilePickerFileType AdapterFiles = new("Adapter files") { Patterns = ["lora_config.json", "lora_weights.safetensors"] };

    public SpeechEnginesView() => InitializeComponent();

    /// <summary>Picks voice files for the voice library panel to import (a picker needs the window, so it lives here).</summary>
    private async void OnImportVoices(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: VoiceLibraryPanelViewModel panel }) await panel.ImportAsync(await PickAsync("Import voices", VoiceFiles));
    }

    private async void OnPickRecording(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: VoxCpm2PanelViewModel panel }) await panel.ImportAsync(await PickAsync("Pick a recording", Recordings));
    }

    private async void OnPickAdapter(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: VoxCpm2VoiceRow row }) await row.AttachAdapterAsync(await PickAsync("Pick the adapter's two files", AdapterFiles));
    }

    private async Task<IReadOnlyList<string>> PickAsync(string title, FilePickerFileType type)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return [];
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = true, FileTypeFilter = [type, FilePickerFileTypes.All] });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        foreach (var file in files) file.Dispose();
        return paths;
    }
}
