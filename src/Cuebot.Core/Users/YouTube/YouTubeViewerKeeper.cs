using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Users.YouTube;

/// <summary>
/// Keeps YouTube viewers who stay away for up to a year, the way YouTube's developer policies allow: what came from
/// YouTube is checked again, or deleted, within <see cref="ViewerData.YouTubeRetentionDays"/> days.
/// <list type="bullet">
/// <item>The 30 days count from the newest of "last seen in chat" and "last checked with YouTube"; the months count from
/// the last activity alone.</item>
/// <item>Only viewers with something worth keeping are checked, nearest to expiry first, from day 25 (earlier when there
/// are very many), at most <see cref="DailyUnits"/> calls a day and never from the quota kept for reading chat.</item>
/// <item>After Cuebot was closed, viewers whose time ran out meanwhile are checked first. They get
/// <see cref="GraceDays"/> days for that, once. Restarting does not extend the deadline.</item>
/// <item>When the computer's clock went back, nothing is checked or erased until it is right again, or until it has
/// stayed that way for <see cref="GraceDays"/> days.</item>
/// </list>
/// The dates are in youtube-viewers.json. Thread-safe.
/// </summary>
public sealed class YouTubeViewerKeeper : IViewerDataStore
{
    public const int MaxMonths = 12;
    public const int GraceDays = 3;

    /// <summary>Viewers are checked from this many days before their 30 days run out.</summary>
    public const int LeadDays = 5;

    /// <summary>The most calls (quota units) on a normal day: enough for about 100,000 viewers a month.</summary>
    public const int DailyUnits = 100;

    /// <summary>The most calls on a day when viewers are overdue: enough to check 100,000 of them within the grace days.</summary>
    public const int CatchUpUnits = 700;

    /// <summary>
    /// The most of <see cref="DailyUnits"/> that go to viewers who are not in Cuebot yet: 3,000 of them a day. The rest is
    /// for the ones who are, because they are erased when they are not checked in time.
    /// </summary>
    public const int ImportUnits = 60;

    /// <summary>Progress is saved every so many calls (up to 35 on the largest catch-up day), so a crash repeats at most these.</summary>
    private const int CallsPerSave = 10;

    private static readonly TimeSpan Retention = TimeSpan.FromDays(ViewerData.YouTubeRetentionDays);
    private static readonly TimeSpan Grace = TimeSpan.FromDays(GraceDays);
    private static readonly TimeSpan ClosedAfter = TimeSpan.FromDays(2);
    private static readonly TimeSpan ClockSlack = TimeSpan.FromDays(1);

    private readonly JsonFile<YouTubeViewersFile>? _file;
    private readonly YouTubeViewersFile _data;
    private readonly Func<IYouTubeChannelLookup?> _lookup;
    private readonly AppLog _log;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _running = new(1, 1);
    private YouTubeKeepStatus _status = new();
    private DateTimeOffset? _lastWarning;


    public YouTubeViewerKeeper(JsonFile<YouTubeViewersFile>? file, Func<IYouTubeChannelLookup?> lookup, AppLog log, TimeProvider? time = null)
    {
        _file = file;
        _data = file?.Value ?? new YouTubeViewersFile();
        if (_data.Version != 1)
        {
            _status = new YouTubeKeepStatus { Problem = "Update Cuebot to read the saved YouTube viewer dates. Automatic checks and erasing are paused." };
            log.Warn("Users", _status.Problem);
        }
        var dates = new Dictionary<string, YouTubeViewerDates>(StringComparer.Ordinal);
        foreach (var (id, value) in _data.Viewers ?? [])
            if (value is not null) dates[id] = value;
        _data.Viewers = dates;
        _lookup = lookup;
        _log = log;
        _time = time ?? TimeProvider.System;
        Checker = new YouTubeChannelChecker(lookup);
    }

    /// <summary>Raised after a run and after a settings change.</summary>
    public event Action? Changed;

    /// <summary>Asks YouTube which channels exist, before an import writes them.</summary>
    public YouTubeChannelChecker Checker { get; }

    public bool KeepInactive
    {
        get { lock (_gate) return _data.KeepInactive; }
    }

    public int Months
    {
        get { lock (_gate) return Math.Clamp(_data.Months, 1, MaxMonths); }
    }

    public YouTubeKeepStatus Status
    {
        get { lock (_gate) return _status; }
    }

