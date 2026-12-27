using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.Core.Transfer;

namespace Cuebot.App.Views.Transfer;

public partial class ImportExportView : UserControl
{
    private static readonly FilePickerFileType CuebotType = new("Cuebot bundle") { Patterns = ["*" + TransferCodec.FileExtension] };
    private static readonly FilePickerFileType TextType = new("Import string") { Patterns = ["*.txt", "*.sb"], MimeTypes = ["text/plain"] };

    public ImportExportView() => InitializeComponent();

    private ImportExportViewModel? Vm => DataContext as ImportExportViewModel;

    private async void OnOpenFile(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open import", AllowMultiple = false, FileTypeFilter = [CuebotType, TextType, FilePickerFileTypes.All],
        });
        if (files.Count == 0) return;
        if (vm.OtherBot is { } otherBot && files[0].Name.EndsWith(".miubackup", StringComparison.OrdinalIgnoreCase) && files[0].TryGetLocalPath() is { } backup)
        {
            vm.SelectedTab = ImportExportViewModel.OtherBotTab;
            await otherBot.CheckAsync(backup);
            return;
        }
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            if (stream.CanSeek && stream.Length > TransferCodec.MaxInputChars)
            {
                vm.ImportStatus = "Cannot import: the file is too large.";
                return;
            }
            using var reader = new StreamReader(stream);
            vm.LoadText(await reader.ReadToEndAsync(), files[0].Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.ImportStatus = "Could not read the file: " + ex.Message;
        }
    }

    private async void OnChooseDependency(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || (sender as Control)?.DataContext is not DependencyViewModel row || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var title = "Use instead of " + row.Key.Value;
        var picked = row.IsFolder
            ? (await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title })).FirstOrDefault()?.TryGetLocalPath()
            : (await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title })).FirstOrDefault()?.TryGetLocalPath();
        if (picked is not null && !row.Map(picked)) vm.ImportStatus = "That path cannot be used: part of it, like %name% or ~name~, would be read as a variable.";
    }

    private async void OnSaveFile(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        if (vm.ExportFileContent() is not { } content) return;
        var name = string.IsNullOrWhiteSpace(vm.ExportName) ? "export" : string.Concat(vm.ExportName.Split(Path.GetInvalidFileNameChars()));
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save export", SuggestedFileName = name + TransferCodec.FileExtension, FileTypeChoices = [CuebotType],
            DefaultExtension = TransferCodec.FileExtension,
        });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(content);
            vm.ReportSaved(file.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.ExportStatus = "Save failed: " + ex.Message;
        }
    }
}
