using System.Collections.Concurrent;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <remarks>
/// Viewers who are not in Cuebot yet, with everything they own. The list is private: only the streamer sees it. A YouTube
/// viewer gets their things once YouTube confirms the channel, or when they chat; the others when the streamer says who
/// they are. What somebody gets is added to what they have, once.
/// </remarks>
public sealed partial class ImportedViewers
{
    /// <summary>The calls to YouTube at a time once the import is done: 250 viewers, every hour, within the day's limit.</summary>
    private const int CallsAtATime = 5;

    /// <summary>Channels YouTube did not know, asked before the first import. Later ones are in the waiting list.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _missing = new(StringComparer.Ordinal);
    private readonly HashSet<string> _here = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _checking = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private volatile Dictionary<string, Guid> _claimable = [];
    private Task _giving = Task.CompletedTask;

    internal Func<Func<bool>, Task<bool>> ChangeWaiting { get; set; } = change => Task.Run(change);

    public int WaitingCount => _state.Waiting.Count;

    /// <summary>The viewers who wait, in the order of the other bot.</summary>
    public IReadOnlyList<WaitingViewer> Waiting(int skip = 0, int take = int.MaxValue) => Shown(_state.Waiting.Skip(skip).Take(take));

    /// <summary>The waiting viewers with <paramref name="search"/> in a name or id, a part of them at a time, and how many there are.</summary>
    public (IReadOnlyList<WaitingViewer> Viewers, int Total) FindWaiting(string search, int skip, int take)
    {
        search = search.Trim().TrimStart('@');
        var all = _state.Waiting;
        if (search.Length == 0) return (Shown(all.Skip(skip).Take(take)), all.Count);
        var found = all.Where(w => Array.Exists(w.Accounts, Fits) || w.Others is { } others && Array.Exists(others, Fits)).ToList();
        return (Shown(found.Skip(skip).Take(take)), found.Count);

        bool Fits(ViewerRef a) => a.UserName.Contains(search, StringComparison.OrdinalIgnoreCase) || a.UserId.Equals(search, StringComparison.OrdinalIgnoreCase);
    }

    private IReadOnlyList<WaitingViewer> Shown(IEnumerable<WaitingEntry> waiting)
    {
        var names = _to.Points.Currencies.Where(c => c.Imported is not null).DistinctBy(c => c.Imported!.Id).ToDictionary(c => c.Imported!.Id, c => c.Name);
        return [.. waiting.Select(w => new WaitingViewer(w.Id, w.Reason, [.. w.Accounts, .. w.Others ?? []],
            (w.Points ?? []).Where(p => names.ContainsKey(p.Key)).ToDictionary(p => names[p.Key], p => p.Value), w.Minutes, w.Title ?? "", w.Note ?? "", w.LastActive) { OnlyALink = w.LinkTo is not null, Strikes = w.Strikes, HasWelcome = w.Welcome is not null, Entry = w })];
    }

    /// <summary>
    /// The streamer says who a waiting viewer is: this account gets their points, watch time and notes, on top of what it has.
    /// A later import knows it too. False when they are no longer waiting, or when that viewer was erased.
    /// </summary>
    public Task<bool> GiveAsync(Guid waiting, ViewerRef account) => GiveAsync(waiting, account, null);

    public Task<bool> GiveAsync(WaitingViewer shown, ViewerRef account) => GiveAsync(shown.Id, account, shown.Entry);

    private Task<bool> GiveAsync(Guid waiting, ViewerRef account, WaitingEntry? shown)
    {
        account = account with { Platform = account.Platform.Trim().ToLowerInvariant(), UserId = account.UserId.Trim() };
        if (!ViewerPeople.IsId(account.Platform, account.UserId)) return Task.FromResult(false);
        return ChangeWaiting(() =>
        {
            lock (_writing)
            {
                if (IsErased(_state, account) || _state.Waiting.Find(w => w.Id == waiting && w.LinkTo is null) is not { } entry) return false;
                if (shown is not null && shown != entry) throw new ImportStaleException();
                if (account.Platform == ViewerData.YouTube && new YouTubeFacts(this, _state).Of(account.UserId, entry.LastActive) is not null) return false;
                try { Give([(entry, account)], known: true); }
                catch (ImportStaleException) { return false; }
            }
            Changed?.Invoke();
            return true;
        });
    }

    /// <summary>
    /// The streamer leaves a waiting viewer out for good: what they had in the other bot is deleted here, and a later import does not
    /// bring it back. False when they are no longer waiting, or are in Cuebot and only a link waits.
    /// </summary>
    public Task<bool> LeaveOutAsync(Guid waiting) => LeaveOutAsync(waiting, null);

