using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Transfer;

namespace Cuebot.App.Views.Transfer;

public partial class MoveReportView : UserControl
{
    private static readonly FilePickerFileType BackupType = new("Backup of another bot") { Patterns = ["*.miubackup", "*.miu3"] };
    private static readonly FilePickerFileType WebPage = new("Web page") { Patterns = ["*.html"], MimeTypes = ["text/html"] };
    private static readonly FilePickerFileType PlainText = new("Text") { Patterns = ["*.txt"], MimeTypes = ["text/plain"] };

    public MoveReportView()
    {
        InitializeComponent();
        ReportRows.AddHandler(KeyDownEvent, OnRowKey, RoutingStrategies.Tunnel);   // the list itself takes Enter to select
    }

    private MoveReportViewModel? Vm => DataContext as MoveReportViewModel;

    private async void OnChooseFile(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose a backup", AllowMultiple = false, FileTypeFilter = [BackupType, FilePickerFileTypes.All] });
        await CheckAsync(vm, files.Count > 0 ? files[0] : null);
    }

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder of the other bot", AllowMultiple = false });
        await CheckAsync(vm, folders.Count > 0 ? folders[0] : null);
    }

    private static async Task CheckAsync(MoveReportViewModel vm, IStorageItem? picked)
    {
        if (picked is null) return;
        if (picked.TryGetLocalPath() is { } path) await vm.CheckAsync(path);
        else vm.Status = "Copy the file to this computer first, then choose it again.";
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save report", SuggestedFileName = "Cuebot move report.html", FileTypeChoices = [WebPage, PlainText], DefaultExtension = "html",
        });
        if (file is null || vm.FileContent(html: !file.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) is not { } content) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            await writer.WriteAsync(content);
            vm.Status = $"Saved {file.Name}. It has the names of your commands in it, so keep it to yourself.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.Status = "Could not save the report: " + ex.Message;
        }
    }

    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        // The big numbers are buttons of their own.
        if (e.Source is not Control control || control.FindAncestorOfType<Button>(includeSelf: true) is not null) return;
        if (control.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is MoveRow row) Vm?.Toggle(row);
    }

    private void OnRowKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || e.Source is not ListBoxItem { DataContext: MoveRow row }) return;
        Vm?.Toggle(row);
        e.Handled = true;
    }
}