    public void UpdateSettings(bool keepInactive, int months)
    {
        lock (_gate)
        {
            _data.KeepInactive = keepInactive;
            _data.Months = Math.Clamp(months, 1, MaxMonths);
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Notes what an import knows about a viewer it has just written: when they were last active, and when YouTube
    /// confirmed the channel (<see cref="Checker"/>). Never moves a date back.
    /// </summary>
    public void Record(IEnumerable<(string ChannelId, DateTimeOffset? LastActive, DateTimeOffset? Checked)> viewers)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            foreach (var (id, active, seen) in viewers)
            {
                if (!_data.Viewers.TryGetValue(id, out var d)) _data.Viewers[id] = d = new YouTubeViewerDates();
                d.Active = Newest(d.Active, active > now ? now : active);
                d.Checked = Newest(d.Checked, seen > now ? now : seen);
                if (d.Active is null) d.Noticed ??= now;
            }
            Save();
        }
    }

    /// <summary>
    /// <see cref="Record"/> for viewers YouTube has not confirmed: the ones it is time to check get <see cref="GraceDays"/> days for
    /// that, like after Cuebot was closed, or the next run would erase them at once. Returns what was noted, for <see cref="PutBack"/>.
    /// </summary>
    internal IReadOnlyDictionary<string, YouTubeViewerDates?> RecordUnchecked(IReadOnlyList<(string ChannelId, DateTimeOffset? LastActive)> viewers)
    {
        lock (_gate)
        {
            var before = viewers.Select(v => v.ChannelId).Distinct(StringComparer.Ordinal).ToDictionary(id => id,
                id => _data.Viewers.GetValueOrDefault(id) is { } d ? new YouTubeViewerDates { Checked = d.Checked, Active = d.Active, Noticed = d.Noticed, GraceUntil = d.GraceUntil } : null,
                StringComparer.Ordinal);
            Record(viewers.Select(v => (v.ChannelId, v.LastActive, (DateTimeOffset?)null)));
            var now = _time.GetUtcNow();
            foreach (var id in before.Keys)
                if (_data.Viewers[id] is var d && (Newest(d.Checked, d.Active) ?? now) + Retention <= now) d.GraceUntil ??= now + Grace;
            Save();
            return before;
        }
    }

    internal void PutBack(IReadOnlyDictionary<string, YouTubeViewerDates?> before)
    {
        lock (_gate)
        {
            foreach (var (id, dates) in before)
                if (dates is null) _data.Viewers.Remove(id);
                else if (_data.Viewers.ContainsKey(id)) _data.Viewers[id] = dates;
            Save();
        }
    }

    /// <summary>Writes pending changes to disk now; returns why that failed, or null.</summary>
    internal Exception? TrySave() => _file?.TrySave();

    /// <summary>
    /// Asks YouTube about viewers an import would like to write, and notes who exists. Within the daily limit, and never
    /// while a refresh runs. Who is not in Exists or Gone waits.
    /// </summary>
    /// <param name="viewers">The channel ids, and when each viewer was last active.</param>
    /// <param name="mostUnits">The most calls to make now.</param>
    internal async Task<YouTubeCheckResult> CheckNewAsync(IReadOnlyCollection<(string ChannelId, DateTimeOffset? LastActive)> viewers, int mostUnits, CancellationToken ct = default)
    {
        var all = viewers.Select(v => v.ChannelId).Distinct(StringComparer.Ordinal).ToArray();
        YouTubeCheckResult NotNow(string problem) => new(new Dictionary<string, ViewerName>(), [], all, 0, problem);
        if (_data.Version != 1) return NotNow(Status.Problem ?? "Update Cuebot first.");
        await _running.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_lookup() is not { } lookup) return NotNow(YouTubeChannelChecker.NoYouTube);
            if (lookup.WhyNot() is { } reason) return NotNow(reason);
            var now = _time.GetUtcNow();
            int left;
            lock (_gate)
            {
                NewDay(lookup, now);
                left = Math.Min(Math.Min(ImportUnits - _data.ImportUnits, DailyUnits - _data.Units), mostUnits);
            }
            if (left <= 0) return NotNow("Cuebot reached its own daily limit for these checks. It goes on tomorrow.");
            var active = viewers.GroupBy(v => v.ChannelId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Max(v => v.LastActive), StringComparer.Ordinal);
            return await Checker.CheckPagesAsync(all, left,
                page => Record(page.Keys.Select(id => (id, active[id], (DateTimeOffset?)now))), Reserve, ct).ConfigureAwait(false);

