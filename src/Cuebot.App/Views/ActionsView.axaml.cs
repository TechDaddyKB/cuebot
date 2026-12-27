using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Cuebot.App.Controls;
using Cuebot.App.Graph;
using Cuebot.App.ViewModels.Actions;

namespace Cuebot.App.Views;

/// <summary>
/// Actions page. Editor shortcuts (outside text fields, where the field's own clipboard and undo apply):
/// Ctrl+C copy (the action when the action list has focus, else the selected trigger/sub-action), Ctrl+V paste,
/// Ctrl+D duplicate, Ctrl+Z undo, Ctrl+Y / Ctrl+Shift+Z redo, Delete removes the selected trigger/sub-action (in the
/// action list: the action, on a second press), Ctrl+O turns the selection on/off, Ctrl+Up/Down move a sub-action, Ctrl+Home/End move it to the top/bottom, Ctrl+R
/// renames the selected group.
/// F5 (test trigger) is a window shortcut. The list is <see cref="Cuebot.App.Shell.AppShortcuts.Actions"/>.
/// </summary>
public partial class ActionsView : UserControl
{
    public ActionsView()
    {
        InitializeComponent();
        // The page's view model outlives its views (a new one each time the page is shown).
        DataContextChanged += (_, _) => Bind(ViewModel);
        AttachedToVisualTree += (_, _) => Bind(ViewModel);
        DetachedFromVisualTree += (_, _) => Bind(null);
        ActionList.SelectionChanged += (_, _) =>
        {
            if (!_showingSelection) ViewModel?.SetSelectedActions(ActionList.SelectedItems?.OfType<ActionItemViewModel>() ?? []);
        };
        // Right-click selects what is under the pointer first, so the context menu acts on it.
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => FitPanes();
        EditorTabs.SelectionChanged += (_, e) => { if (e.Source == EditorTabs) FitPanes(); };
        Graph.MenuTargetChanged += UpdateGraphMenu;
        Graph.EditRequested += FocusGraphDetails;
    }

    /// <summary>Below this page width (about 1280 px of window) the trigger pane becomes a tab of the main pane.</summary>
    internal const double NarrowWidth = 1000;

    /// <summary>Below this page height the flowchart and the settings under it have to share very little.</summary>
    internal const double ShortHeight = 640;

    internal bool TriggersFolded { get; private set; }

    /// <summary>
    /// The flowchart draws the triggers itself, so it gets the trigger column's room; the settings of the selected box
    /// go beside it, or below it when the page is narrow.
    /// </summary>
    private void FitPanes()
    {
        var narrow = Bounds.Width < NarrowWidth;
        FoldTriggerPane(narrow);
        ReviewScroll.MaxHeight = Bounds.Height < ShortHeight ? 132 : 200;
        ShowTriggerColumn(!narrow && !FlowchartTab.IsSelected);
        DockPanel.SetDock(GraphDetails, narrow ? Dock.Bottom : Dock.Right);
        GraphDetails.Width = narrow ? double.NaN : 330;
        GraphDetails.MaxHeight = narrow ? Math.Max(135, Bounds.Height * (Bounds.Height < ShortHeight ? 0.28 : 0.4)) : double.PositiveInfinity;
        GraphDetails.Classes.Set("short", narrow && Bounds.Height < ShortHeight);
        // One row of buttons, so the boxes keep the room.
        GraphArrange.IsVisible = GraphSnap.IsVisible = GraphHelp.IsVisible = !narrow;
        GraphMore.IsVisible = narrow;
        GraphDetails.Margin = narrow ? new Thickness(0, 8, 0, 0) : new Thickness(8, 0, 0, 0);
    }

    private void ShowTriggerColumn(bool show)
    {
        TriggerPane.IsVisible = show;
        Panes.ColumnDefinitions[2].Width = new GridLength(show ? 280 : 0);
        Panes.ColumnDefinitions[3].Width = new GridLength(show ? 12 : 0);
    }

    private void FoldTriggerPane(bool fold)
    {
        if (fold == TriggersFolded) return;
        TriggersFolded = fold;
        TriggersTab.IsVisible = fold;
        if (!fold && TriggersTab.IsSelected) EditorTabs.SelectedIndex = 0;
    }

