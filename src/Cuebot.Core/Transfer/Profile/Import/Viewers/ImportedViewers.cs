using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Users.YouTube;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What the import of viewers writes to.</summary>
internal sealed record ViewerImportServices(PointsService Points, UserVariables Variables, WatchTimeService Watch, AccountLinks Links, GroupStore Groups,
    ViewerNotes Notes, YouTubeViewerKeeper YouTube, UserRegistry Users, Chat.AutoModeration.AutoModService Moderation);

/// <summary>
/// The viewers of the other bot: their points, watch time, notes, links and marks, the ones who still wait, and what the
/// import has to remember about them.
/// <list type="bullet">
/// <item>Until the streamer has switched, a number is what it was before the first import plus the other bot's own number.
/// It is written as a total, so importing again never adds twice.</item>
/// <item>All entries of one person are added up and written to one account, because Cuebot adds linked accounts together.</item>
/// <item>For the rest of an import all of this is one item: <see cref="ViewerImportState.Token"/>. The many values are written
/// here, all or none, with undo data of their own.</item>
/// </list>
/// Nobody earns, ranks up or triggers anything because of it, and no log, report or error names a viewer. Thread-safe.
/// </summary>
public sealed partial class ImportedViewers : IImportStore, IDisposable
{
    public const string Id = "viewers";
    internal const string Key = "viewers";

    private readonly ViewerImportServices _to;
    private readonly ViewerImportFiles _files;
    private readonly AppLog _log;
    private readonly TimeProvider _time;

    /// <summary>One change at a time.</summary>
    private readonly Lock _writing = new();

    /// <summary>Never edited: a change puts another one here.</summary>
    private volatile ViewerImportState _state;
    private volatile bool _broken;

    internal ImportedViewers(ViewerImportServices to, AppPaths paths, AppLog log, TimeProvider? time = null)
    {
        (_to, _log, _time, _files) = (to, log, time ?? TimeProvider.System, new ViewerImportFiles(paths, log));
        _state = _files.LoadState();
        try
        {
            if (_files.IsMoving)
            {
                using var mine = _files.Lock(_state);
                Repair();
            }
        }
        catch (Exception ex)
        {
            _broken = true;
            log.Error("Import", $"Could not repair an interrupted import of viewers ({ex.GetType().Name}). Cuebot tries again before the next import and at the next start");
        }
        Listen();
    }

    internal ViewerImportFiles Files => _files;
    internal ViewerImportState State => _state;

    /// <summary>Raised after an import, an undo, or a change of the waiting list. On any thread.</summary>
    public event Action? Changed;

    /// <summary>When the streamer stopped using the other bot, or null. Numbers of viewers are not imported after that.</summary>
    public DateTimeOffset? Switched => _state.Switched;

