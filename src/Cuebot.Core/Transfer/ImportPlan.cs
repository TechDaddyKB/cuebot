using Cuebot.Core.Actions;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer;

/// <summary>How an imported item clashes with what is already in the profile.</summary>
public enum ConflictKind
{
    None,

    /// <summary>An existing item has the same id (usually the same item exported earlier).</summary>
    SameId,

    /// <summary>An existing item has the same name but a different id.</summary>
    SameName,
}

/// <summary>What to do with an item that conflicts. Items without a conflict are always added as they are.</summary>
public enum ImportMode
{
    /// <summary>Replace the existing item (it keeps its id, so other references to it still work).</summary>
    Overwrite,

    /// <summary>Add a copy with a new id and, if the name is taken, a new name; references in the import follow it.</summary>
    AddAsNew,

    /// <summary>Keep the existing item and drop the imported one.</summary>
    Skip,
}

/// <summary>One item in an import preview. <see cref="Include"/> and <see cref="Mode"/> are the user's choices.</summary>
public sealed class ImportItem
{
    public required TransferKind Kind { get; init; }

    /// <summary>Id in the bundle (null for global variables, which are keyed by name).</summary>
    public Guid? SourceId { get; init; }

    public required string Name { get; init; }
    public string Group { get; init; } = "";
    public ConflictKind Conflict { get; init; }

    /// <summary>The existing item this one clashes with.</summary>
    public Guid? ConflictTargetId { get; init; }
    public string ConflictTargetName { get; init; } = "";

    public bool Include { get; set; } = true;

    /// <summary>
    /// Starts with a choice that changes nothing you have: a copy next to yours, or keeping yours (a queue, which the
    /// imported actions then use, and a global variable, which cannot have a copy with the same name). Replacing is always the user's own choice.
    /// </summary>
    public ImportMode Mode { get; set; } = ImportMode.AddAsNew;

    /// <summary>
    /// Keeps the item's on/off state from the import. When false (the default) an item with <see cref="StartsOff"/>
    /// comes in switched off, whatever the import says.
    /// </summary>
    public bool Enable { get; set; }

    /// <summary>The item could start something by itself (triggers, a command, a timer) or needs a review first.</summary>
    public bool StartsOff { get; init; }

    /// <summary>
    /// Why the user should read this item before switching it on: it runs code or programs, presses keys, changes files,
    /// makes web requests or the like (see ImportReview), itself or through another action of the import. Empty when
    /// there is nothing to review.
    /// </summary>
    public string ReviewReason { get; init; } = "";

    public bool NeedsReview => ReviewReason.Length > 0;

    /// <summary>Read-only summary lines for the preview tree (triggers, steps).</summary>
    public List<string> Details { get; } = [];

    /// <summary>Things to check for this item (missing references, scripts).</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>The action contains C# or Python script steps.</summary>
    public bool ContainsCode { get; init; }

    /// <summary>Disabled placeholder steps standing in for Streamer.bot items Cuebot could not map.</summary>
    public int PlaceholderCount { get; init; }

    public bool HasConflict => Conflict != ConflictKind.None;
}

/// <summary>A Streamer.bot item that could not be mapped and was kept as a disabled placeholder step.</summary>
public sealed record ImportPlaceholder(string ActionName, string ItemKind, string OriginalType, string Json);

/// <summary>What an import mapped, kept as placeholders and wants the user to check.</summary>
public sealed class ImportReport
{
    /// <summary>One line per mapped item ("Send Message → twitch.sendMessage").</summary>
    public List<string> Mapped { get; } = [];

    public List<ImportPlaceholder> Placeholders { get; } = [];
    public List<string> Warnings { get; } = [];
}

/// <summary>An import ready to review: the bundle, one <see cref="ImportItem"/> per bundle item, and the report.</summary>
public sealed class ImportPlan
{
    public required PayloadKind Source { get; init; }
    public required TransferBundle Bundle { get; init; }
    public List<ImportItem> Items { get; } = [];
    public ImportReport Report { get; init; } = new();

    /// <summary>What to use instead of the things the import names (see <see cref="Map"/>).</summary>
    public IReadOnlyDictionary<DependencyKey, string> Mappings => _mappings;
    private readonly Dictionary<DependencyKey, string> _mappings = [];

    /// <summary>The profile it was previewed for; it is only imported into that one.</summary>
    public string? ProfileId { get; internal set; }

    /// <summary>What every bundle action needs, in bundle order; worked out once.</summary>
    internal IReadOnlyList<IReadOnlyList<DependencyUse>>? Uses { get; set; }