    private ActionsViewModel? ViewModel => DataContext as ActionsViewModel;

    private bool _showingSelection;

    /// <summary>Modifier keys of the last left press, for the row's Click (which does not carry them).</summary>
    private KeyModifiers _pressModifiers;

    /// <summary>Puts a selection the page made (bulk duplicate, undo, restore) on the list's rows.</summary>
    private void ShowActionSelection(IReadOnlyList<ActionItemViewModel> items)
    {
        if (ActionList.SelectedItems is not { } selected) return;
        _showingSelection = true;
        try
        {
            // Add first: emptying the list on the way would read as "no action selected".
            foreach (var item in items.Where(i => !selected.Contains(i))) selected.Add(item);
            foreach (var row in selected.OfType<ActionItemViewModel>().Where(r => !items.Contains(r)).ToArray()) selected.Remove(row);
        }
        finally { _showingSelection = false; }
    }

    /// <summary>Brings a step another page linked to into view (the rows may not exist before the page is shown).</summary>
    private void ShowStep(SubActionItemViewModel step)
    {
        if (TriggersTab.IsSelected) EditorTabs.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => ListEditor.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.DataContext == step)?.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
    }

    private ActionsViewModel? _bound;

    private void Bind(ActionsViewModel? vm)
    {
        if (vm == _bound) return;
        if (_bound is { } old)
        {
            old.Picker.PropertyChanged -= OnPickerChanged;
            old.ActionSelectionRequested -= ShowActionSelection;
            old.StepShown -= ShowStep;
            old.ActionCreated -= FocusName;
            // The next view may have put its own there already.
            if (ReferenceEquals(old.WriteSystemClipboard?.Target, this)) old.WriteSystemClipboard = null;
            if (ReferenceEquals(old.ReadSystemClipboard?.Target, this)) old.ReadSystemClipboard = null;
        }
        _bound = vm;
        if (vm is null) return;
        vm.Picker.PropertyChanged += OnPickerChanged;
        vm.ActionSelectionRequested += ShowActionSelection;
        vm.StepShown += ShowStep;
        vm.ActionCreated += FocusName;
        vm.WriteSystemClipboard = WriteClipboardAsync;
        vm.ReadSystemClipboard = ReadClipboardAsync;
    }

    private void OnPickerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TypePickerViewModel.IsOpen) && sender is TypePickerViewModel { IsOpen: true })
            Avalonia.Threading.Dispatcher.UIThread.Post(() => PickerSearch.Focus());   // posted: it may not be shown yet
    }

    private async Task WriteClipboardAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }

    private async Task<string?> ReadClipboardAsync() =>
        TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this).Properties;
        if (point.IsLeftButtonPressed) _pressModifiers = e.KeyModifiers;
        if (!point.IsRightButtonPressed || e.Source is not Visual source || ViewModel is not { } vm) return;
        if (source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: ActionItemViewModel action })
        {
            // Right-clicking inside a multi-selection keeps it, so the menu acts on all of it.
            if (!vm.SelectedActions.Contains(action)) vm.SelectedAction = action;
            return;
        }
        for (Visual? v = source; v is not null && v != ListEditor; v = v.GetVisualParent())
        {
            if (v is Button { DataContext: EditorItemViewModel item })
            {
                if (item is not SubActionItemViewModel step || vm.SelectedAction?.SelectedSteps.Contains(step) != true)
                    vm.SelectCommand.Execute(item);
                return;
            }
        }
    }

    /// <summary>
    /// The flowchart menu fits what was right-clicked: a box gets copy/paste/duplicate/delete, a wire "Disconnect",
    /// the empty background "Add step here…" and paste.
    /// </summary>
    private void UpdateGraphMenu()
    {
        var target = Graph.MenuTarget;
        GraphAddStepHere.IsVisible = target == FlowGraphMenuTarget.Canvas;
        GraphDisconnect.IsVisible = target == FlowGraphMenuTarget.Link;
        GraphCopy.IsVisible = GraphDuplicate.IsVisible = GraphDelete.IsVisible = target == FlowGraphMenuTarget.Node;
        GraphPaste.IsVisible = GraphCopyAction.IsVisible = target != FlowGraphMenuTarget.Link;
    }

    /// <summary>A new action: the first thing to do is to name it.</summary>
    private void FocusName() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        ActionName.Focus();
        ActionName.SelectAll();
    });

    private void OnGraphFit(object? sender, RoutedEventArgs e) => Graph.ShowAll();

    private void OnGraphDetailsClose(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedAction is { } action) action.Selected = null;
        Graph.Focus();
    }

    /// <summary>Enter on a box: the cursor goes to its first setting.</summary>
    private void FocusGraphDetails()
    {
        UpdateLayout();
        GraphDetails.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(c => c is TextBox or ComboBox or ToggleSwitch or NumericUpDown && c.IsEffectivelyVisible && c.IsEffectivelyEnabled)?.Focus(NavigationMethod.Tab);
    }

    private void OnGraphAddStepHere(object? sender, RoutedEventArgs e) => Graph.AddStepHere();

    private void OnGraphDisconnect(object? sender, RoutedEventArgs e)
    {
        if (Graph.DisconnectLink() is not { } group || ViewModel is not { } vm) return;
        var count = group.Branches.Sum(b => b.Steps.Items.Count);
        vm.EditStatus = count == 1
            ? $"Disconnected 1 step: it is in the switched-off group '{group.GroupName}' and does not run."
            : $"Disconnected {count} steps: they are in the switched-off group '{group.GroupName}' and do not run.";
    }

    /// <summary>Browse beside a setting that names a file or folder on this computer.</summary>
    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: TextParameterViewModel setting } || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        IStorageItem? chosen = setting.BrowsesFolder == true
            ? (await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = setting.Label })).FirstOrDefault()
            : (await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = setting.Label })).FirstOrDefault();
        if (setting.OverlayAssets is not null && chosen is IStorageFile file) await setting.AddOverlayFileAsync(file);
        else if (chosen?.TryGetLocalPath() is { } path) setting.Value = path;
    }

    /// <summary>Copy and Paste in the More menu close it, as menu items do.</summary>
    private void OnMoreItemClick(object? sender, RoutedEventArgs e) => MoreButton.Flyout?.Hide();

    private void OnItemClick(object? sender, RoutedEventArgs e)
    {
        var modifiers = _pressModifiers;
        _pressModifiers = KeyModifiers.None;   // a later Space or Enter on the row is a plain click
        if (sender is not Control { DataContext: EditorItemViewModel item } || ViewModel is not { } vm) return;
        if (item is SubActionItemViewModel step && vm.SelectedAction is { } action)
        {
            if (modifiers.HasFlag(KeyModifiers.Shift))
            {
                action.SelectStepRange(step);
                return;
            }
            if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            {
                action.ToggleStepSelection(step);
                return;
            }
        }
        vm.SelectCommand.Execute(item);
    }

    /// <summary>True when the key goes to a text field (its own copy/paste/undo apply).</summary>
    private static bool IsTextInput(object? source) =>
        source is Visual v && (v.FindAncestorOfType<TextBox>(includeSelf: true) is not null
                               || v.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is not null
                               || v.FindAncestorOfType<CodeEditor>(includeSelf: true) is not null);

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || ViewModel is not { } vm || vm.Picker.IsOpen || vm.Test.IsOpen || IsTextInput(e.Source)) return;
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var inActionList = ActionList.IsKeyboardFocusWithin;
        switch (e.Key)
        {
            case Key.C when command:
                e.Handled = true;
                await vm.CopySelectionAsync(wholeAction: inActionList);
                break;
            case Key.V when command:
                e.Handled = true;
                await vm.PasteCommand.ExecuteAsync(null);
                break;
            case Key.D when command:
                e.Handled = true;
                if (inActionList) vm.DuplicateActionCommand.Execute(null);
                else vm.DuplicateItemCommand.Execute(null);
                break;
            case Key.Z when command && shift:
            case Key.Y when command:
                e.Handled = true;
                if (vm.RedoCommand.CanExecute(null)) vm.RedoCommand.Execute(null);
                break;
            case Key.Z when command:
                e.Handled = true;
                if (vm.UndoCommand.CanExecute(null)) vm.UndoCommand.Execute(null);
                else if (vm.SelectedAction is null && vm.RestoreDeletedCommand.CanExecute(null)) vm.RestoreDeletedCommand.Execute(null);
                break;
            case Key.Delete when !inActionList && (ListEditor.IsKeyboardFocusWithin || TriggerPane.IsKeyboardFocusWithin):
                e.Handled = true;
                vm.DeleteItemCommand.Execute(null);
                break;
        }
    }

    /// <summary>
    /// Shortcuts the lists would otherwise handle first (tunnel): Ctrl+Up/Down move the selected sub-action, Ctrl+O
    /// turns the selection on/off, Delete in the action list deletes the action (asks for a second press).
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        _pressModifiers = KeyModifiers.None;   // Space or Enter on a row is a plain click, whatever was last clicked
        // Esc closes the open dialog (test trigger or type picker), even from its text fields.
        if (e.Key == Key.Escape && ViewModel is { } open && (open.Test.IsOpen || open.Picker.IsOpen))
        {
            (open.Test.IsOpen ? open.Test.CancelCommand : open.Picker.CancelCommand).Execute(null);
            e.Handled = true;
            return;
        }
        if (ViewModel is not { } vm || vm.Picker.IsOpen || vm.Test.IsOpen || IsTextInput(e.Source)) return;
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var inActionList = ActionList.IsKeyboardFocusWithin;
        switch (e.Key)
        {
            case Key.Up or Key.Down when command && !inActionList && vm.SelectedAction?.Selected is SubActionItemViewModel:
                e.Handled = true;
                (e.Key == Key.Up ? vm.MoveUpCommand : vm.MoveDownCommand).Execute(null);
                break;
            case Key.Home or Key.End when command && !inActionList && vm.SelectedAction?.Selected is SubActionItemViewModel:
                e.Handled = true;
                (e.Key == Key.Home ? vm.MoveToTopCommand : vm.MoveToBottomCommand).Execute(null);
                break;
            case Key.R when command && !inActionList && vm.SelectedAction?.Selected is SubActionItemViewModel { IsGroup: true }:
                e.Handled = true;
                RenameSelectedGroup();
                break;
            case Key.O when command:
                e.Handled = true;
                vm.ToggleEnabled(wholeAction: inActionList);
                break;
            case Key.A when command && !inActionList && ListEditor.IsKeyboardFocusWithin && vm.SelectedAction is { } all:
                e.Handled = true;
                all.SelectAllSteps();
                break;
            case Key.G when command && !inActionList && !vm.IsBulkSelection && vm.SelectedAction?.Selected is SubActionItemViewModel:
                e.Handled = true;
                vm.GroupStepsCommand.Execute(null);
                break;
            case Key.Escape when vm.SelectedAction is { HasStepBlock: true } block:
                e.Handled = true;
                block.CollapseStepSelection();
                break;
            case Key.Delete when inActionList && e.KeyModifiers == KeyModifiers.None:
                e.Handled = true;
                vm.DeleteActionWithConfirm();
                break;
        }
    }

    /// <summary>Ctrl+R: puts the cursor in the selected group's name field (Streamer.bot's "Rename Group").</summary>
    private void RenameSelectedGroup()
    {
        var field = this.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(t => t.DataContext is TextParameterViewModel { Descriptor.Key: "name" } && t.IsEffectivelyVisible);
        if (field is null) return;
        field.Focus();
        field.SelectAll();
    }

    private void OnPickerDoubleTapped(object? sender, TappedEventArgs e) => ViewModel?.Picker.ConfirmCommand.Execute(null);

    private void OnPickerKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel?.Picker is not { } picker) return;
        switch (e.Key)
        {
            case Key.Enter:
                picker.ConfirmCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                picker.CancelCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Down or Key.Up when picker.Options.Count > 0:
                var index = picker.Selected is null ? -1 : picker.Options.IndexOf(picker.Selected);
                index = Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, picker.Options.Count - 1);
                picker.Selected = picker.Options[index];
                e.Handled = true;
                break;
        }
    }
}
