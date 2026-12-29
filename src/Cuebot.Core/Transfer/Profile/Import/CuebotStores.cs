using System.Text.Json.Serialization;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

internal interface IOrderedImportStore
{
    IEnumerable<Guid> OrderedIds { get; }
}

/// <summary>Queues, actions and timer groups all live in actions.json: this holds what they share.</summary>
internal abstract class ProfileStore<T>(ProfileService profile) : IImportStore, IOrderedImportStore where T : class
{
    protected ProfileService Profile { get; } = profile;

    public IEnumerable<Guid> OrderedIds => Items(Profile.Snapshot).Select(IdOf);
    public abstract string Kind { get; }
    public abstract string Title { get; }
    protected abstract IReadOnlyList<T> Items(ProfileSnapshot snapshot);
    protected abstract List<T> Items(BotProfile profile);
    protected abstract Guid IdOf(T item);
    protected abstract string NameOf(T item);
    protected abstract string Print(T item);
    protected virtual void AfterWrite(BotProfile profile) { }

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) => Read(Items(Profile.Snapshot), keys.ToHashSet(StringComparer.Ordinal));

    private Dictionary<string, string> Read(IEnumerable<T> items, HashSet<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in items)
            if (IdOf(item).ToString("D") is var key && keys.Contains(key)) found.TryAdd(key, ImportJson.Write(item));
        return found;
    }

    public string Print(string json) => Print(ImportJson.Read<T>(json));
    public string Name(string key, string json) => NameOf(ImportJson.Read<T>(json));
    public virtual bool SamePrint(string imported, string now) => string.Equals(imported, now, StringComparison.Ordinal);
    public virtual string Restore(string now, string before) => before;
    public virtual string Update(string now, string imported, bool mayBeOn) => imported;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        // Read before anything changes: a damaged text must not stop half-way.
        var items = writes.Where(w => w.After is not null).ToDictionary(w => w.Key, w => ImportJson.Read<T>(w.After!), StringComparer.Ordinal);
        var keys = writes.Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        return Profile.EditAsync(p =>
        {
            var list = Items(p);
            ImportJson.ThrowIfStale(writes, Read(list, keys));
            list.RemoveAll(i => IdOf(i).ToString("D") is var key && keys.Contains(key) && !items.ContainsKey(key));
            for (var i = 0; i < list.Count; i++)
                if (items.Remove(IdOf(list[i]).ToString("D"), out var item)) list[i] = item;
            foreach (var write in writes.OrderBy(w => w.Position))
                if (items.TryGetValue(write.Key, out var item)) list.Insert(Math.Min(write.Position ?? list.Count, list.Count), item);
            AfterWrite(p);
        });
    }

    public Exception? TrySave() => Profile.TrySave();
}

internal sealed class QueueStore(ProfileService profile) : ProfileStore<QueueDefinition>(profile)
{
    public const string Id = "queue";
    public override string Kind => Id;
    public override string Title => "queues";
    protected override IReadOnlyList<QueueDefinition> Items(ProfileSnapshot snapshot) => snapshot.Queues;
    protected override List<QueueDefinition> Items(BotProfile profile) => profile.Queues;
    protected override Guid IdOf(QueueDefinition item) => item.Id;
    protected override string NameOf(QueueDefinition item) => item.Name;
    protected override string Print(QueueDefinition item) => ImportJson.Hash(ImportJson.Write(item));
}

/// <summary>
/// Actions. Their print names the actions and the queue they use by id: renaming one of those does not make the others look
/// edited. "hash|id|id", with "?" for a name that leads nowhere.
/// </summary>
internal sealed class ActionStore(ProfileService profile) : ProfileStore<ActionDefinition>(profile)
{
    public const string Id = "action";
    private const string Nobody = "?";
    private NameMap? _names;

    private sealed record NameMap(ProfileSnapshot Snapshot, Dictionary<string, string> Actions, Dictionary<string, string> Queues, HashSet<string> Ids);

    public override string Kind => Id;
    public override string Title => "actions";
    protected override IReadOnlyList<ActionDefinition> Items(ProfileSnapshot snapshot) => snapshot.Actions;
    protected override List<ActionDefinition> Items(BotProfile profile) => profile.Actions;
    protected override Guid IdOf(ActionDefinition item) => item.Id;
    protected override string NameOf(ActionDefinition item) => item.Name;

