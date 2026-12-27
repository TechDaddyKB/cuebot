using System.Security.Cryptography;
using System.Text.Json;
using Cuebot.Core.Logging;

namespace Cuebot.Core.Transfer.Profile;

public enum SourceReadStage { Copying, Settings, Commands, Quotes, Viewers, PendingViewers }

/// <param name="Done">Bytes while copying, else rows.</param>
/// <param name="Total">Null when not known.</param>
public readonly record struct SourceReadProgress(SourceReadStage Stage, long Done, long? Total);

/// <summary>
/// Reads the profile of another bot (its backup file, or its settings file with the database next to it) into a
/// <see cref="SourceProfile"/>. It changes nothing in Cuebot and nothing in the source. It works on a private copy, which
/// is deleted before this returns, also after a failure or when cancelled; only the cleaned viewers stay until the
/// profile is disposed.
/// </summary>
public sealed class SourceProfileReader(AppPaths paths, AppLog? log = null)
{
    private const string LogSource = "Profile reader";
    private const int ProgressRows = 500;

    private readonly string _root = SourceWorkFolder.RootOf(paths);

    public SourceProfileLimits Limits { get; init; } = SourceProfileLimits.Default;

    internal Func<string, bool> IsProgramRunning { get; init; } = SourceFiles.IsProgramRunning;
    internal Func<TimeSpan, CancellationToken, Task> Wait { get; init; } = Task.Delay;

