using Avalonia.Controls;
using Cuebot.Core;

namespace Cuebot.App.Shell;

/// <summary>
/// The apps and services in the tray menu. None by default; the user can ask for the connected ones, for those they set
/// up that are not connected, or for both. Call on the UI thread.
/// </summary>
internal sealed class TrayConnections(NativeMenu menu, NativeMenuItemBase before, IReadOnlyList<IConnectionStatus> connections, AppSettingsStore store)
{
    private readonly HashSet<IConnectionStatus> _wasConnected = [];
    private readonly List<(IConnectionStatus Status, NativeMenuItem Item)> _shown = [];
    private NativeMenuItemSeparator? _separator;

    /// <summary>Puts the menu in line with the settings and the connections as they are now.</summary>
    public void Update()
    {
        foreach (var c in connections)
            if (c.State == ConnectionState.Connected) _wasConnected.Add(c);
        var wanted = connections.Where(IsWanted).ToList();
        if (!wanted.SequenceEqual(_shown.Select(s => s.Status))) Rebuild(wanted);
        foreach (var (status, item) in _shown) item.Header = Text(status);
    }

    /// <summary>The same connections for the icon's tooltip; empty when none are asked for.</summary>
    public string Summary => string.Join(", ", _shown.Select(s => Text(s.Status)));

    private bool IsWanted(IConnectionStatus c) => c.State == ConnectionState.Connected
        ? store.Settings.General.TrayShowsConnected
        // Connecting and failing count as not connected; the text says which.
        : store.Settings.General.TrayShowsDisconnected && (c.IsSetUp || _wasConnected.Contains(c));

    private static string Text(IConnectionStatus c) => $"{c.Name}: {c.State}";

    private void Rebuild(List<IConnectionStatus> wanted)
    {
        foreach (var (_, item) in _shown) menu.Items.Remove(item);
        _shown.Clear();
        if (_separator is not null) menu.Items.Remove(_separator);
        _separator = null;
        if (wanted.Count == 0) return;
        foreach (var status in wanted)
        {
            var item = new NativeMenuItem(Text(status)) { IsEnabled = false };
            _shown.Add((status, item));
            menu.Items.Insert(menu.Items.IndexOf(before), item);
        }
        menu.Items.Insert(menu.Items.IndexOf(before), _separator = new NativeMenuItemSeparator());
    }
}