    protected override string Print(ActionDefinition item)
    {
        var copy = Storage.Json.Clone(item);
        var uses = new List<string>();
        TransferReferences.Rewrite(copy, (kind, value) =>
        {
            if (kind is not (TransferKind.Action or TransferKind.Queue)) return null;
            uses.Add(Resolve(kind, value));
            return "";
        });
        foreach (var trigger in copy.Triggers) (trigger.Id, trigger.Layout) = (Guid.Empty, null);
        var hash = ImportJson.Hash(ImportJson.Write(new object?[]
        {
            copy.Name, copy.Group, copy.Concurrent, copy.AlwaysRun, copy.ExcludeFromHistory, copy.SourceText, copy.Triggers, ActionDefinitionHash.Of(copy),
        }));
        return string.Join('|', uses.Prepend(hash));
    }

    /// <summary>A step whose target the streamer deleted still says what the import said.</summary>
    public override bool SamePrint(string imported, string now)
    {
        if (string.Equals(imported, now, StringComparison.Ordinal)) return true;
        string[] a = imported.Split('|'), b = now.Split('|');
        if (a.Length != b.Length || a[0] != b[0]) return false;
        var ids = Names().Ids;
        return a.Zip(b).Skip(1).All(p => p.First == p.Second || p.Second == Nobody && !ids.Contains(p.First));
    }

    public override string Restore(string now, string before) => Lock(before);

    internal static string Lock(string json)
    {
        var action = ImportJson.Read<ActionDefinition>(json);
        action.Enabled = false;
        action.Review = new ActionReview { FromProfile = true };
        return ImportJson.Write(action);
    }

    private string Resolve(TransferKind kind, string value)
    {
        var names = Names();
        return (kind == TransferKind.Queue ? names.Queues : names.Actions).TryGetValue(value, out var id) ? id
            : Guid.TryParse(value, out var own) ? own.ToString("D") : Nobody;
    }

    private NameMap Names()
    {
        var snapshot = Profile.Snapshot;
        if (_names is { } known && known.Snapshot == snapshot) return known;
        var (actions, queues) = (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        foreach (var action in snapshot.Actions) actions.TryAdd(action.Name.Trim(), action.Id.ToString("D"));
        foreach (var queue in snapshot.Queues) queues.TryAdd(queue.Name.Trim(), queue.Id.ToString("D"));
        var ids = snapshot.Actions.Select(a => a.Id).Concat(snapshot.Queues.Select(q => q.Id)).Select(i => i.ToString("D")).ToHashSet(StringComparer.Ordinal);
        return _names = new NameMap(snapshot, actions, queues, ids);
    }
}

internal sealed class TimerGroupStore(ProfileService profile) : ProfileStore<TimerGroupDefinition>(profile)
{
    public const string Id = "timerGroup";
    public override string Kind => Id;
    public override string Title => "timer groups";
    protected override IReadOnlyList<TimerGroupDefinition> Items(ProfileSnapshot snapshot) => snapshot.TimerGroups;
    protected override List<TimerGroupDefinition> Items(BotProfile profile) => profile.TimerGroups ??= [];
    protected override Guid IdOf(TimerGroupDefinition item) => item.Id;
    protected override string NameOf(TimerGroupDefinition item) => item.Name;

    protected override string Print(TimerGroupDefinition item)
    {
        var copy = Storage.Json.Clone(item);
        copy.Enabled = true;
        foreach (var member in copy.Members) member.Enabled = true;
        return ImportJson.Hash(ImportJson.Write(copy));
    }

    public override string Restore(string now, string before)
    {
        var group = ImportJson.Read<TimerGroupDefinition>(before);
        var current = ImportJson.Read<TimerGroupDefinition>(now);
        group.Enabled &= current.Enabled;
        KeepOff(group, current);
        return ImportJson.Write(group);
    }

