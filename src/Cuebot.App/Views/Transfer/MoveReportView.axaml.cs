using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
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
        BusyPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && BusyPanel.IsVisible) CancelRead.FocusWhenShown(); };
        StartPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && StartPanel.IsVisible) ChooseFile.FocusWhenShown(); };
        ResultPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && ResultPanel.IsVisible) SearchBox.FocusWhenShown(); };
        AnonymousPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) (AnonymousPanel.IsVisible ? AnonymousText : (Control)ShowAnonymous).FocusWhenShown();
        };
        ReportRows.AddHandler(KeyDownEvent, OnRowKey, RoutingStrategies.Tunnel);   // the list itself takes Enter to select
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        // Something may have been approved or connected meanwhile.
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => _ = Vm?.RefreshAsync());
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (Vm is not { CanDrop: true } || e.DataTransfer.TryGetFiles() is not { Length: > 0 }) e.DragEffects = DragDropEffects.None;
        else e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm is not { } vm || e.DataTransfer.TryGetFiles() is not { Length: > 0 } files) return;
        e.Handled = true;
        await vm.DropAsync([.. files.Select(f => f.TryGetLocalPath())]);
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
        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save report", SuggestedFileName = "Cuebot move report.html", FileTypeChoices = [WebPage, PlainText], DefaultExtension = "html",
            });
            if (file is null) return;
            await vm.SaveAsync(file.Name, file.OpenWriteAsync);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            vm.Status = "Could not open the save window. Try again.";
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
