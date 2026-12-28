using System.Runtime.InteropServices;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// Remembers which saved details were looked at while items were turned into Cuebot items. What nobody looked at was not
/// brought over, whatever a list says about it. Belongs to one plan, on one thread.
/// </summary>
internal sealed class SourceReads
{
    [ThreadStatic] private static SourceReads? _following;

    private readonly Dictionary<SourceFields, UInt128> _seen = new(ReferenceEqualityComparer.Instance);
    // Settings have more than 128 fields. They belong to just one profile per plan.
    private readonly Dictionary<int, HashSet<SourceId>> _settings = [];
    private SourceId _owner;

    /// <summary>The group that received each timer's schedule and choice of platform.</summary>
    public Dictionary<SourceId, SourceId> TimerSchedules { get; } = [];
    private readonly HashSet<SourceFields> _covered = new(ReferenceEqualityComparer.Instance);

    /// <summary>From here to the end of the scope, a detail that is read counts as used.</summary>
    public Scope Follow(SourceId owner)
    {
        var before = _following;
        var scope = new Scope(before);
        _following = this;
        _owner = owner;
        return scope;
    }

    /// <summary>Reads until the end of the scope only decide something else and do not count.</summary>
    public static Scope Pause()
    {
        var before = _following;
        _following = null;
        return new(before);
    }

    public static void Mark(SourceFields fields, int at)
    {
        if (_following is not { } reads) return;
        if (fields.Record == "SettingsV3Model")
        {
            if (!reads._settings.TryGetValue(at, out var owners)) reads._settings.Add(at, owners = []);
            owners.Add(reads._owner);
            return;
        }
        CollectionsMarshal.GetValueRefOrAddDefault(reads._seen, fields, out _) |= Bit(at);
    }

    public static void Mark(SourceFields fields, string name)
    {
        if (fields.IndexOf(name) is >= 0 and var at) Mark(fields, at);
    }

    /// <summary>Details that only say in another way what was used already, such as the number of something that has a name.</summary>
    public static void Same(SourceFields fields, params ReadOnlySpan<string> names)
    {
        foreach (var name in names) Mark(fields, name);
    }

    /// <summary>A detail that was read to make a decision, and yet does not come over. Without names it is all of them.</summary>
    public static void Forget(SourceFields fields, params ReadOnlySpan<string> names)
    {
        if (_following is not { } reads || !reads._seen.TryGetValue(fields, out var seen)) return;
        if (names.Length == 0) seen = 0;
        foreach (var name in names)
            if (fields.IndexOf(name) is >= 0 and var at) seen &= ~Bit(at);
        reads._seen[fields] = seen;
    }

    /// <summary>One note stands for everything in it.</summary>
    public static void Cover(SourceFields fields) => _following?._covered.Add(fields);

    public bool Covers(SourceFields fields) => _covered.Contains(fields);

    /// <summary>Something was read from it, or a note stands for it.</summary>
    public bool Reached(SourceFields fields) => fields.Count == 0 || _seen.ContainsKey(fields) || _covered.Contains(fields);

    public bool Saw(SourceFields fields, int at) => _seen.TryGetValue(fields, out var seen) && (seen & Bit(at)) != 0;

    public bool UsedSetting(SourceFields settings, string name, IReadOnlySet<SourceId> planned) =>
        _settings.TryGetValue(settings.IndexOf(name), out var owners) && owners.Any(planned.Contains);

    // Only the settings have more than 128 fields.
    private static UInt128 Bit(int at) => at < 128 ? UInt128.One << at : 0;

    public readonly struct Scope : IDisposable
    {
        private readonly SourceReads? _before;

        private readonly SourceId _owner;

        internal Scope(SourceReads? before) => (_before, _owner) = (before, before?._owner ?? default);

        public void Dispose()
        {
            _following = _before;
            if (_before is not null) _before._owner = _owner;
        }
    }
}
