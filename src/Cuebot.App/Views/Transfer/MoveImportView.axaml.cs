using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cuebot.App.ViewModels.Transfer;

namespace Cuebot.App.Views.Transfer;

public partial class MoveImportView : UserControl
{
    public MoveImportView()
    {
        InitializeComponent();
        // Shown for the first time, or again after a question or some work: from the top, where it says what happened.
        OpenPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && OpenPanel.IsVisible) ShowTop(); };
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && IsVisible) ShowTop(); };
    }

    private void ShowTop()
    {
        ImportScroll.ScrollToHome();
        BackButton.FocusWhenShown();
    }

    private async void OnChooseCounterFolder(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MoveImportViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder for counter files", AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) vm.ChooseCounterFolder(path);
    }
}
