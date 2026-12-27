using Cuebot.Core.Storage;

namespace Cuebot.Core.Points;

/// <summary>Resets on a schedule (<see cref="PointsCurrency.Reset"/>).</summary>
public sealed partial class PointsService
{
    private static readonly TimeSpan ResetRetry = TimeSpan.FromMinutes(10);
    private DateTimeOffset? _resetFailed;
    private bool _resetting;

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
        var today = Today;
        UpdateCurrency(currency, c => c.Reset = every == PointsResetEvery.Never ? null : new PointsReset
        {
            Every = every, First = first ?? new PointsReset { Every = every }.NextAfter(today), Last = today, Confirmed = true,
        });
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
            if (_resetting || _disposed) return;
            var due = All(_settings).Where(c => IsDue(c, today)).Select(c => c.VariableName).ToArray();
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
            var backup = "";
            if (variables.Any(v => _vars.ValuesOf(v).Count > 0))
            {
                _vars.Flush();
                _file?.Flush();
                backup = (BackupBeforeReset ?? throw new InvalidOperationException("Backups are not available"))();
            }
            foreach (var variable in variables)
            {
                string name;
                int removed;
                lock (_gate)
                {
                    // Turned off, changed or closed while the backup was made.
                    if (_disposed || Find(variable) is not { } c || !IsDue(c, today)) continue;
                    name = c.Name;
                    removed = _vars.DeleteMany(c.VariableName);
                    c.Reset!.Last = today;
                }
                // Balances first: if Cuebot stops in between, the reset runs again at once instead of being lost.
                _vars.Flush();
                lock (_gate) _file?.ScheduleSave();
                _file?.Flush();
                _log.Info("Points", $"Scheduled reset of {removed} {name} balance(s)" + (backup.Length > 0 ? $"; they are in the backup {backup}" : ""));
                Changed?.Invoke(new PointsChange("", "", "", 0, 0, "reset", name));
            }
            lock (_gate) _resetFailed = null;
        }
        catch (Exception ex)
        {
            lock (_gate) _resetFailed = now;
            _log.Error("Points", "The scheduled reset did not run, because no backup could be made. Nothing was changed; trying again in 10 minutes", ex);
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
}