    public Task<bool> LeaveOutAsync(WaitingViewer shown) => LeaveOutAsync(shown.Id, shown.Entry);

    private Task<bool> LeaveOutAsync(Guid waiting, WaitingEntry? shown) => ChangeWaiting(() =>
    {
        lock (_writing)
        {
            if (_state.Waiting.Find(w => w.Id == waiting && w.LinkTo is null) is not { } entry) return false;
            if (shown is not null && shown != entry) throw new ImportStaleException();
            using var mine = _files.Lock(_state);
            var now = _state.Copy();
            now.Waiting = [.. now.Waiting.Where(w => w != entry)];
            now.LeftOut = [.. now.LeftOut ?? [], waiting];
            Save(now);
        }
        Changed?.Invoke();
        return true;
    });

    /// <summary>
    /// The streamer wants to know now: asks YouTube about the waiting YouTube viewers, but for those asked in the last hour, within
    /// Cuebot's own daily limit. Whoever exists gets their things.
    /// </summary>
    public async Task<ViewerCheckResult> CheckWaitingAsync(CancellationToken cancel = default)
    {
        await _checking.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => AskWaitingAsync(AskAgainNow, YouTubeViewerKeeper.ImportUnits, cancel), cancel).ConfigureAwait(false);
        }
        finally
        {
            _checking.Release();
        }
    }

    /// <summary>
    /// Asks YouTube about the YouTube viewers of a source, so an import can write them. Within Cuebot's own daily limit; the
    /// rest waits and is asked about over the next days. Never throws but for <paramref name="cancel"/>.
    /// </summary>
    public async Task<ViewerCheckResult> CheckYouTubeAsync(SourceProfile source, CancellationToken cancel = default)
    {
        var again = _time.GetUtcNow() - AskAgain;
        var asked = _state.Waiting.Where(w => w.Asked > again).SelectMany(w => w.Accounts).Select(a => a.UserId).Concat(_missing.Where(m => m.Value > again).Select(m => m.Key)).ToHashSet(StringComparer.Ordinal);
        var ids = await Task.Run(() => ToCheck(Decide(ViewerPeople.Of(source, cancel: cancel), _state, cancel)).Where(v => !asked.Contains(v.Channel)).DistinctBy(v => v.Channel).ToArray(), cancel).ConfigureAwait(false);
        if (ids.Length == 0) return new(0, asked.Count, 0, null);
        var (result, missing) = await AskAsync(ids, YouTubeViewerKeeper.ImportUnits, cancel).ConfigureAwait(false);
        foreach (var channel in missing) _missing[channel] = _time.GetUtcNow();
        return new(result.Exists.Count, asked.Count + missing.Length, ids.Length - result.Exists.Count - missing.Length, result.Problem);
    }

    private async Task<(YouTubeCheckResult Result, string[] Missing)> AskAsync((string Channel, DateTimeOffset? LastActive)[] ids, int calls, CancellationToken cancel)
    {
        var result = await _to.YouTube.CheckNewAsync(ids, calls, cancel).ConfigureAwait(false);
        // YouTube leaves out a channel it does not know, and so does an answer that failed.
        var answered = Math.Max(0, result.Units - (result.Problem is null ? 0 : 1)) * YouTubeChannelChecker.IdsPerCall;
        return (result, [.. ids.Take(answered).Select(i => i.Channel).Where(c => !result.Exists.ContainsKey(c))]);
    }

    // ---- who turns up ----

    private void Listen()
    {
        Index();
        _to.Users.UserSeen += OnUserSeen;
        _to.YouTube.Changed += OnKeeperChanged;
    }

    /// <summary>The accounts that say by themselves who they are. An unclear one does not: the streamer has to choose.</summary>
    private void Index() => _claimable = _state.Waiting.Where(w => w.Reason is ViewerWaitReason.NotChecked or ViewerWaitReason.NotFound)
        .SelectMany(w => w.Accounts.Select(a => (Key: KeyOf(a), w.Id))).DistinctBy(w => w.Key).ToDictionary(w => w.Key, w => w.Id, StringComparer.Ordinal);

    private void OnUserSeen(UserRecord user)
    {
        if (user.UserId.Length == 0 || !_claimable.ContainsKey(ViewerMove.Key(user.Platform, user.UserId))) return;
        lock (_here)
        {
            _here.Add(ViewerMove.Key(user.Platform, user.UserId));
            if (_giving.IsCompleted) _giving = Task.Run(GiveToWhoIsHere);
        }
    }

    /// <summary>For tests: done with everybody who came so far.</summary>
    internal Task Giving
    {
        get { lock (_here) return _giving; }
    }

    private async Task GiveToWhoIsHere()
    {
        while (true)
        {
            string[] keys;
            lock (_here)
            {
                keys = [.. _here];
                _here.Clear();
                if (keys.Length == 0)
                {
                    _giving = Task.CompletedTask;
                    return;
                }
            }
            if (!await TryGiveAsync(keys).ConfigureAwait(false)) return;   // their next message tries again
        }
    }

    private async Task<bool> TryGiveAsync(IReadOnlyCollection<string> keys)
    {
        try
        {
            return await ChangeWaiting(() =>
            {
                lock (_writing)
                {
                    var gifts = Gifts(keys);
                    if (gifts.Count == 0) return true;
                    Give(gifts, known: false);
                    _log.Info("Import", gifts.Count == 1 ? "1 waiting viewer got their things from the other bot" : $"{gifts.Count} waiting viewers got their things from the other bot");
                }
                Changed?.Invoke();
                return true;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error("Import", $"Waiting viewers could not get their things ({ex.GetType().Name}). They keep waiting");
            return false;
        }
    }

    private List<(WaitingEntry Entry, ViewerRef Account)> Gifts(IReadOnlyCollection<string> keys)
    {
        var here = keys.ToHashSet(StringComparer.Ordinal);
        return [.. _state.Waiting.Where(w => w.Reason is ViewerWaitReason.NotChecked or ViewerWaitReason.NotFound)
            .Select(w => (w, Account: Array.Find(w.Accounts, a => here.Contains(KeyOf(a))))).Where(g => g.Account is not null).Select(g => (g.w, g.Account!))];
    }

    /// <summary>Under <see cref="_writing"/>.</summary>
    private void Give(IReadOnlyList<(WaitingEntry Entry, ViewerRef Account)> gifts, bool known)
    {
        using var mine = _files.Lock(_state);
        Repair();
        var change = Carry(() => Gift(gifts, known));
        _files.DeleteRecord(change.Record.Run);   // it is in the state now
        var active = gifts.Where(g => g.Account.Platform == ViewerData.YouTube).Select(g => (g.Account.UserId, g.Entry.LastActive, (DateTimeOffset?)null)).ToArray();
        if (active.Length > 0) _to.YouTube.Record(active);
    }

    private Change Gift(IReadOnlyList<(WaitingEntry Entry, ViewerRef Account)> gifts, bool known)
    {
        var state = _state;
        var change = Start(state, keepsState: false);
        var after = change.After;
        after.Accounts = new(state.Accounts, StringComparer.Ordinal);
        after.Noted = new(state.Noted, StringComparer.Ordinal);
        after.Given = state.Undo.Count == 0 ? [] : [.. state.Given, change.Record];   // nothing to undo it with
        after.Recipients = new(state.Recipients);
        foreach (var (entry, account) in gifts)
            if (entry.LinkTo is null) after.Recipients[entry.Id] = KeyOf(account);
        var done = gifts.Select(g => g.Entry.Id).ToHashSet();
        after.Waiting = [.. state.Waiting.Where(w => !done.Contains(w.Id))];
        if (known) after.Known = gifts.Aggregate(new Dictionary<Guid, ViewerRef>(state.Known), (all, g) => { all[g.Entry.Id] = g.Account; return all; });

        var numbers = new Numbers(this, [.. state.Currencies.Select(VariableOf)], change);
        var groups = _to.Links.Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        var groupOf = groups.Values.SelectMany(g => g.Accounts.Select(a => (a.Key, g.Id))).DistinctBy(a => a.Key).ToDictionary(a => a.Key, a => a.Id, StringComparer.Ordinal);
        var notes = _to.Notes.All();
        foreach (var gift in gifts.GroupBy(g => KeyOf(g.Account), StringComparer.Ordinal))
        {
            var who = gift.First().Account;
            var points = state.Currencies.Select(c => gift.Sum(g => g.Entry.Points?.GetValueOrDefault(c) ?? 0)).ToArray();
            var minutes = gift.Sum(g => g.Entry.Minutes);
            var there = numbers.Minutes.GetValueOrDefault(gift.Key)?.Minutes ?? 0;
            numbers.Set(who, i => points[i] == 0 ? null : checked(numbers.Now(i, gift.Key) + points[i]), minutes == 0 ? null : checked(there + minutes));
            var old = after.Accounts.GetValueOrDefault(gift.Key);
            after.Accounts[gift.Key] = new()
            {
                Before = old?.Before, MinutesBefore = old?.MinutesBefore ?? 0, MinutesWrote = (old?.MinutesWrote ?? there) + minutes,
                Wrote = [.. points.Select((p, i) => p + (old?.Wrote is { } wrote && i < wrote.Length ? wrote[i] : numbers.Now(i, gift.Key)))],
            };
            foreach (var (entry, _) in gift)
            {
                if (entry.Title is not null || entry.Note is not null) Note([who], entry.Title, entry.Note, notes, change);
                if (entry.LinkTo is not { } to || state.Linked.Contains(gift.Key)) continue;
                Link([to, who], _time.GetUtcNow(), groups, groupOf, change);
                after.Linked = [.. after.Linked, KeyOf(to), gift.Key];
            }
        }
        AssignWaiting(gifts, state, change);
        Exclude([.. gifts.Where(g => g.Entry.Excluded || g.Entry.LinkTo is { } to && state.Marked.Contains(KeyOf(to))).Select(g => g.Account)], state, change);
        return change;
    }

    // ---- asking YouTube about the rest, a little every hour ----

    private void OnKeeperChanged()
    {
        if (_claimable.Count > 0 || _state.Waiting.Exists(w => w.Accounts.Any(a => a.Platform == ViewerData.YouTube)))
            _ = Task.Run(() => ContinueAsync(_stopping.Token));
    }

    internal async Task ContinueAsync(CancellationToken cancel = default)
    {
        if (!await _checking.WaitAsync(0, cancel).ConfigureAwait(false)) return;
        try
        {
            await AskWaitingAsync(AskAgain, CallsAtATime, cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _log.Error("Import", $"Could not go on with the waiting YouTube viewers ({ex.GetType().Name})");
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task<ViewerCheckResult> AskWaitingAsync(TimeSpan again, int calls, CancellationToken cancel)
    {
        Expire();
        var since = _time.GetUtcNow() - again;
        var due = _state.Waiting.Where(w => w.Reason is ViewerWaitReason.NotChecked || w.Reason is ViewerWaitReason.NotFound && !(w.Asked > since))
            .OrderBy(w => w.Reason).ThenBy(w => w.LastActive ?? DateTimeOffset.MinValue)
            .Select(w => (Channel: w.Accounts.First(a => a.Platform == ViewerData.YouTube).UserId, w.LastActive)).DistinctBy(w => w.Channel).ToArray();
        if (due.Length == 0) return new(0, 0, 0, null);
        var (result, missing) = await AskAsync([.. due.Take(calls * YouTubeChannelChecker.IdsPerCall)], calls, cancel).ConfigureAwait(false);
        if (missing.Length > 0) Miss(missing.Select(c => ViewerMove.Key(ViewerData.YouTube, c)).ToHashSet(StringComparer.Ordinal));
        if (result.Exists.Count > 0 && !await TryGiveAsync([.. result.Exists.Keys.Select(c => ViewerMove.Key(ViewerData.YouTube, c))]).ConfigureAwait(false))
            return new(0, missing.Length, due.Length - missing.Length, "The viewers still wait. Try again when no game or import is running.");
        return new(result.Exists.Count, missing.Length, due.Length - result.Exists.Count - missing.Length, result.Problem);
    }

    private void Miss(HashSet<string> keys)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            var now = _state.Copy();
            now.Waiting = [.. now.Waiting.Select(w => w.Reason is ViewerWaitReason.NotChecked or ViewerWaitReason.NotFound && w.Accounts.Any(a => keys.Contains(KeyOf(a))) ? w.Again(_time.GetUtcNow()) : w)];
            Save(now);
        }
    }

    /// <summary>Who stayed away longer than Cuebot keeps YouTube viewers does not wait any longer.</summary>
    private void Expire()
    {
        lock (_writing)
        {
            var facts = new YouTubeFacts(this, _state);
            var waiting = new List<WaitingEntry>(_state.Waiting.Count);
            var expired = 0;
            foreach (var entry in _state.Waiting)
            {
                bool Old(ViewerRef a) => a.Platform == ViewerData.YouTube && facts.Of(a.UserId, entry.Noticed ?? entry.LastActive) == ViewerWaitReason.NoAccount;
                if (!Array.Exists(entry.Accounts, Old))
                {
                    waiting.Add(entry);
                    continue;
                }
                var rest = Array.FindAll(entry.Accounts, a => !Old(a));
                expired += entry.Accounts.Length - rest.Length;
                if (rest.Length == 0) continue;
                var copy = entry.Copy();
                copy.Accounts = rest;
                waiting.Add(copy);
            }
            if (expired == 0) return;
            using var mine = _files.Lock(_state);
            var now = _state.Copy();
            now.Waiting = waiting;
            now.Expired += expired;
            Save(now);
            _log.Info("Import", $"{expired} waiting YouTube accounts were inactive for too long and were removed");
        }
        Changed?.Invoke();
    }
}
