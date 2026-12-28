using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>The words of one profile that its text codes are made of: counters, points, and values its steps set.</summary>
internal sealed class TextCodeNames
{
    public TextCodeNames() { }

    public void AddCurrency(string name, bool ranked = false)
    {
        Add(_points, name);
        if (ranked) Add(_ranked, name);
    }

    private readonly HashSet<string> _globals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hook = new(StringComparer.Ordinal);
    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _counters = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ranked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _points = new(StringComparer.Ordinal);
    private readonly HashSet<string> _extras = new(StringComparer.Ordinal);
    private readonly HashSet<string> _inventories = new(StringComparer.Ordinal);
    private readonly HashSet<string> _inventoryLeaders = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string?> _counterNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyDictionary<string, string>? _shared;
    private readonly bool _ownQuotes;

    public TextCodeNames(SourceProfile profile, ProfileImportBuilder? builder = null)
    {
        if (builder is not null)
        {
            _shared = builder.SharedVariables;
            foreach (var (name, counter) in builder.Counters) _counterNames.TryAdd(SetTextStep.NameOf(name), counter.Variable);
        }
        _ownQuotes = !string.IsNullOrWhiteSpace(profile.Settings.Text("QuotesFormat"));
        foreach (var counter in profile.Counters) Add(_counters, counter.Name);
        foreach (var currency in profile.Currencies) AddCurrency(currency.Identifier, currency.IsRankSystem);
        foreach (var inventory in profile.Inventories)
        {
            Add(_extras, inventory.Identifier);
            Add(_inventories, inventory.Identifier);
            if (Word(inventory.Identifier) is not { Length: > 0 } word) continue;
            // The first in one inventory: of everything in it, of how many kinds of items, or of one item.
            foreach (var what in inventory.Items.Select(i => Word(i.Name)).Append("").Append("total").Append("unique")) _inventoryLeaders.Add("top" + word + what);
        }
        foreach (var pass in profile.StreamPasses) Add(_extras, pass.Fields.Text("SpecialIdentifier"));
        foreach (var command in profile.Commands.Where(c => c.Enabled))
            foreach (var step in Enabled(command.Steps).Where(s => s.Fields.Flag("MakeGloballyUsable")))
                Add(_globals, step.Fields.Text("SpecialIdentifierName"));
    }

    private static IEnumerable<SourceStep> Enabled(IReadOnlyList<SourceStep> steps)
    {
        foreach (var step in steps.Where(s => s.Enabled))
        {
            yield return step;
            foreach (var child in Enabled(step.Children)) yield return child;
        }
    }

    public void BeginCommand(SourceCommand command)
    {
        foreach (var rule in command.Requirements)
            foreach (var item in rule.Fields.List("Items")) Add(_values, item.Fields.Text("Name"));
        foreach (var value in command.Fields.List("JSONParameters")) Add(_hook, value.Fields.Text("SpecialIdentifierName"));
        foreach (var step in Enabled(command.Steps))
        {
            if (!step.Fields.Flag("MakeGloballyUsable")) Add(_values, step.Fields.Text("SpecialIdentifierName"));
            // Reading from a file keeps the text under this name; when saving to one it is the text itself.
            if (step.Kind == "FileActionModel" && step.Fields.Choice("ActionType")?.Number is >= 2 and not (7 or 8 or 9) and var mode)
            {
                Add(_values, step.Fields.Text("TransferText"));
                if (mode >= 11) Add(_values, step.Fields.Text("TransferText") + "linenumber");
            }
            if (step.Kind == "ExternalProgramActionModel" && step.Fields.Flag("SaveOutput")) Add(_values, "externalprogramresult");
            foreach (var (_, name) in step.Fields.Map("JSONToSpecialIdentifiers")) Add(_values, name.Text);
        }
    }

    public void EndCommand()
    {
        _values.Clear();
        _hook.Clear();
    }

    /// <summary>The other bot keeps only letters and digits of a name.</summary>
    private static void Add(HashSet<string> names, string? name)
    {
        var word = Word(name);
        if (word.Length > 0) names.Add(word);
    }

