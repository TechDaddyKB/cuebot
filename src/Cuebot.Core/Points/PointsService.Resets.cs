using Cuebot.Core.Storage;

namespace Cuebot.Core.Points;

/// <summary>Resets on a schedule (<see cref="PointsCurrency.Reset"/>).</summary>
public sealed partial class PointsService
{
    private static readonly TimeSpan ResetRetry = TimeSpan.FromMinutes(10);
    private DateTimeOffset? _resetFailed;
    private bool _resetting;
    private readonly Dictionary<string, long> _resetGeneration = new(StringComparer.OrdinalIgnoreCase);
    internal event Action<HashSet<string>>? CollectRefundableCurrencies;

    // Collect outside the points lock. Each store can call Points while holding its own lock.
    private HashSet<string> HeldCurrencies()
    {
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectRefundableCurrencies?.Invoke(held);
        lock (_gate)
            return held.Select(name => Find(name)?.VariableName).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Makes a backup that holds every balance and returns its name; throws when it cannot. Set by the app. Without it, or
    /// when it throws, nothing is reset and Cuebot tries again ten minutes later.
    /// </summary>
    public Func<string>? BackupBeforeReset { get; set; }

    /// <summary>The reset that is running, for tests.</summary>
    internal Task ResetDone { get; private set; } = Task.CompletedTask;

    /// <summary>Today on this computer's calendar, which schedules count in.</summary>
    public DateOnly Today => LocalDate(_time.GetUtcNow());

    /// <summary>
    /// Turns the schedule on, as confirmed by the streamer, or off with <see cref="PointsResetEvery.Never"/>. It counts from
    /// today: the first reset is on <paramref name="first"/>, or a whole day, week, month or year from now, never at once.
    /// A first day that has passed only says on which weekday or date the resets fall.
    /// </summary>
    /// <exception cref="InvalidOperationException">Unknown currency.</exception>
    public void ScheduleReset(string? currency, PointsResetEvery every, DateOnly? first = null)
    {
        if (!Enum.IsDefined(every)) throw new InvalidOperationException("Unknown reset schedule.");
        var today = Today;
        lock (_gate)
        {
            if (every == PointsResetEvery.Never)
            {
                UpdateCurrency(currency, c => c.Reset = null);
                return;
            }
            CheckCalendar(today, checkpoint: false);
            var key = Resolve(currency).VariableName;
            UpdateSettings(s => All(s).First(c => c.VariableName == key).Reset = new PointsReset
            {
                // Keep the original day, even when the next month is shorter.
                Every = every, First = first ?? today, Last = today, Confirmed = true,
            }, confirmReset: true);
            try { SavePermission(today); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Resolve(key).Reset!.Confirmed = false;
                _file?.ScheduleSave();
                throw new InvalidOperationException("Could not save the reset schedule. Check your disk space and try again.", ex);
            }
        }
    }

    private DateOnly LocalDate(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, _time.LocalTimeZone).DateTime);

    /// <summary>
    /// However many days were missed, a currency is reset once. A clock that jumped back waits until its date passes the
    /// last reset again, so correcting the clock never resets twice.
    /// </summary>
    private void CheckResets(DateTimeOffset now)
    {
        var today = LocalDate(now);
        lock (_gate)
        {
            if (_resetting || _disposed || !All(_settings).Any(c => c.Reset?.Confirmed == true)) return;
            try { CheckCalendar(today); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Error("Points", "Could not check the reset schedule", ex);
                return;
            }
            var due = All(_settings).Where(c => IsDue(c, today) && !_held.Contains(c.VariableName)).Select(c => c.VariableName).ToArray();
            if (due.Length == 0 || _resetFailed is { } failed && (now - failed).Duration() < ResetRetry) return;
            _resetting = true;
            // The backup can take a while: timers and chat go on meanwhile.
            ResetDone = Task.Run(() => RunResets(due, now, today));
        }
    }

    private static bool IsDue(PointsCurrency c, DateOnly today) => c.Reset?.Next is { } next && next <= today;

