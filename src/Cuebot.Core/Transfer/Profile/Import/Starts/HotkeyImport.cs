using Cuebot.Core.Actions;
using Cuebot.Core.Desktop.Hotkeys;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer.Profile.Import;

internal static class HotkeyImport
{
    internal static string? Key(SourceFields fields) => fields.Choice("VirtualKey") is { Name: not null, Number: var number }
        ? HotkeyKeys.Names.FirstOrDefault(k => HotkeyKeys.WindowsVirtualKey(k) == number) : null;

    public static void Attach(SourceHotKey source, ActionDefinition action, ProfileImportBuilder builder)
    {
        var item = builder.Item(source.Id);
        var fields = source.Fields;
        if (fields.Choice("Trigger")?.Number is not (0 or 1))
        {
            item.Skip("Cuebot can start an action on a key press, but cannot wait for the key to be released.");
            return;
        }
        if (Key(fields) is not { } key || fields.Integer("Modifiers") is not (>= 0 and <= 15 and var mask))
        {
            item.Skip("Cuebot does not recognise this key combination.");
            return;
        }
        var modifiers = (mask & 1) != 0 ? HotkeyModifiers.Alt : HotkeyModifiers.None;
        if ((mask & 2) != 0) modifiers |= HotkeyModifiers.Ctrl;
        if ((mask & 4) != 0) modifiers |= HotkeyModifiers.Shift;
        if ((mask & 8) != 0) modifiers |= HotkeyModifiers.Meta;
        var id = builder.IdOf(source.Id, "hotkey");
        var gesture = new HotkeyGesture(modifiers, key).ToString();
        item.Put(HotkeyImportStore.Id, "hotkey", new HotkeyDefinition { Id = id, Name = action.Name, Enabled = false, Gesture = gesture });
        item.Note($"Check {gesture} on the Hotkeys page and switch it on there.");
        action.Triggers.Add(new TriggerDefinition
        {
            Id = builder.IdOf(source.Id, "press"), Type = HotkeyEvents.Pressed, Settings = { ["hotkey"] = id.ToString("D") },
            Imported = new ImportedStart { Rules = CommandStarts.Rules(action) },
        });
    }
}

internal sealed class HotkeyImportStore(HotkeyService hotkeys, JsonFile<HotkeySettings> file) : IImportStore
{
    internal const string Id = "hotkey";
    public string Kind => Id;
    public string Title => "hotkeys";
    public string Name(string key, string json) => ImportJson.Read<HotkeyDefinition>(json).Name;
    public string Print(string json) => ImportJson.Hash(Switched(json, true));

    // Switching it on is what the import asks for. That is no edit, and neither a newer import nor an undo switches it on.
    public string Update(string now, string imported, bool mayBeOn) => Switched(imported, ImportJson.Read<HotkeyDefinition>(now).Enabled);
    public string Restore(string now, string before) => Switched(before, ImportJson.Read<HotkeyDefinition>(before).Enabled && ImportJson.Read<HotkeyDefinition>(now).Enabled);

    private static string Switched(string json, bool on)
    {
        var hotkey = ImportJson.Read<HotkeyDefinition>(json);
        hotkey.Enabled = on;
        return ImportJson.Write(hotkey);
    }

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var wanted = keys.ToHashSet();
        return hotkeys.Hotkeys.Where(h => wanted.Contains(h.Id.ToString("D"))).ToDictionary(h => h.Id.ToString("D"), ImportJson.Write);
    }

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes) => hotkeys.ChangeImported(items =>
    {
        var changed = writes.Select(w => (Id: Guid.Parse(w.Key), Value: w.After is null ? null : ImportJson.Read<HotkeyDefinition>(w.After))).ToArray();
        var ids = changed.Select(c => c.Id).ToHashSet();
        ImportJson.ThrowIfStale(writes, items.Where(h => ids.Contains(h.Id)).ToDictionary(h => h.Id.ToString("D"), ImportJson.Write));
        items.RemoveAll(h => ids.Contains(h.Id));
        items.AddRange(changed.Select(c => c.Value).OfType<HotkeyDefinition>());
    });

    public Exception? TrySave() => file.TrySave();
}
