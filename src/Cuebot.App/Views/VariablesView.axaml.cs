using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cuebot.App.ViewModels;

namespace Cuebot.App.Views;

public partial class VariablesView : UserControl
{
    public VariablesView() => InitializeComponent();

    private async void OnChooseTextFile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not VariablesViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        // Only the place is chosen here: nothing is opened or written until Set.
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Text file for the value", DefaultExtension = "txt", ShowOverwritePrompt = false,
            SuggestedFileName = vm.EditName.Trim().Length > 0 ? vm.EditName.Trim() + ".txt" : "counter.txt",
        });
        if (file?.TryGetLocalPath() is { } path) vm.EditTextFile = path;
    }

    private void OnDeleteRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: VariableRow row } && DataContext is VariablesViewModel vm) vm.DeleteCommand.Execute(row);
    }
}