    private void RunResets(IReadOnlyList<string> variables, DateTimeOffset now, DateOnly today)
    {
        try
        {
            var held = HeldCurrencies();
            var snapshots = variables.Where(v => !held.Contains(v))
                .ToDictionary(v => v, _vars.BeforeReset);
            var backup = "";
            if (snapshots.Values.Any(s => s.Any))
            {
                _vars.FlushChecked();
                if (_file?.TrySave() is { } error) throw new IOException("Could not save the points settings.", error);
                backup = (BackupBeforeReset ?? throw new InvalidOperationException("Backups are not available"))();
                if (string.IsNullOrWhiteSpace(backup)) throw new IOException("No backup was made.");
            }
            held = HeldCurrencies();
            foreach (var (variable, snapshot) in snapshots)
            {
                string name;
                int removed;
                lock (_gate)
                {
                    if (_disposed || Today != today || _zone != _time.LocalTimeZone.Id ||
                        Find(variable) is not { } c || c.VariableName != variable || !IsDue(c, today) ||
                        held.Contains(variable) || _held.Contains(variable)) continue;
                    name = c.Name;
                    removed = _vars.Locked(() =>
                    {
                        if (!snapshot.Unchanged() || _vars.Bets.Any(b => b.Variable == variable)) return -1;
                        // Commit the date first. A crash can skip this reset, never repeat it on fresh earnings.
                        var previous = c.Reset!.Last;
                        c.Reset.Last = today;
                        try
                        {
                            _file?.ScheduleSave();
                            if (_file?.TrySave() is { } failure) throw new IOException("Could not save the reset date.", failure);
                            SavePermission(today);
                        }
                        catch
                        {
                            c.Reset.Last = previous;
                            _file?.ScheduleSave();
                            throw;
                        }
                        _resetGeneration[variable] = _resetGeneration.GetValueOrDefault(variable) + 1;
                        return _vars.DeleteMany(variable);
                    });
                }
                if (removed < 0)
                {
                    _log.Warn("Points", "Balances changed during backup. The reset will wait for a fresh backup.");
                    lock (_gate) _resetFailed = now;
                    return;
                }
                if (removed > 0) _vars.NotifyReset();
                _vars.FlushChecked();
                _log.Info("Points", $"Scheduled reset of {removed} {name} balance(s)" + (backup.Length > 0 ? $"; they are in the backup {backup}" : ""));
                Changed?.Invoke(new PointsChange("", "", "", 0, 0, "reset", name));
            }
            lock (_gate) _resetFailed = null;
        }
        catch (Exception ex)
        {
            lock (_gate) _resetFailed = now;
            _log.Error("Points", "The scheduled reset could not finish. Check backups and disk space. Pending resets retry in 10 minutes.", ex);
        }
        finally
        {
            lock (_gate) _resetting = false;
        }
    }

    /// <summary>
    /// Adds a currency with all its rules in one go, for whoever brings one over from another program. Start from
    /// <see cref="PointsCurrency.Blank"/> (nothing earns) and fill in what the source had:
    /// <list type="bullet">
    /// <item>its amount and minutes for watching: <see cref="PointsCurrency.PresentAmount"/> and <see cref="PointsCurrency.PresentIntervalMinutes"/>
    /// (Cuebot counts the minutes for everybody together, not from each viewer's total);</item>
    /// <item>the minutes somebody may be silent: <see cref="PointsCurrency.ActiveMinutes"/>;</item>
    /// <item>extra per role, of which only the highest counts: <see cref="PointsCurrency.GroupExtras"/> under "@Followers",
    /// "@Subscribers", "@Moderators" or a user group's name;</item>
    /// <item>one-time bonuses: <see cref="PointsCurrency.FollowBonus"/>, <see cref="PointsCurrency.SubscriptionBonus"/>, <see cref="PointsCurrency.RaidBonus"/>;</item>
    /// <item>the most a viewer can hold: <see cref="PointsCurrency.MaxBalance"/>, 0 for no limit;</item>
    /// <item>ranks, in any order: <see cref="PointsCurrency.Ranks"/>;</item>
    /// <item>a schedule: <see cref="PointsCurrency.Reset"/> with Every and First. It arrives turned off, whatever Confirmed and
    /// Last say, and the Points page asks the streamer (<see cref="ScheduleReset"/>).</item>
    /// </list>
    /// No balance changes and no trigger runs, also when the variable already holds balances. Returns a copy as it was saved.
    /// Call <see cref="UpdateCurrency"/> with its VariableName to change it later.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// No name, a name or variable another currency uses, or ranks without their own name and amount. Nothing was added.
    /// </exception>
    public PointsCurrency CreateCurrency(PointsCurrency rules)
    {
        var currency = Json.Clone(rules);
        currency.Name = currency.Name?.Trim() ?? "";
        if (currency.Name.Length == 0) throw new InvalidOperationException("A currency needs a name");
        currency.VariableName = string.IsNullOrWhiteSpace(currency.VariableName) ? VariableNameFor(currency.Name) : currency.VariableName.Trim();
        if (currency.Reset is { } reset) (reset.Confirmed, reset.Last) = (false, null);
        UpdateSettings(s => s.Currencies.Add(currency));
        return GetCurrency(currency.VariableName)!;
    }

    internal Exception? TrySave() => _file?.TrySave();

    /// <summary>
    /// Adds, replaces (by <see cref="PointsCurrency.Imported"/>) and removes (null) imported currencies in one save, by the
    /// rules of <see cref="CreateCurrency"/>. What the streamer set for single viewers stays, and balances are not touched.
    /// </summary>
    /// <param name="check">Looks at the currencies as they are, and throws when they are not as expected.</param>
    internal void ChangeImported(IReadOnlyDictionary<Guid, PointsCurrency?> changes, Action<IReadOnlyList<PointsCurrency>> check) => UpdateSettings(s =>
    {
        check(s.Currencies);
        foreach (var (id, currency) in changes)
        {
            var at = s.Currencies.FindIndex(c => c.Imported?.Id == id);
            if (currency is null)
            {
                if (at >= 0) s.Currencies.RemoveAt(at);
                continue;
            }
            if (at < 0)
            {
                if (currency.Reset is { } reset) (reset.Confirmed, reset.Last) = (false, null);
                s.Currencies.Add(currency);
                continue;
            }
            (currency.UserMultipliers, currency.IgnoredUsers) = (s.Currencies[at].UserMultipliers, s.Currencies[at].IgnoredUsers);
            s.Currencies[at] = currency;
        }
    });
}
