using System.Globalization;

namespace Cuebot.Core.Actions;

public enum ParameterKind { Text, Multiline, Number, Boolean, Choice, Code }

/// <summary>
/// Describes one setting of a trigger or sub-action. The UI renders editors from these descriptors,
/// so modules never ship their own editor views.
/// </summary>
public sealed record ParameterDescriptor(string Key, string Label, ParameterKind Kind = ParameterKind.Text)
{
    public string DefaultValue { get; init; } = "";

    /// <summary>The editor leaves the setting out of saved steps while it has its default value.</summary>
    public bool OmitDefault { get; init; }

    /// <summary>Fixed options for <see cref="ParameterKind.Choice"/>.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>
    /// Friendlier words shown for some <see cref="Choices"/> (value → label). The stored value never changes, so saved
    /// actions, imports and the API keep working; options without a label show their value.
    /// </summary>
    public IReadOnlyDictionary<string, string> ChoiceLabels { get; init; } = new Dictionary<string, string>();

    /// <summary>The words shown for an option value.</summary>
    public string ChoiceLabel(string value) => ChoiceLabels.TryGetValue(value, out var label) ? label : value;

    /// <summary>
    /// For a <see cref="ParameterKind.Choice"/>, the option <paramref name="value"/> names in any letter case or with
    /// spaces around it ("cancel" → "Cancel"), so code and the API need not match capitals; other values unchanged.
    /// </summary>
    public string Canonical(string value)
    {
        if (Kind != ParameterKind.Choice || Choices.Count == 0) return value;
        var trimmed = value.Trim();
        foreach (var c in Choices) if (string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) return c;
        return value;
    }

    /// <summary>Live suggestions for text fields (e.g. OBS scene names, voice aliases).</summary>
    public Func<IEnumerable<string>>? Suggestions { get; init; }

    /// <summary>The name of what an id stands for, for the summary on a card (imports store ids, so a new name changes nothing). Null for anything else.</summary>
    public Func<string, string?>? NameOf { get; init; }

    /// <summary>Syntax for <see cref="ParameterKind.Code"/>: "csharp" or "python".</summary>
    public string? Language { get; init; }

    public string? Help { get; init; }

    /// <summary>
    /// False hands the step the text exactly as typed (with its %variables% still in it), for steps that substitute
    /// variables themselves after parsing the text, so a variable's value cannot break its structure (such as JSON).
    /// </summary>
    public bool ResolveVariables { get; init; } = true;

    /// <summary>A live message shown above the editor, such as "Python is not installed [Install Python]".</summary>
    public IParameterNoticeSource? Notice { get; init; }
}

/// <summary>A message shown with a parameter's editor, with an optional button that runs <see cref="Run"/>.</summary>
public sealed record ParameterNotice(string Text, string? ButtonText = null, Func<Task>? Run = null);

/// <summary>Supplies a parameter's current notice and says when it changes (possibly on a background thread).</summary>
public interface IParameterNoticeSource
{
    /// <summary>The notice to show now, or null for none.</summary>
    ParameterNotice? Current { get; }

    event Action? Changed;
}

/// <summary>Read access to parameter values with descriptor defaults and typed parsing.</summary>
public sealed class ParameterValues
{
    private readonly IReadOnlyDictionary<string, string> _values;

    internal bool CarriesOnAfterMiss { get; init; }

    public ParameterValues(IReadOnlyDictionary<string, string> values) => _values = values;

    public static ParameterValues From(IReadOnlyList<ParameterDescriptor> descriptors, IReadOnlyDictionary<string, string> raw)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in descriptors) values[d.Key] = d.Canonical(raw.TryGetValue(d.Key, out var v) ? v : d.DefaultValue);
        return new ParameterValues(values);
    }

    public string this[string key] => GetString(key);

    public string GetString(string key) => _values.TryGetValue(key, out var v) ? v : "";

    public int GetInt(string key, int fallback = 0) =>
        int.TryParse(GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public double GetDouble(string key, double fallback = 0) =>
        double.TryParse(GetString(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public bool GetBool(string key, bool fallback = false) =>
        bool.TryParse(GetString(key), out var v) ? v : fallback;
}
