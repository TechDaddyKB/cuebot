using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// One part of an import: it turns some rows of the source into Cuebot items. Register one through DI to bring over another
/// kind of thing. A part only plans; whether an item is new, changed or edited, and all writing, is not its business.
/// </summary>
public interface IProfileImportPart
{
    /// <summary>Parts that others look at come first: currencies 5, counters 10, commands 20, timers 30, quotes 40, viewers 50.</summary>
    int Order { get; }

    void Plan(ProfileImportBuilder builder);
}

/// <summary>
/// Links to things that other parts bring over, for the rules of commands. Answers null while Cuebot has no such thing: the
/// rule then keeps its command off.
/// </summary>
public interface IImportLinks
{
    /// <summary>Cuebot's name for a currency of the source ("" is the main one), or null.</summary>
    string? Currency(SourceCurrency currency) => null;

    /// <summary>Cuebot's names for a rank system and one of its ranks, or null.</summary>
    (string Currency, string Rank)? Rank(SourceCurrency system, string rank) => null;
}

internal sealed class NoImportLinks : IImportLinks;

/// <summary>A Cuebot item as the source has it, before anyone looked at what is in Cuebot.</summary>
internal sealed record ImportPart(IImportStore Store, string Key, Guid Entry, string Json, bool WasOn);

/// <summary>One source item while it is being planned.</summary>
public sealed class ProfileImportDraft
{
    private readonly ProfileImportBuilder _builder;

    internal ProfileImportDraft(ProfileImportBuilder builder, SourceId source) => (_builder, Source) = (builder, source);

    public SourceId Source { get; }

    /// <summary>Used for an item the report has no line for.</summary>
    internal string Name { get; init; } = "";
    internal MoveGroup Group { get; init; }
    internal string Kind { get; init; } = "";

    /// <summary>Set for a row that is counted with others of the same name, reason and status.</summary>
    internal MoveReason? Counted { get; init; }

    /// <summary>False for an item that the plan shows in <see cref="ProfileImportBuilder.Counts"/> only.</summary>
    internal bool IsListed { get; set; } = true;

    /// <summary>A file without a date may be older than the last one, so the streamer is asked before it replaces this item.</summary>
    internal bool AsksWithoutDate { get; set; }

    internal List<ImportPart> Parts { get; } = [];
    internal string? Skipped { get; private set; }

    /// <summary>Skipped because of a choice, whatever its parts could do.</summary>
    internal bool IsLeftOut { get; private set; }
    internal string? Clashes { get; private set; }
    internal string? Inside { get; private set; }

    internal List<string> Notes { get; } = [];
    internal List<string> KeptOff { get; } = [];

    /// <summary>Those of <see cref="KeptOff"/> that Cuebot has no answer to.</summary>
    internal HashSet<string> Blocked { get; } = new(StringComparer.Ordinal);
    internal List<string> Placeholders { get; } = [];

    /// <summary>Something is a little different, or was left out.</summary>
    public void Note(string text) => AddOnce(Notes, text);

    /// <summary>The item must stay off, and this is why.</summary>
    public void KeepOff(string why) => AddOnce(KeptOff, why);

    /// <summary>The item must stay off, because Cuebot cannot check or do something it depends on.</summary>
    internal void Block(string why)
    {
        KeepOff(why);
        Blocked.Add(why);
    }

    private static void AddOnce(List<string> list, string text)
    {
        if (!list.Contains(text, StringComparer.Ordinal)) list.Add(text);
    }

    /// <summary>The item is not brought over.</summary>
    public void Skip(string why) => Skipped ??= why;

    /// <summary>It belongs to something that was left out or deleted.</summary>
    internal void LeaveOut(string why)
    {
        IsLeftOut |= Skipped is null;
        Skip(why);
    }

    /// <summary>Other items bring it over with them. It has no place of its own in Cuebot.</summary>
    public void ComesInside(string how) => Inside ??= how;

    /// <summary>Cuebot has something of its own there. The item is not brought over.</summary>
    public void Clash(string why) => Clashes ??= why;

    /// <summary>
    /// Adds a Cuebot item. <paramref name="role"/> tells the parts of one source item apart ("action", "command"): with the
    /// source id it makes the id that stays the same in every import.
    /// </summary>
    /// <param name="store">The kind of the store (<see cref="IImportStore.Kind"/>).</param>
    /// <param name="key">Its key there; null for the id made from <paramref name="role"/>.</param>
    /// <param name="wasOn">It was switched on in the other bot.</param>
    public void Put<T>(string store, string role, T item, string? key = null, bool wasOn = false)
    {
        var entry = _builder.IdOf(Source, role);
        Parts.Add(new ImportPart(_builder.Store(store), key ?? entry.ToString("D"), entry, ImportJson.Write(item), wasOn));
    }
}
