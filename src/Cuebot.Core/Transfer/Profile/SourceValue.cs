using System.Collections;
using System.Globalization;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// A number from one of the other bot's fixed lists, with its name when that is known without doubt.
/// </summary>
public sealed class SourceChoice(long number, string? name, IReadOnlyList<string> meanings)
{
    public long Number => number;

    /// <summary>Null when the number is not in the list, or <see cref="IsUncertain"/>.</summary>
    public string? Name => name;

    /// <summary>The number had another meaning in an older version, and the file does not say which one applies. Ask; do not guess.</summary>
    public bool IsUncertain => meanings.Count > 0;

    /// <summary>The meanings an uncertain number has had, oldest first; empty otherwise.</summary>
    public IReadOnlyList<string> Meanings => meanings;

    public override string ToString() => name ?? number.ToString(CultureInfo.InvariantCulture);
}

public enum SourceValueKind
{
    /// <summary>Saved as empty.</summary>
    None,
    Flag,
    Integer,
    Decimal,
    Text,
    Choice,
    List,
    Map,

    /// <summary>A whole command kept inside another item, like the answer of a game.</summary>
    Command,
    Requirements,

    /// <summary>A login, key or private address that was there and was left out on purpose.</summary>
    Removed,
}

/// <summary>
/// One cleaned value from the source. Immutable. <see cref="ToString"/> gives only its kind, so a value can never slip into
/// a log or an error message.
/// </summary>
public sealed class SourceValue
{
    private readonly object? _object;
    private readonly long _integer;
    private readonly double _decimal;

    private SourceValue(SourceValueKind kind, object? content = null, long integer = 0, double number = 0) =>
        (Kind, _object, _integer, _decimal) = (kind, content, integer, number);

    public static SourceValue None { get; } = new(SourceValueKind.None);
    public static SourceValue Removed { get; } = new(SourceValueKind.Removed);
    private static readonly SourceValue True = new(SourceValueKind.Flag, integer: 1), False = new(SourceValueKind.Flag);

    public static SourceValue Of(bool value) => value ? True : False;
    public static SourceValue Of(long value) => new(SourceValueKind.Integer, integer: value, number: value);
    public static SourceValue Of(double value) => new(SourceValueKind.Decimal, number: value);
    public static SourceValue Of(string value) => new(SourceValueKind.Text, value);
    public static SourceValue Of(SourceChoice value) => new(SourceValueKind.Choice, value, value.Number, value.Number);
    public static SourceValue Of(IReadOnlyList<SourceValue> items) => new(SourceValueKind.List, items);
    public static SourceValue Of(SourceFields fields) => new(SourceValueKind.Map, fields);
    public static SourceValue Of(SourceCommand command) => new(SourceValueKind.Command, command);
    public static SourceValue Of(IReadOnlyList<SourceRequirement> requirements) => new(SourceValueKind.Requirements, requirements);

    public SourceValueKind Kind { get; }
    public string? Text => Kind == SourceValueKind.Text ? (string)_object! : null;
    public bool? Flag => Kind == SourceValueKind.Flag ? _integer != 0 : null;
    public long? Integer => Kind is SourceValueKind.Integer or SourceValueKind.Choice ? _integer : null;

    /// <summary>Any number, whole ones included.</summary>
    public double? Number => Kind is SourceValueKind.Integer or SourceValueKind.Choice or SourceValueKind.Decimal ? _decimal : null;
    public SourceChoice? Choice => _object as SourceChoice;
    public IReadOnlyList<SourceValue> Items => _object as IReadOnlyList<SourceValue> ?? [];
    public SourceFields Fields => _object as SourceFields ?? SourceFields.Empty;
    public SourceCommand? Command => _object as SourceCommand;
    public IReadOnlyList<SourceRequirement> Requirements => _object as IReadOnlyList<SourceRequirement> ?? [];

    public override string ToString() => Kind.ToString();
}

/// <summary>
/// Cleaned fields of one item under their original names, in stored order. A field that is missing was not in the file.
/// The getters return null (or the default given) for a field that is missing, empty or of another kind.
/// </summary>
public sealed class SourceFields : IReadOnlyCollection<KeyValuePair<string, SourceValue>>
{
    private readonly KeyValuePair<string, SourceValue>[] _items;
    private readonly Dictionary<string, int>? _index;

    internal SourceFields(List<KeyValuePair<string, SourceValue>> items, string? kind = null)
    {
        _items = [.. items];
        Kind = kind;
        if (_items.Length <= 12) return;
        _index = new Dictionary<string, int>(_items.Length, StringComparer.Ordinal);
        for (var i = 0; i < _items.Length; i++) _index[_items[i].Key] = i;
    }

    public static SourceFields Empty { get; } = new([]);

    /// <summary>The short type name of the object these fields come from, or null for a plain map.</summary>
    public string? Kind { get; }
    internal bool HasUnreadDetails { get; init; }

    /// <summary>The record type whose table these fields were read with; null for a plain list of names and values.</summary>
    internal string? Record { get; init; }
    public int Count => _items.Length;

    public SourceValue? this[string name]
    {
        get
        {
            var at = IndexOf(name);
            if (at < 0) return null;
            SourceReads.Mark(this, at);
            return _items[at].Value;
        }
    }

    internal int IndexOf(string name)
    {
        if (_index is not null) return _index.GetValueOrDefault(name, -1);
        for (var i = 0; i < _items.Length; i++)
            if (string.Equals(_items[i].Key, name, StringComparison.Ordinal)) return i;
        return -1;
    }

    public string? Text(string name) => this[name]?.Text;
    public bool Flag(string name, bool missing = false) => this[name]?.Flag ?? missing;
    public long Integer(string name, long missing = 0) => this[name]?.Integer ?? missing;
    public double Number(string name, double missing = 0) => this[name]?.Number ?? missing;
    public SourceChoice? Choice(string name) => this[name]?.Choice;
    public IReadOnlyList<SourceValue> List(string name) => this[name]?.Items ?? [];
    public SourceFields Map(string name) => this[name]?.Fields ?? Empty;

    /// <summary>A reference to another item. The all-zero id means none, so it gives null; read overlay pages with <see cref="PageId"/>.</summary>
    public Guid? Id(string name) => PageId(name) is { } id && id != Guid.Empty ? id : null;

    /// <summary>A reference to an overlay page: the all-zero id is the default page.</summary>
    public Guid? PageId(string name) => Guid.TryParse(Text(name), out var id) ? id : null;

    /// <summary>The date, or null when it was never set (the year 1) or is not a date.</summary>
    public DateTimeOffset? Date(string name) => SourceDates.Read(Text(name));

    public IEnumerator<KeyValuePair<string, SourceValue>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, SourceValue>>)_items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => $"{Count} fields";
}

internal static class SourceDates
{
    /// <summary>An ISO date from the source's JSON. Year 1 stands for "never" there. A date without an offset is taken as UTC.</summary>
    public static DateTimeOffset? Read(string? text) =>
        text is { Length: >= 10 and < 60 } && char.IsAsciiDigit(text[3]) && text[4] == '-'
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) && date.Year > 1 ? date : null;
}
