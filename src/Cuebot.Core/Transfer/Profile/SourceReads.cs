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
    private readonly HashSet<SourceFields> _covered = new(ReferenceEqualityComparer.Instance);

    /// <summary>From here to the end of the scope, a detail that is read counts as used.</summary>
    public Scope Follow()
    {
        var before = _following;
        _following = this;
        return new(before);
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

    /// <summary>A detail that was read to make a decision, and yet does not come over.</summary>
    public static void Forget(SourceFields fields, params ReadOnlySpan<string> names)
    {
        if (_following is not { } reads || !reads._seen.TryGetValue(fields, out var seen)) return;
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

    // No record type has that many fields but the settings, which are judged one by one.
    private static UInt128 Bit(int at) => at < 128 ? UInt128.One << at : 0;

    public readonly struct Scope : IDisposable
    {
        private readonly SourceReads? _before;

        internal Scope(SourceReads? before) => _before = before;

        public void Dispose() => _following = _before;
    }
}