    /// <summary>
    /// "I have switched": from now on Cuebot's own numbers count, and a later import leaves the viewers alone. False goes back
    /// to the time before; the next import then puts the other bot's numbers in place again. Can take a moment with very many
    /// viewers, so not on the UI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The import is finished: what is needed to go back was deleted.</exception>
    public void SetSwitched(bool switched)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            if (_state.Switched is not null == switched) return;
            if (_state.Finished is not null) throw new InvalidOperationException("The import is finished.");
            var now = _state.Copy();
            now.Switched = switched ? _time.GetUtcNow() : null;
            Save(now);
        }
        Changed?.Invoke();
    }

    /// <summary>When the import was finished, or null. It cannot be taken back.</summary>
    public DateTimeOffset? Finished => _state.Finished;

    bool IImportStore.HasImportData => _state is { Finished: null, Token: not null } || _state.Waiting.Count + _state.Accounts.Count + _state.Undo.Count > 0 || _files.HasOthers;

    /// <summary>
    /// Keeps the numbers as they are in Cuebot and forgets everything about single viewers of the other bot. Without what they had
    /// before, their numbers could only be added a second time, so this also says that the streamer has switched.
    /// </summary>
    void IImportStore.Finish(DateTimeOffset at)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            Repair();
            var old = _state;
            // After an undo there may be nothing imported, and then nobody has switched either.
            var had = old.Token is not null || old.Waiting.Count + old.Accounts.Count > 0;
            if (had && (old.Finished is null || old.Waiting.Count + old.Accounts.Count + old.Undo.Count + old.Given.Count > 0))
                Save(new()
                {
                    Token = old.Token, Run = old.Run, Switched = old.Switched ?? at, Finished = at,
                    // Who asked to be forgotten stays forgotten, also when an old backup is used.
                    Salt = old.Salt, Erased = old.Erased, ErasureKeyId = old.ErasureKeyId, ErasureKey = old.ErasureKey,
                });
            _missing.Clear();
            _prepared.Clear();
            _files.DeleteOthers();
        }
        Changed?.Invoke();
    }

    // ---- one item of an import ----

    string IImportStore.Kind => Id;
    string IImportStore.Title => "viewers";
    bool IImportStore.Counts(string key) => false;
    string IImportStore.Name(string key, string json) => "";
    string IImportStore.Print(string json) => json;

    IReadOnlyDictionary<string, string> IImportStore.Read(IReadOnlyCollection<string> keys) =>
        keys.Contains(Key) && _state.Token is { } token ? new Dictionary<string, string> { [Key] = ImportJson.Write(token) } : new Dictionary<string, string>();

    Task IImportStore.WriteAsync(IReadOnlyList<ImportWrite> writes) => ((IImportStore)this).WriteAsync(writes, default);

    Task IImportStore.WriteAsync(IReadOnlyList<ImportWrite> writes, CancellationToken cancel)
    {
        foreach (var write in writes)
        {
            lock (_writing)
            {
                if (Token(write.Before) != _state.Token) throw new ImportStaleException();
                Write(Token(write.After), write.Restoring, cancel);
            }
            Changed?.Invoke();
        }
        return Task.CompletedTask;

        static string? Token(string? json) => json is null ? null : ImportJson.Read<string>(json);
    }

    /// <summary>Everything is on the disk when a write returns. Only one that could not be put back, on a full disk, is left to do.</summary>
    Exception? IImportStore.TrySave()
    {
        if (!_broken) return null;
        try
        {
            lock (_writing)
            {
                using var mine = _files.Lock(_state);
                Repair();
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    void IImportStore.Completed(bool canUndo)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            // Nobody can go further back than one import, and what is left would only be old numbers of viewers.
            var now = _state;
            if (now.Undo.Count > (canUndo ? 1 : 0) || !canUndo && now.Given.Count > 0)
            {
                now = now.Copy();
                now.Undo = canUndo ? [now.Undo[^1]] : [];
                if (!canUndo) now.Given = [];
                Save(now);
            }
            foreach (var run in _files.Records().Except(now.Undo.Select(u => u.Run))) _files.DeleteRecord(run);
        }
    }

    IReadOnlyList<string> IImportStore.LostByRestore()
    {
        lock (_writing)
        {
            if (_state.Undo.LastOrDefault() is not { } step || _files.LoadRecord(step.Run) is not { } record) return [];
            var lost = new List<string>();
            DescribeStrikes(record, lost);
            Say(ChangedSince(record), "1 viewer earned, spent or watched something in Cuebot since the import. That is taken back too.",
                "{0:N0} viewers earned, spent or watched something in Cuebot since the import. That is taken back too.");
            var notes = _to.Notes.All();
            Say(record.Notes.Keys.Count(k => _state.Noted.TryGetValue(k, out var known) && (!notes.TryGetValue(k, out var now) || NotePrint(_state, now) != known)),
                "You changed 1 imported note since. That is taken back too.", "You changed {0:N0} imported notes since. That is taken back too.");
            var before = record.GroupBefore?.Users ?? [];
            Say(record.Group is not { } group ? 0 : _to.Groups.UsersIn(group).Count(u => !_state.Marked.Contains(ViewerMove.Key(u.Platform, u.UserId)) && !before.Exists(b => b.Is(u.Platform, u.UserId, u.UserName))),
                $"You added 1 viewer to the group {record.Group} since. That is taken back too.", $"You added {{0:N0}} viewers to the group {record.Group?.Replace("{", "{{").Replace("}", "}}")} since. That is taken back too.");
            return lost;

            void Say(int count, string one, string many)
            {
                if (count > 0) lost.Add(count == 1 ? one : string.Format(System.Globalization.CultureInfo.InvariantCulture, many, count));
            }
        }
    }

    /// <summary>Accounts that are no longer as the import, or a gift from the waiting list, left them.</summary>
    private int ChangedSince(ViewerImportRecord record)
    {
        var rows = record.Rows.Concat(_state.Given.SelectMany(g => g.Rows)).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        var now = _state.Currencies.Select(VariableOf).Select(v => v is null ? [] : _to.Variables.ExactValues(v)).ToArray();
        var minutes = _to.Watch.ExactMinutes();
        return rows.Count(key => _state.Accounts.TryGetValue(key, out var known)
            && (known.Wrote is { } wrote && Enumerable.Range(0, wrote.Length).Any(i => wrote[i] != Points(now[i].GetValueOrDefault(key)))
                || known.MinutesWrote is { } wasThere && wasThere != (minutes.GetValueOrDefault(key)?.Minutes ?? 0)));
    }

    private static long Points(StoredVariable? value) => value is null ? 0 : PointsService.ToLong(value.Value);

    private string? VariableOf(Guid currency) => _to.Points.Currencies.FirstOrDefault(c => c.Imported?.Id == currency)?.VariableName;

    /// <summary>Under <see cref="_writing"/>.</summary>
    private void Save(ViewerImportState state)
    {
        _files.SaveState(state);
        _state = state;
        Index();
    }

    public void Dispose()
    {
        _to.Users.UserSeen -= OnUserSeen;
        _to.YouTube.Changed -= OnKeeperChanged;
        _stopping.Cancel();
    }
}