    /// <summary>
    /// Uses <paramref name="value"/> wherever the import names <paramref name="key"/>; null leaves it as it is. Only whole
    /// parameters that hold exactly that name are changed, never text with variables and never code. Pick only what
    /// <see cref="TransferService.Dependencies"/> says can be picked (<see cref="ImportDependency.CanMap"/>).
    /// </summary>
    public void Map(DependencyKey key, string? value)
    {
        if (value is null) _mappings.Remove(key);
        else if (!DependencyBindings.IsLiteral(value))
            throw new ArgumentException("Pick a plain name, without variables.", nameof(value));
        else _mappings[key] = value;
    }

    public IEnumerable<ImportItem> Of(TransferKind kind) => Items.Where(i => i.Kind == kind);
}

/// <summary>An imported action, command or timer that came in switched off, for "Enable imported items".</summary>
/// <param name="WasOn">It was on in the import (an import can also hold items its author had switched off).</param>
/// <param name="ReviewReason">See <see cref="ImportItem.ReviewReason"/>; empty when it needs no review.</param>
public sealed record ImportedOffItem(TransferKind Kind, Guid Id, string Name, bool WasOn, string ReviewReason, IReadOnlyList<string> Details)
{
    public bool NeedsReview => ReviewReason.Length > 0;

    /// <summary>What it still needed when it was imported, itself or through an imported action it runs.</summary>
    public IReadOnlyList<ImportDependency> Unresolved { get; internal set; } = [];

    /// <summary>Every action of the same import, to check again what it needs.</summary>
    internal IReadOnlyCollection<Guid> ImportedActions { get; set; } = [];

    internal string? ProfileId { get; set; }
}

/// <summary>How <see cref="TransferService.ApplyAsync"/> goes about an import.</summary>
public sealed record ImportOptions
{
    /// <summary>Go on when the backup before an import that replaces data fails. Only after asking the user.</summary>
    public bool ContinueWithoutBackup { get; init; }

    /// <summary>Makes a backup in every case, in place of <see cref="TransferService.BackupBeforeReplace"/>: the import writes more than the items.</summary>
    internal Func<string?>? Backup { get; init; }

    /// <summary>Written after the items. When it throws (having put back its own changes) the items are put back too.</summary>
    internal Func<ImportChanges, Task>? Also { get; init; }
}

/// <summary>The backup before the import failed, so nothing was imported. Ask, then set <see cref="ImportOptions.ContinueWithoutBackup"/>.</summary>
public sealed class ImportBackupException(string message, Exception inner) : Exception(message, inner);

/// <summary>The import failed part-way. The message says where, why, and whether everything was put back.</summary>
public sealed class ImportFailedException(string message, bool rolledBack, Exception inner) : Exception(message, inner)
{
    /// <summary>Everything is as it was before the import.</summary>
    public bool RolledBack { get; } = rolledBack;
}

/// <summary>The profile edits an import resolves to (pure data; <see cref="TransferService"/> applies it).</summary>
public sealed class ImportChanges
{
    public List<ActionDefinition> Actions { get; } = [];
    public List<QueueDefinition> Queues { get; } = [];
    public List<CommandDefinition> Commands { get; } = [];
    public List<TimerDefinition> Timers { get; } = [];
    public List<ChatGames.ChatGame> ChatGames { get; } = [];
    public List<TimerGroupDefinition> TimerGroups { get; } = [];
    public List<TransferGlobal> Globals { get; } = [];
    public int Added { get; set; }
    public int Overwritten { get; set; }
    public int Skipped { get; set; }

    /// <summary>What came in switched off, in import order.</summary>
    public List<ImportedOffItem> SwitchedOff { get; } = [];

    /// <summary>The imported actions that still need something, also those that came in switched on.</summary>
    public IReadOnlyList<ImportUnresolvedItem> Unresolved { get; internal set; } = [];

    /// <summary>The backup made before the import replaced anything (file name), if one was made.</summary>
    public string? Backup { get; set; }

    /// <summary>Old name → new name for every item renamed by "add as new".</summary>
    public List<string> Renamed { get; } = [];

    /// <summary>Id in the import → id in Cuebot. A skipped item that is already there leads to that one; other skipped ones are not in it.</summary>
    public Dictionary<Guid, Guid> Ids { get; } = [];

    public string Summary =>
        $"{Added} added, {Overwritten} overwritten, {Skipped} skipped" + (Renamed.Count > 0 ? $", {Renamed.Count} renamed" : "")
        + (SwitchedOff.Count > 0 ? $", {SwitchedOff.Count} switched off" : "")
        + (Unresolved.Count > 0 ? $", {Unresolved.Count} with something to settle" : "");
}