    public override string Update(string now, string imported, bool mayBeOn)
    {
        var group = ImportJson.Read<TimerGroupDefinition>(imported);
        var current = ImportJson.Read<TimerGroupDefinition>(now);
        group.Enabled = mayBeOn && current.Enabled;
        KeepOff(group, current);
        return ImportJson.Write(group);
    }

    private static void KeepOff(TimerGroupDefinition group, TimerGroupDefinition current)
    {
        var off = current.Members.Where(m => !m.Enabled).Select(m => m.Id).ToHashSet();
        foreach (var member in group.Members) member.Enabled &= !off.Contains(member.Id);
    }
}

internal sealed class ChatCommandStore(CommandStore commands) : IImportStore, IOrderedImportStore
{
    public IEnumerable<Guid> OrderedIds => commands.Snapshot.Select(c => c.Id);
    public const string Id = "command";
    public string Kind => Id;
    public string Title => "commands";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) => Read(commands.Snapshot, keys.ToHashSet(StringComparer.Ordinal));

    private static Dictionary<string, string> Read(IEnumerable<CommandDefinition> items, HashSet<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var command in items)
            if (command.Id.ToString("D") is var key && keys.Contains(key)) found.TryAdd(key, ImportJson.Write(command));
        return found;
    }

    public string Print(string json)
    {
        var command = ImportJson.Read<CommandDefinition>(json);
        command.Enabled = true;
        return ImportJson.Hash(ImportJson.Write(command));
    }

    public string Restore(string now, string before)
    {
        var command = ImportJson.Read<CommandDefinition>(before);
        command.Enabled &= ImportJson.Read<CommandDefinition>(now).Enabled;
        return ImportJson.Write(command);
    }

    public string Update(string now, string imported, bool mayBeOn)
    {
        var command = ImportJson.Read<CommandDefinition>(imported);
        // Only a command without words is imported switched on: its rules have to work even while its action stays off.
        command.Enabled = (mayBeOn || command.Enabled) && ImportJson.Read<CommandDefinition>(now).Enabled;
        return ImportJson.Write(command);
    }

    public string Name(string key, string json) => ImportJson.Read<CommandDefinition>(json).Name;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var keys = writes.Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        commands.Change(writes.ToDictionary(w => Guid.Parse(w.Key), w => w.After is null ? null : ImportJson.Read<CommandDefinition>(w.After)),
            now => ImportJson.ThrowIfStale(writes, Read(now, keys)),
            writes.Where(w => w.Position.HasValue).ToDictionary(w => Guid.Parse(w.Key), w => w.Position!.Value));
        return Task.CompletedTask;
    }

    public Exception? TrySave() => commands.TrySave();
}

/// <summary>A global variable as import data.</summary>
internal sealed record ImportedGlobal(object? Value, bool Persisted)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ResetOnStart { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TextFile { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Decimals { get; init; }

    [JsonIgnore]
    public CounterOptions Options => new(ResetOnStart, TextFile, Decimals);
}

/// <summary>Global variables, by name.</summary>
internal sealed class GlobalStore(GlobalVariables globals) : IImportStore
{
    public const string Id = "global";
    public string Kind => Id;
    public string Title => "global variables";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            if (!globals.TryGetValue(key, out var value)) continue;
            var counter = globals.GetCounterOptions(key);
            found[key] = ImportJson.Write(new ImportedGlobal(value, globals.IsPersisted(key))
            {
                ResetOnStart = counter.ResetOnStart, TextFile = counter.TextFile, Decimals = counter.Decimals,
            });
        }
        return found;
    }

    public string Print(string json) => ImportJson.Hash(json);
    public string Name(string key, string json) => key;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var values = writes.Select(w => (w.Key, Saved: w.After is null ? null : ImportJson.Read<ImportedGlobal>(w.After))).ToArray();
        ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
        foreach (var (name, saved) in values)
        {
            // Before the value: a file that is no longer allowed must not get the new number.
            globals.PutCounterOptions(name, saved?.Options ?? new CounterOptions());
            if (saved is null) globals.Remove(name, quiet: true);
            else globals.SetValue(name, VariableValues.Normalize(saved.Value), saved.Persisted, quiet: true);
        }
        return Task.CompletedTask;
    }

    public Exception? TrySave() => globals.TrySaveCounters() ?? globals.TrySave();
}
