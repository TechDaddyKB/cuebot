namespace Cuebot.Core.Transfer.Profile;

/// <summary>Where a source came from and which version wrote it.</summary>
/// <param name="Id">The profile's own id. With a <see cref="SourceId"/> it names a source row for good.</param>
public sealed record SourceProfileInfo(Guid Id, string Name, int SettingsVersion, SourceProfileFormat Format, DateTimeOffset? Saved)
{
    public override string ToString() => $"Profile from another bot (settings version {SettingsVersion})";
}

public enum SourceProfileFormat
{
    /// <summary>One backup file.</summary>
    Backup,

    /// <summary>The settings file and database of an installed bot.</summary>
    Folder,
}

/// <summary>A platform the streamer had signed in to. The logins themselves are not read: sign in again in Cuebot.</summary>
public sealed record SourceConnection(SourceChoice Platform, bool Streamer, bool Bot)
{
    // For account comparison only. Never include these private ids in the report.
    public string? UserId { get; init; }
    public string? BotId { get; init; }
    public string? ChannelId { get; init; }

    public override string ToString() => $"{Platform}";
}

/// <summary>
/// A profile of another bot, cleaned: no logins or keys, likely secrets in text replaced. Nothing in Cuebot was changed to
/// make it. The viewers lie in a private file, so dispose the profile when done; everything else stays usable.
/// </summary>
public sealed class SourceProfile : IDisposable
{
    private readonly SourceWorkFolder _folder;

    internal SourceProfile(SourceWorkFolder folder) => _folder = folder;

    /// <summary>Distinguishes separate reads of the same backup without keeping its contents in the report.</summary>
    internal object ReadId { get; } = new();

    public required SourceProfileInfo Info { get; init; }
    public required SourceReport Report { get; init; }

    /// <summary>All commands of the profile, of every kind and in stored order, handlers of other items included.</summary>
    public IReadOnlyList<SourceCommand> Commands { get; init; } = [];
    public IReadOnlyList<SourceCommandGroup> CommandGroups { get; init; } = [];
    public IReadOnlyList<SourceCooldownGroup> CooldownGroups { get; init; } = [];
    public IReadOnlyList<SourceCounter> Counters { get; init; } = [];

    /// <summary>Points and rank systems.</summary>
    public IReadOnlyList<SourceCurrency> Currencies { get; init; } = [];
    public IReadOnlyList<SourceInventory> Inventories { get; init; } = [];
    public IReadOnlyList<SourceStreamPass> StreamPasses { get; init; } = [];
    public IReadOnlyList<SourceStoreProduct> StoreProducts { get; init; } = [];
    public IReadOnlyList<SourceStorePurchase> StorePurchases { get; init; } = [];
    public IReadOnlyList<SourceQuote> Quotes { get; init; } = [];

    /// <summary>What the quotes' dates say about the order of day and month on the streamer's PC.</summary>
    public SourceDateOrder QuoteDateOrder { get; init; }
    public IReadOnlyList<SourceOverlayPage> OverlayPages { get; init; } = [];

    /// <summary>Widgets in their present form, then those still in the old one (<see cref="SourceSection.OldWidgets"/>).</summary>
    public IReadOnlyList<SourceWidget> Widgets { get; init; } = [];
    public IReadOnlyList<SourceHotKey> HotKeys { get; init; } = [];
    public IReadOnlyList<SourceConnection> Connections { get; init; } = [];

    /// <summary>All other settings, under their saved names.</summary>
    public SourceFields Settings { get; init; } = SourceFields.Empty;
    public required SourceViewers Viewers { get; init; }

    /// <summary>Viewers from an imported list who have not been seen yet: one account each, often without a platform id.</summary>
    public required SourceViewers PendingViewers { get; init; }

    public IEnumerable<SourceCommand> TimerCommands => Commands.Where(c => c.Kind == "TimerCommandModel");
    public IEnumerable<SourceCommand> EventCommands => Commands.Where(c => c.Kind == "EventCommandModel");
    public IEnumerable<SourceCommand> ActionGroups => Commands.Where(c => c.Kind == "ActionGroupCommandModel");
    public IEnumerable<SourceCommand> Games => Commands.Where(c => c.IsGame);

    public void Dispose()
    {
        Viewers.Close();
        PendingViewers.Close();
        _folder.Dispose();
    }

    public override string ToString() => nameof(SourceProfile);
}