    private static string Word(string? name) => string.Concat((name ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>The code asks about an inventory of this profile, which does not come over.</summary>
    public bool IsInventory(string name)
    {
        if (_inventories.Count == 0) return false;
        var rest = name;
        if (name.StartsWith("top", StringComparison.Ordinal)) rest = name[3..].TrimStart(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
        else if (name.IndexOf("user", StringComparison.Ordinal) is >= 0 and var at && Starts(_inventories, name) is null) rest = name[(at + 4)..];
        return Starts(_inventories, rest) is not null;
    }

    private bool IsInventoryLeader(string name) =>
        Starts(_inventoryLeaders, name) is { } length && name.AsSpan(length).StartsWith("user", StringComparison.Ordinal);

    /// <summary>"topcoins" before "username".</summary>
    public bool IsLeader(string prefix) => prefix.StartsWith("top", StringComparison.Ordinal) && _points.Contains(prefix[3..]);

    // Longest name within a scope. A local value can hide a longer global name.
    public TextCode? Binding(string word)
    {
        if (Starts(_values, word) is { } local) return Bound(word[..local], '%');
        if (Starts(_hook, word) is { } field) return Bound(word[..field], '%', "hook." + word[..field]);
        if (Starts(_globals, word) is { } global) return Bound(word[..global], '~', _shared?.GetValueOrDefault(word[..global]));
        if (Starts(_counters, word) is not { } counter) return null;
        var key = word[..counter];
        var target = _counterNames.GetValueOrDefault(key, key);
        if (target is null) return new(key, TextCodeStatus.NotYet);
        return word.AsSpan(counter).StartsWith("display", StringComparison.Ordinal)
            ? new(key + "display", TextCodeStatus.Answered, "~" + target + ":#,0.##~")
            : Bound(key, '~', target);
    }

    private static TextCode Bound(string key, char marker, string? target = null) =>
        new(key, TextCodeStatus.Answered, marker + (target ?? key) + marker);

    /// <summary>A profile can print quotes in a format of its own, which Cuebot does not use.</summary>
    public TextCodeStatus? Quotes(string name) => _ownQuotes && name.StartsWith("quote", StringComparison.Ordinal) && name is not ("quotetotal" or "quotedatetime")
        ? TextCodeStatus.Differs : null;

    public string? Currency(string rest) => Starts(_points, rest) is { } length ? rest[..length] : null;

    /// <summary>A code made of one of the profile's own names and an ending; null when it has none of them.</summary>
    public TextCodeStatus? Judge(string name)
    {
        if (name.StartsWith("user", StringComparison.Ordinal))
        {
            var rest = name[4..];
            if (Starts(_points, rest) is { } points)
                return rest[points..] switch
                {
                    "" or "display" or "position" or "next" or "nextdisplay" => TextCodeStatus.Answered,
                    "rank" or "nextrank" => _ranked.Contains(rest[..points]) ? TextCodeStatus.Answered : TextCodeStatus.NotYet,
                    _ => null,
                };
            if (Starts(_extras, rest) is not null) return TextCodeStatus.NotYet;
        }
        else if (name.StartsWith("top", StringComparison.Ordinal) && name.Length > 3 && char.IsAsciiDigit(name[3]))
        {
            var rest = name[3..].TrimStart(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
            if (_points.Contains(rest)) return TextCodes.Number(name[3..^rest.Length]) is >= 1 and <= 100 ? TextCodeStatus.Answered : TextCodeStatus.NotYet;
            if (Starts(_extras, rest) is not null) return TextCodeStatus.NotYet;
        }
        else if (IsInventoryLeader(name))
        {
            return TextCodeStatus.NotYet;
        }
        else if (Starts(_points, name) is { } all && name[all..] is var end && (end is "alltotal" or "alltotaldisplay" || end.StartsWith("rankcount", StringComparison.Ordinal)))
        {
            return TextCodeStatus.NotYet;
        }
        else if (Starts(_extras, name) is not null)
        {
            return TextCodeStatus.NotYet;
        }
        return null;
    }

    /// <summary>The length of the longest of these names the text starts with, or null.</summary>
    private static int? Starts(HashSet<string> names, string text)
    {
        if (names.Count == 0) return null;
        for (var length = text.Length; length > 0; length--)
            if (names.GetAlternateLookup<ReadOnlySpan<char>>().Contains(text.AsSpan(0, length))) return length;
        return null;
    }
}
