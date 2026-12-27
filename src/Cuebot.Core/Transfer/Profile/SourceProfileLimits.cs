namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// What a source profile may cost at most. The values are far above any real profile; they stop damaged and hostile files.
/// Sizes are bytes really read, not sizes a file claims.
/// </summary>
public sealed record SourceProfileLimits
{
    private const long Megabyte = 1024 * 1024;

    public const int DefaultArchiveEntries = 64;
    public const long DefaultArchiveDirectoryBytes = Megabyte;
    public const long DefaultSettingsBytes = 64 * Megabyte;
    public const long DefaultDatabaseBytes = 4096 * Megabyte;
    public const long DefaultTotalBytes = 6144 * Megabyte;

    /// <summary>Unpacked bytes per packed byte, checked once an entry is over <see cref="DefaultRatioFromBytes"/>.</summary>
    public const int DefaultRatio = 200;
    public const long DefaultRatioFromBytes = 10 * Megabyte;
    public const int DefaultRowBytes = 16 * (int)Megabyte;
    public const long DefaultCommandBytes = 256 * Megabyte;
    public const long DefaultQuoteBytes = 64 * Megabyte;
    public const int DefaultViewers = 5_000_000;
    public const int DefaultCommands = 100_000;
    public const int DefaultQuotes = 100_000;

    /// <summary>Levels of objects inside objects in one JSON text.</summary>
    public const int DefaultJsonDepth = 256;

    /// <summary>Levels of steps inside steps.</summary>
    public const int DefaultStepDepth = 64;

    public static SourceProfileLimits Default { get; } = new();

    public int ArchiveEntries { get; init; } = DefaultArchiveEntries;
    public long ArchiveDirectoryBytes { get; init; } = DefaultArchiveDirectoryBytes;
    public long SettingsBytes { get; init; } = DefaultSettingsBytes;

    /// <summary>For the database, and for each of its companion files.</summary>
    public long DatabaseBytes { get; init; } = DefaultDatabaseBytes;
    public long TotalBytes { get; init; } = DefaultTotalBytes;
    public int Ratio { get; init; } = DefaultRatio;
    public long RatioFromBytes { get; init; } = DefaultRatioFromBytes;

    /// <summary>One text in the database. A larger row is skipped and counted.</summary>
    public int RowBytes { get; init; } = DefaultRowBytes;

    /// <summary>All commands together, which are kept in memory.</summary>
    public long CommandBytes { get; init; } = DefaultCommandBytes;

    /// <summary>All quotes together.</summary>
    public long QuoteBytes { get; init; } = DefaultQuoteBytes;

    /// <summary>Viewers and waiting viewers, each.</summary>
    public int Viewers { get; init; } = DefaultViewers;
    public int Commands { get; init; } = DefaultCommands;
    public int Quotes { get; init; } = DefaultQuotes;
    public int JsonDepth { get; init; } = DefaultJsonDepth;
    public int StepDepth { get; init; } = DefaultStepDepth;
}
