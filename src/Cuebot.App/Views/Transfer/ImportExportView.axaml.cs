using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.Core.Transfer;

namespace Cuebot.App.Views.Transfer;

public partial class ImportExportView : UserControl
{
    private static readonly FilePickerFileType CuebotType = new("Cuebot bundle") { Patterns = ["*" + TransferCodec.FileExtension] };
    private static readonly FilePickerFileType TextType = new("Import string") { Patterns = ["*.txt", "*.sb"], MimeTypes = ["text/plain"] };

    private static readonly FilePickerFileType ZipType = new("Zip") { Patterns = ["*.zip"], MimeTypes = ["application/zip"] };

    public ImportExportView()
    {
        InitializeComponent();
        // The keyboard stays on the page while it changes: to Cancel, then to what comes next.
        var worked = false;   // opening the page hides the panel too, and must not move the keyboard
        WorkPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || !(worked || WorkPanel.IsVisible)) return;
            worked = WorkPanel.IsVisible;
            if (worked) FolderWork.CancelWork.FocusWhenShown();
            else Dispatcher.UIThread.Post(() => (Vm is { HasPlan: true } ? ImportSelected : Vm is { HasResult: true } ? CloseReview : ChooseFolder).FocusWhenShown());
        };
        // The question takes the place of the button and is taller, so its answers could be below what is visible.
        EnableProblemPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && EnableProblemPanel.IsVisible) Dispatcher.UIThread.Post(() => EnableProblemPanel.BringIntoView(), DispatcherPriority.Loaded);
        };
        ImportPane.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        ImportPane.AddHandler(DragDrop.DropEvent, OnDrop);
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            Vm?.ShowWaiting();
            _ = Vm?.Folder?.LookAsync();
        });
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles() is not { Length: > 0 }) return;
        e.DragEffects = Vm is { IsWorking: false, Folder: not null } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm is not { IsWorking: false, Folder: { } folder } || e.DataTransfer.TryGetFiles() is not { Length: > 0 } files) return;
        e.Handled = true;
        await folder.DropAsync([.. files.Select(f => f.TryGetLocalPath())]);
    }

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (Vm?.Folder is not { } folder || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the Streamer.bot folder", AllowMultiple = false });
        if (picked.Count > 0) await folder.ChooseAsync(picked[0].TryGetLocalPath());
    }

    private async void OnChooseZip(object? sender, RoutedEventArgs e)
    {
        if (Vm?.Folder is not { } folder || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose a Streamer.bot backup", AllowMultiple = false, FileTypeFilter = [ZipType, FilePickerFileTypes.All] });
        if (picked.Count > 0) await folder.ChooseAsync(picked[0].TryGetLocalPath());
    }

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
        if (vm.Folder is { } folder && files[0].Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await folder.ChooseAsync(files[0].TryGetLocalPath());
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