            // A canceled or interrupted request can still cost a unit. Save the charge before sending it.
            bool Reserve()
            {
                lock (_gate)
                {
                    _data.Units++;
                    _data.ImportUnits++;
                    Save();
                    return _file?.TrySave() is null;
                }
            }
        }
        finally
        {
            _running.Release();
        }
    }

    // Under _gate.
    private void NewDay(IYouTubeChannelLookup lookup, DateTimeOffset now)
    {
        if (_data.UnitsDayEnds is not { } ends || now >= ends || ends > now + TimeSpan.FromHours(26))
            (_data.Units, _data.ImportUnits, _data.UnitsDayEnds) = (0, 0, lookup.QuotaResetsAt);
    }

    /// <summary>When YouTube last confirmed this channel; null when it never did.</summary>
    public DateTimeOffset? LastChecked(string channelId)
    {
        lock (_gate) return _data.Viewers.GetValueOrDefault(channelId)?.Checked;
    }

    // ---------------------------------------------------------------- one run

    /// <summary>One run: check who is due, then erase whose time is up. A second call while one is running does nothing.</summary>
    public async Task<YouTubeKeepStatus> RunAsync(ViewerData viewers, CancellationToken ct = default)
    {
        if (_data.Version != 1) return Status;
        if (!await _running.WaitAsync(0, ct).ConfigureAwait(false)) return Status;
        try
        {
            var now = _time.GetUtcNow();
            if (StartRun(now) is not { } wasClosed) return Status;
            var rows = Read(viewers, now, wasClosed);
            var gone = new HashSet<string>(StringComparer.Ordinal);
            string? problem = null;
            if (KeepInactive) problem = await RefreshAsync(viewers, rows, now, gone, ct).ConfigureAwait(false);

            // Read again: viewers may have chatted, or been added, while YouTube was asked.
            var end = _time.GetUtcNow();
            // Sleep or a clock correction during a request needs a fresh pass through StartRun.
            if (end < now - ClockSlack || end - now > ClosedAfter) return Status;
            rows = Read(viewers, end, false);
            var kept = Erase(viewers, rows, now, end, gone);
            Report(kept, end, problem);
        }
        finally
        {
            _running.Release();
        }
        Changed?.Invoke();
        return Status;
    }

    /// <summary>Whether Cuebot was closed for a while before this run; null when the clock is wrong and the run must wait.</summary>
    private bool? StartRun(DateTimeOffset now)
    {
        lock (_gate)
        {
            var clockSet = false;
            if (_data.LastRun is { } last && last - now > ClockSlack)
            {
                if (_data.ClockBackSince is not { } since || now < since)
                {
                    _data.ClockBackSince = since = now;
                    _log.Warn("Users", "This computer's clock went back. Cuebot waits with checking and erasing YouTube viewers.");
                }
                if (now - since < Grace)
                {
                    Save();
                    return null;
                }
                // It stayed like this, so the earlier dates were the wrong ones.
                foreach (var d in _data.Viewers.Values)
                {
                    if (d.Checked > now) d.Checked = now;
                    if (d.Active > now) d.Active = now;
                    if (d.Noticed > now) d.Noticed = now;
                }
                clockSet = true;
            }
            var closed = clockSet || _data.LastRun is not { } previous || now - previous > ClosedAfter;
            _data.LastRun = now;
            _data.ClockBackSince = null;
            return closed;   // saved with the rest of the run
        }
    }

    private sealed class Row(string id)
    {
        public string Id = id;
        public bool NameOnly;
        public readonly List<string> Names = [];
        public bool Worth;
        public DateTimeOffset? Seen, Written;
        public YouTubeViewerDates? Dates;

        public DateTimeOffset Active => Newest(Dates?.Active, Seen) ?? Dates?.Noticed ?? Written ?? DateTimeOffset.MinValue;

        public DateTimeOffset Expires => (Newest(Dates?.Checked, Seen) ?? Active) + Retention;

        public bool CanCheck => YouTubeChannelChecker.IsChannelId(Id);
    }

    /// <summary>Everyone any store knows on YouTube, with their dates; viewers worth keeping get dates when they have none.</summary>
    private Dictionary<string, Row> Read(ViewerData viewers, DateTimeOffset now, bool wasClosed)
    {
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        var byName = new Dictionary<string, Row?>(StringComparer.OrdinalIgnoreCase);
        var nameOnly = new List<ViewerHolding>();

        void Add(Row row, ViewerHolding h)
        {
            row.Worth |= h.WorthKeeping;
            row.Seen = Newest(row.Seen, h.Seen == DateTimeOffset.MinValue ? null : h.Seen);
            row.Written = Newest(row.Written, h.Written == DateTimeOffset.MinValue ? null : h.Written > now ? now : h.Written);
        }

        // A few old stores only have a lower-case id. Join those to an unambiguous channel,
        // but never join two different channel ids just because their lower-case forms match.
        var legacy = new List<ViewerHolding>();
        foreach (var h in viewers.Holdings(ViewerData.YouTube))
        {
            if (h.UserId.Length == 0)
            {
                nameOnly.Add(h);
                continue;
            }
            if (h.UserId.Length == 24 && h.UserId.StartsWith("uc", StringComparison.Ordinal))
            {
                legacy.Add(h);
                continue;
            }
            AddAccount(h, h.UserId);
        }
        if (legacy.Count > 0)
        {
            var ids = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in rows.Keys.Where(YouTubeChannelChecker.IsChannelId))
                if (!ids.TryAdd(key, key)) ids[key] = null;
            foreach (var h in legacy)
                if (!ids.TryGetValue(h.UserId, out var id) || id is not null) AddAccount(h, id ?? h.UserId);
        }

        void AddAccount(ViewerHolding h, string id)
        {
            if (!rows.TryGetValue(id, out var row)) rows[id] = row = new Row(id);
            Add(row, h);
            foreach (var name in new[] { h.UserName, h.OtherName })
            {
                if (name.Length == 0) continue;
                if (!row.Names.Contains(name)) row.Names.Add(name);
                // Two viewers with one name: the name says nothing.
                if (!byName.TryAdd(name, row) && byName[name] != row) byName[name] = null;
            }
        }
        foreach (var h in nameOnly.Where(h => h.UserName.Length > 0))
        {
            if (byName.TryGetValue(h.UserName, out var known))
            {
                if (known is not null) known.Worth |= h.WorthKeeping;
                continue;
            }
            if (!rows.TryGetValue(h.UserName, out var row)) rows[h.UserName] = row = new Row(h.UserName) { NameOnly = true, Names = { h.UserName } };
            Add(row, h with { Seen = h.Seen ?? h.Written });
        }

        lock (_gate)
        {
            var months = Math.Clamp(_data.Months, 1, MaxMonths);
            foreach (var (key, row) in rows)
            {
                var d = _data.Viewers.GetValueOrDefault(key);
                if (d?.Checked > now + ClockSlack) d.Checked = now;
                if (d?.Active > now + ClockSlack) d.Active = now;
                if (d?.Noticed > now + ClockSlack) d.Noticed = now;
                // Anchor a bad clock once, including for a viewer who only said hello.
                var future = row.Seen > now + ClockSlack || row.Written > now + ClockSlack;
                if (row.Seen > now + ClockSlack) row.Seen = d?.Active ?? now;
                if (row.Written > now + ClockSlack) row.Written = d?.Active ?? now;
                var isNew = d is null && (row.Worth || future);
                if (isNew)
                {
                    d = _data.Viewers[key] = new YouTubeViewerDates { Active = row.Seen ?? row.Written };
                    if (d.Active is null) d.Noticed = now;
                }
                if (d is null) continue;
                d.Active = Newest(d.Active, row.Seen);
                if (d.Active is null && d.Noticed is null)
                {
                    d.Active = row.Written;
                    if (d.Active is null) d.Noticed = now;
                }
                row.Dates = d;
                if (!row.Worth || (now < row.Expires && now < row.Active.AddMonths(months))) d.GraceUntil = null;
                else if (wasClosed || isNew) d.GraceUntil ??= now + Grace;
                if (d.GraceUntil > now + Grace) d.GraceUntil = now + Grace;
            }
            foreach (var key in _data.Viewers.Where(v => !rows.ContainsKey(v.Key) && !(v.Value.Checked > now - ClockSlack)).Select(v => v.Key).ToArray())
                _data.Viewers.Remove(key);
        }
        return rows;
    }

    private bool IsInactive(Row row, DateTimeOffset now) => now >= row.Active.AddMonths(Months);

    // ---------------------------------------------------------------- checking with YouTube

    /// <summary>How long before expiry checks start: a few days, more when that many viewers would not fit in them.</summary>
    internal static int LeadFor(int viewers) =>
        Math.Min(LeadDays + Calls(viewers) / (DailyUnits * 8 / 10), ViewerData.YouTubeRetentionDays - LeadDays);

    private static int Calls(int viewers) => (viewers + YouTubeChannelChecker.IdsPerCall - 1) / YouTubeChannelChecker.IdsPerCall;

    private async Task<string?> RefreshAsync(ViewerData viewers, Dictionary<string, Row> rows, DateTimeOffset now, HashSet<string> gone, CancellationToken ct)
    {
        var all = Checkable(rows.Values, now);
        var lead = TimeSpan.FromDays(LeadFor(all.Count));
        var due = all.Count(r => r.Expires - lead <= now);
        if (due == 0) return null;
        if (_lookup() is not { } lookup) return YouTubeChannelChecker.NoYouTube;
        if (lookup.WhyNot() is { } reason) return reason;

        int used;
        lock (_gate)
        {
            NewDay(lookup, now);
            used = _data.Units;
        }
        // Today's share: what it takes to be done a day before each viewer expires.
        var share = 0d;
        for (var call = 0; call * YouTubeChannelChecker.IdsPerCall < due; call++)
        {
            var daysLeft = Math.Max(1, (all[call * YouTubeChannelChecker.IdsPerCall].Expires - now).TotalDays - 1);
            share = Math.Max(share, (call + 1 + used) / daysLeft);
        }
        var cap = all[0].Expires <= now ? CatchUpUnits : DailyUnits;
        var calls = Math.Min((int)Math.Ceiling(share), cap) - used;
        if (calls <= 0) return null;

        // A call costs the same for 1 id as for 50, so the last one is filled up with the next in line.
        var fill = now + Retention - TimeSpan.FromDays(10);
        var ids = all.Take(calls * YouTubeChannelChecker.IdsPerCall).TakeWhile(r => r.Expires <= fill).Select(r => r.Id).ToArray();
        var found = new Dictionary<string, ViewerName>(StringComparer.Ordinal);
        var unsaved = 0;
        var perSave = Math.Max(CallsPerSave, calls / 20);

        void Keep()
        {
            if (unsaved == 0) return;
            if (found.Count > 0) viewers.Rename(ViewerData.YouTube, found);
            lock (_gate)
            {
                foreach (var id in found.Keys)
                {
                    if (!_data.Viewers.TryGetValue(id, out var d)) continue;   // forgotten meanwhile
                    d.Checked = now;
                    d.GraceUntil = null;
                }
                _data.Units += unsaved;
                Save();
            }
            found.Clear();
            unsaved = 0;
        }

        try
        {
            var result = await Checker.CheckAsync(ids, cap - used, page =>
            {
                foreach (var (id, name) in page) found[id] = name;
                if (++unsaved >= perSave) Keep();
            }, ct).ConfigureAwait(false);
            gone.UnionWith(result.Gone);
            return result.Problem ?? (result.NotChecked.Count > 0 ? "YouTube did not return every channel. Cuebot will try again." : null);
        }
        finally
        {
            Keep();
        }
    }

    private List<Row> Checkable(IEnumerable<Row> rows, DateTimeOffset now) =>
        rows.Where(r => r.Worth && r.CanCheck && !IsInactive(r, now)).OrderBy(r => r.Expires).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();

    // ---------------------------------------------------------------- erasing

    /// <summary>Erases whose time is up; returns the viewers worth keeping that stay.</summary>
    private List<Row> Erase(ViewerData viewers, Dictionary<string, Row> rows, DateTimeOffset started, DateTimeOffset now, HashSet<string> gone)
    {
        int inactive = 0, missing = 0, late = 0;
        var keep = KeepInactive;
        var expired = new HashSet<string>(StringComparer.Ordinal);
        var legacyExpired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expiredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keptNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var erase = new List<ViewerRef>();
        var kept = new List<Row>();
        foreach (var (key, row) in rows)
        {
            var isGone = gone.Contains(row.Id) && !(row.Seen >= started);
            var isInactive = keep && row.Worth && IsInactive(row, now);
            var isLate = now >= row.Expires;
            // Only viewers worth keeping get extra days; the others go after 30 days, as they always did.
            var waits = keep && row.Worth && now < row.Dates?.GraceUntil;
            if (!isGone && ((!isInactive && !isLate) || waits))
            {
                keptNames.UnionWith(row.Names);
                if (row.Worth) kept.Add(row);
                continue;
            }
            expired.Add(key);
            if (row.CanCheck) legacyExpired.Add(key);
            expiredNames.UnionWith(row.Names);
            if (!row.Worth) continue;
            erase.Add(new ViewerRef(ViewerData.YouTube, row.NameOnly ? "" : row.Id, row.Names.FirstOrDefault() ?? ""));
            if (isGone) missing++;
            else if (isInactive) inactive++;
            else late++;
        }

        // A new viewer can arrive between the snapshot and the store visits. Only erase known expired rows.
        expiredNames.ExceptWith(keptNames);
        legacyExpired.ExceptWith(rows.Keys.Where(id => !expired.Contains(id)));
        var result = expired.Count == 0 ? null : viewers.ForgetYouTube(erase, v =>
            (v.UserId.Length == 0 ? expiredNames.Contains(v.UserName) : expired.Contains(v.UserId)
                || (v.UserId.StartsWith("uc", StringComparison.Ordinal) && legacyExpired.Contains(v.UserId))) && !viewers.SeenSince(v, started));
        if (result?.Incomplete == true)
        {
            kept.AddRange(rows.Values.Where(r => r.Worth && expired.Contains(r.Id)));
            return kept;
        }
        lock (_gate)
        {
            _data.ErasedInactive += inactive;
            _data.ErasedGone += missing;
            _data.ErasedNotChecked += late;
            if (erase.Count > 0) _data.LastErased = now;
            if (rows.Count > 0 || _data.Viewers.Count > 0 || (_file is not null && File.Exists(_file.FilePath))) Save();
        }
        if (erase.Count > 0)
            _log.Info("Users", $"Erased {erase.Count} YouTube viewer(s): {inactive} not active for {Months} month(s), {missing} whose channel is gone, "
                + $"{late} that could not be checked with YouTube within {ViewerData.YouTubeRetentionDays} days");
        else if (result?.Total > 0)
            _log.Info("Users", $"Forgot YouTube viewers not seen for {ViewerData.YouTubeRetentionDays} days ({result.Total} record(s))");
        return kept;
    }

    // ---------------------------------------------------------------- what the streamer sees

    private void Report(List<Row> kept, DateTimeOffset now, string? problem)
    {
        var next = KeepInactive ? Checkable(kept, now) : [];
        var lead = TimeSpan.FromDays(LeadFor(next.Count));
        var waiting = next.Count(r => r.Expires - lead <= now);
        DateTimeOffset? from = waiting == 0 ? null : next[0].Dates?.GraceUntil is { } grace && grace > next[0].Expires ? grace : next[0].Expires;
        problem ??= waiting > 0 ? _lookup() is { } lookup ? lookup.WhyNot() : YouTubeChannelChecker.NoYouTube : null;
        if (waiting > 0 && from <= now) problem ??= "Cuebot reached its own daily limit for these checks.";
        YouTubeKeepStatus status;
        var warn = false;
        lock (_gate)
        {
            status = _status = new YouTubeKeepStatus
            {
                Known = true, Kept = kept.Count, Waiting = waiting, ErasedFrom = from, Problem = waiting > 0 ? problem : null,
                NextRefresh = next.Count == 0 ? null : next[0].Expires - lead < now ? now : next[0].Expires - lead,
                ErasedInactive = _data.ErasedInactive, ErasedGone = _data.ErasedGone, ErasedNotChecked = _data.ErasedNotChecked, LastErased = _data.LastErased,
            };
            // Not signed in needs the streamer; a used-up quota comes back by itself, so that is only said when time is short.
            var signedOut = waiting > 0 && _lookup()?.IsSignedIn != true;
            if (status.Problem is not null && (signedOut || from - now < Grace) && (_lastWarning is not { } last || (now - last).Duration() >= TimeSpan.FromDays(1)))
            {
                _lastWarning = now;
                warn = true;
            }
        }
        if (warn) _log.Warn("Users", YouTubeKeepText.Warning(status));
    }

    // ---------------------------------------------------------------- forgetting

    string IViewerDataStore.Name => "YouTube check dates";

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var known = _data.Viewers.Keys.Where(k => match(new ViewerRef(ViewerData.YouTube, k, YouTubeChannelChecker.IsChannelId(k) ? "" : k))).ToArray();
            foreach (var key in known) _data.Viewers.Remove(key);
            if (known.Length > 0) Save();
            return known.Length;
        }
    }

    private static DateTimeOffset? Newest(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null || a >= b ? a : b;

    private void Save()
    {
        if (_data.Version == 1) _file?.ScheduleSave();
    }
}