    /// <summary>The profiles in a folder of the other bot, newest first. Give the path of one to <see cref="ReadAsync"/>.</summary>
    public IReadOnlyList<SourceProfileChoice> Find(string folder, CancellationToken cancel = default)
    {
        var choices = SourceFiles.Find(folder).ToArray();
        // Only small, complete settings files. Never open the databases to build a list of choices.
        long budget = 8 * SourceFiles.CopyBytes;
        for (var i = 0; i < choices.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var choice = choices[i];
            if (choice.Bytes is <= 0 or > SourceFiles.CopyBytes || choice.Bytes > budget || choice.Bytes > Limits.SettingsBytes) continue;
            budget -= choice.Bytes;
            var bytes = new byte[choice.Bytes];
            try
            {
                if (File.GetAttributes(choice.Path).HasFlag(FileAttributes.ReparsePoint)) continue;
                using var stream = SourceFiles.Open(choice.Path);
                stream.ReadExactly(bytes);
                if (stream.Length != choice.Bytes) continue;
                using var json = ParseSettings(bytes);
                var root = json.RootElement;
                if (!SourceSettingsReader.IsSettings(root) || !root.GetProperty("ID").TryGetGuidLoose(out var id)) continue;
                var secrets = new HashSet<string>(StringComparer.Ordinal);
                var webhooks = new Dictionary<Guid, Guid>();
                SourceCommandReader.Collect(root, secrets, webhooks, id.ToString("D"));
                var scanner = Scanner(secrets, webhooks);
                var name = SourceCleaner.Property(root, "Name");
                if (name is not { ValueKind: JsonValueKind.String } || SourceCleaner.String(name.Value) is not { Length: > 0 and <= 256 } text) continue;
                if (scanner.Clean(text, SecretTextKind.Plain, _ => 1) == text && !SecretScanner.LooksRandom(text))
                    choices[i] = choice with { Name = Reports.MoveTexts.Line(text) };
            }
            catch (Exception ex) when (ex is SourceProfileException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // A locked or damaged file is still a choice. Give the full explanation if it is selected.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        return choices;
    }

    private static SecretScanner Scanner(HashSet<string> secrets, IReadOnlyDictionary<Guid, Guid> webhooks) =>
        new(secrets, webhooks.Keys.SelectMany(w => new[] { w.ToString("D"), w.ToString("N") }));

    /// <summary>Deletes working copies left behind by a crash. Copies still in use stay. Never throws.</summary>
    public int CleanUp()
    {
        var deleted = SourceWorkFolder.CleanUp(_root);
        if (deleted > 0) log?.Info(LogSource, $"Deleted {deleted} working copies left from before");
        return deleted;
    }

    /// <param name="path">A backup file, a settings file, or the folder of the settings.</param>
    /// <exception cref="SourceProfileException">It was not read. The message is safe to show.</exception>
    /// <exception cref="OperationCanceledException"/>
    public Task<SourceProfile> ReadAsync(string path, IProgress<SourceReadProgress>? progress = null, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Task.Run(async () =>
        {
            CleanUp();
            var folder = SourceWorkFolder.Create(_root);
            try
            {
                var profile = await ReadAsync(path, folder, progress, cancel).ConfigureAwait(false);
                log?.Info(LogSource, Summary(profile));
                return profile;
            }
            catch (Exception ex)
            {
                folder.Dispose();
                if (ex is SourceProfileException or OperationCanceledException) throw;
                // The cause can have contents or paths in its text, so only its type and the place in the code are noted.
                var place = new System.Diagnostics.StackTrace(ex).GetFrames().Select(f => f.GetMethod()).FirstOrDefault(m => m?.DeclaringType?.Namespace == typeof(SourceProfileReader).Namespace);
                log?.Error(LogSource, $"Reading failed: {ex.GetType().Name} in {place?.DeclaringType?.Name}.{place?.Name}");
                throw SourceProfileException.Damaged("This profile");
            }
        }, cancel);
    }

    private async Task<SourceProfile> ReadAsync(string path, SourceWorkFolder folder, IProgress<SourceReadProgress>? progress, CancellationToken cancel)
    {
        var report = new SourceReadLog();
        var (format, stem, saved) = await CopyAsync(path, folder, report, progress, cancel).ConfigureAwait(false);
        var bytes = await File.ReadAllBytesAsync(folder.File(SourceFiles.Settings), cancel).ConfigureAwait(false);
        try
        {
            using var json = ParseSettings(bytes);
            using var database = SourceDatabase.Open(folder.File(SourceFiles.Database));
            if (database.JournalApplied) report.Warn(SourceWarning.JournalApplied);
            var profile = Read(json.RootElement, database, folder, format, stem, saved, report, progress, cancel);
            cancel.ThrowIfCancellationRequested();
            database.Dispose();
            await DeleteRawCopyAsync(folder, cancel).ConfigureAwait(false);
            return profile;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private SourceProfile Read(JsonElement root, SourceDatabase database, SourceWorkFolder folder, SourceProfileFormat format, string stem, DateTimeOffset? saved,
        SourceReadLog report, IProgress<SourceReadProgress>? progress, CancellationToken cancel)
    {
        progress?.Report(new(SourceReadStage.Settings, 0, 1));
        var settings = new SourceSettingsReader(root, report);
        var version = settings.Version();
        if (!root.GetProperty("ID").TryGetGuidLoose(out var id) || id == Guid.Empty) throw SourceProfileException.Damaged("The settings file of this profile");
        if (Guid.TryParse(stem, out var named) && named != id) report.Warn(SourceWarning.ProfileIdMismatch);

        var secrets = new HashSet<string>(StringComparer.Ordinal);
        var commands = new SourceCommandReader(database, report, Limits, id.ToString("D"));
        var webhooks = commands.Prepare(root, secrets, cancel);
        var scanner = Scanner(secrets, webhooks);
        var cleaner = new SourceCleaner(scanner, webhooks, report, Limits);
        settings.Cleaner = cleaner;

        var sums = new SourceSums();
        var currencies = settings.Currencies();
        var inventories = settings.Inventories();
        var passes = settings.StreamPasses();
        foreach (var c in currencies) sums.Know(SourceSection.Currencies, c.OwnId);
        foreach (var i in inventories)
            foreach (var item in i.Items) sums.Know(SourceSection.Inventories, i.OwnId, item.OwnId);
        foreach (var p in passes) sums.Know(SourceSection.StreamPasses, p.OwnId);
        var info = new SourceProfileInfo(id, settings.Name(), version, format, saved);
        var others = settings.Others();
        var (products, purchases, counters) = (settings.StoreProducts(), settings.StorePurchases(), settings.Counters());
        var (groups, cooldowns, hotKeys) = (settings.CommandGroups(), settings.CooldownGroups(), settings.HotKeys());
        var pages = settings.OverlayPages();
        List<SourceWidget> widgets = [.. settings.Widgets(), .. settings.OldWidgets()];
        progress?.Report(new(SourceReadStage.Settings, 1, 1));

        var allCommands = commands.Read(cleaner, Rows(SourceReadStage.Commands, "Commands"), cancel);
        var (quotes, order) = new SourceQuoteReader(database, cleaner, report, Limits).Read(Rows(SourceReadStage.Quotes, "Quotes"), cancel);
        report.UnknownTables(database.UnknownTables());
        var statistics = database.Columns("Statistics") is not null;
        report.State(SourceSection.Statistics, statistics ? SourceSectionState.Read : SourceSectionState.NotPresent);
        if (statistics) report.CountOnly(SourceSection.Statistics, database.Count("Statistics"));

        var viewerReader = new SourceViewerReader(cleaner, report, sums, Limits, id.ToString("D"));
        var viewers = viewerReader.Read(database, SourceSection.Viewers, folder.File("viewers.bin"), Rows(SourceReadStage.Viewers, "Users"), cancel);
        var pending = viewerReader.Read(database, SourceSection.PendingViewers, folder.File("pending.bin"), Rows(SourceReadStage.PendingViewers, "ImportedUsers"), cancel);

        return new SourceProfile(folder)
        {
            Info = info,
            Commands = allCommands,
            CommandGroups = groups,
            CooldownGroups = cooldowns,
            Counters = counters,
            Currencies = currencies,
            Inventories = inventories,
            StreamPasses = passes,
            StoreProducts = products,
            StorePurchases = purchases,
            Quotes = quotes,
            QuoteDateOrder = order,
            OverlayPages = pages,
            Widgets = widgets,
            HotKeys = hotKeys,
            Connections = settings.Connections(),
            Settings = others,
            Viewers = viewers,
            PendingViewers = pending,
            Report = report.Finish(sums.Finish(report), sums.Minutes, sums.PendingMinutes),
        };

        Action<long> Rows(SourceReadStage stage, string table)
        {
            if (progress is null || database.Columns(table) is null) return _ => { };
            var total = database.Count(table);
            progress.Report(new(stage, 0, total));
            return done =>
            {
                if (done % ProgressRows == 0 || done == total) progress.Report(new(stage, done, total));
            };
        }
    }

    private async Task<(SourceProfileFormat, string Stem, DateTimeOffset? Saved)> CopyAsync(string path, SourceWorkFolder folder, SourceReadLog report, IProgress<SourceReadProgress>? progress, CancellationToken cancel)
    {
        void Copied(long bytes) => progress?.Report(new(SourceReadStage.Copying, bytes, null));

        progress?.Report(new(SourceReadStage.Copying, 0, null));
        if (Directory.Exists(path))
        {
            var found = SourceFiles.Find(path, reportDenied: true);
            path = found.Count switch
            {
                0 => throw new SourceProfileException(SourceProfileFailure.NotAProfile, "There is no profile of another bot in this folder."),
                1 => found[0].Path,
                _ => throw new SourceProfileException(SourceProfileFailure.SeveralProfiles, "This folder has more than one profile. Choose one of them."),
            };
        }

        var start = new byte[16];
        int length;
        await using (var file = SourceFiles.Open(path))
        {
            try
            {
                length = await file.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancel).ConfigureAwait(false);
            }
            catch (IOException)
            {
                throw new SourceProfileException(SourceProfileFailure.NotFound, "The file could not be read.");
            }
            if (start.AsSpan(0, length).StartsWith("PK"u8))
            {
                var name = await SourceArchive.UnpackAsync(file, folder, Limits, Copied, cancel).ConfigureAwait(false);
                return (SourceProfileFormat.Backup, name, File.GetLastWriteTimeUtc(path));
            }
        }
        if (start.AsSpan(0, length).StartsWith("SQLite format 3\0"u8)) path = Path.ChangeExtension(path, SourceArchive.SettingsExtension);
        else if (!LooksLikeJson(start.AsSpan(0, length))) throw NotAProfile();
        if (!File.Exists(path)) throw SourceArchive.Incomplete();

        try
        {
            // A JSON file without a database next to it may be anything; say so rather than ask for the database.
            var (settings, database) = Pair(path);
            if (IsProgramRunning(settings)) report.Warn(SourceWarning.ProgramRunning);
            await SourceFiles.CopyAsync(settings, database, folder, Limits, Wait, Copied, cancel).ConfigureAwait(false);
            return (SourceProfileFormat.Folder, Path.GetFileNameWithoutExtension(settings), File.GetLastWriteTimeUtc(settings));
        }
        catch (UnauthorizedAccessException)
        {
            throw SourceFiles.FolderDenied();
        }
    }

    private static (string Settings, string Database) Pair(string path)
    {
        try
        {
            return SourceFiles.Pair(path);
        }
        catch (SourceProfileException ex) when (ex.Failure == SourceProfileFailure.Incomplete && !path.EndsWith(SourceArchive.SettingsExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw NotAProfile();
        }
    }

    private static SourceProfileException NotAProfile() => new(SourceProfileFailure.NotAProfile, "This is not a profile or backup of another bot that Cuebot can read.");

    private static bool LooksLikeJson(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith("\uFEFF"u8)) start = start[3..];
        start = start.TrimStart(" \t\r\n"u8);
        return start.Length == 0 || start[0] == (byte)'{';
    }

    private JsonDocument ParseSettings(byte[] bytes)
    {
        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0), SourceCleaner.Json(Limits));
        }
        catch (JsonException)
        {
            throw SourceProfileException.Damaged("The settings file of this profile");
        }
        if (SourceSettingsReader.IsSettings(json.RootElement)) return json;
        // An old version may lack the newer lists, and has its own message.
        var old = json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("ID", out _) && json.RootElement.TryGetProperty("Version", out var version)
            && SourceCleaner.Whole(version) is > 0 and < SourceSettingsReader.OldestVersion;
        if (old) return json;
        json.Dispose();
        throw NotAProfile();
    }

    /// <summary>The files with logins in them; the cleaned viewers stay.</summary>
    private async Task DeleteRawCopyAsync(SourceWorkFolder folder, CancellationToken cancel)
    {
        var names = new[] { SourceFiles.Settings, SourceFiles.Database }.Concat(SourceArchive.Companions.Select(c => SourceFiles.Database + c));
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                foreach (var name in names) File.Delete(folder.File(name));
                return;
            }
            catch (IOException) when (attempt < 2)
            {
                await Wait(TimeSpan.FromMilliseconds(200), cancel).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw SourceWorkFolder.NotWritten();
            }
        }
    }

    private static string Summary(SourceProfile p) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"Read a profile of another bot (settings version {p.Info.SettingsVersion}): {p.Commands.Count} commands, {p.Quotes.Count} quotes, {p.Viewers.Count} viewers, {p.PendingViewers.Count} waiting viewers, {p.Report.Sections.Sum(s => s.Skipped)} rows skipped, {p.Report.RedactionCount} texts hidden. Nothing was changed.");
}
