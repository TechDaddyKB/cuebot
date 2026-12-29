using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Extras;

/// <summary>Scheduled resets: which day, only once, only after a yes, and never without a backup.</summary>
public sealed class PointsResetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-reset-").FullName;
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly LocalClock _clock = new();
    private readonly UserVariables _vars;
    private readonly List<long> _backups = [];
    private JsonFile<PointsSettings> _file;
    private PointsService _points;
    private bool _backupFails;

    public PointsResetTests()
    {
        _bus = new EventBus(_log);
        _vars = new UserVariables(null, _log, _clock);
        (_file, _points) = Open();
        _points.Set("Twitch", "1", "Alice", 100);
    }

    public void Dispose()
    {
        _points.Dispose();
        _file.Dispose();
        _vars.Dispose();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A computer in Amsterdam: summer time starts on 2026-03-29 and ends on 2026-10-25.</summary>
    private sealed class LocalClock : TimeProvider
    {
        private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(1), "test", "test", "test summer",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday)),
        ]);
        public DateTimeOffset Now { get; private set; } = new(2026, 1, 5, 11, 0, 0, TimeSpan.Zero);   // a Monday
        public override DateTimeOffset GetUtcNow() => Now;
        public bool Abroad { get; set; }
        public override TimeZoneInfo LocalTimeZone => Abroad ? TimeZoneInfo.Utc : Zone;
        public void Set(int year, int month, int day, int hour = 12, int minute = 0)
        {
            var local = new DateTime(year, month, day, hour, minute, 0);
            Now = new(local, Zone.GetUtcOffset(local));
        }
        public void Advance(TimeSpan time) => Now += time;
    }

    private (JsonFile<PointsSettings>, PointsService) Open()
    {
        var file = new JsonFile<PointsSettings>(Path.Combine(_dir, "points.json"), _log);
        return (file, new PointsService(_vars, file, _bus, _log, time: _clock)
        {
            BackupBeforeReset = () =>
            {
                if (_backupFails) throw new IOException("disk full");
                _backups.Add(ToLong("Twitch", "1"));
                return "backup.zip";
            },
        });
    }

    private long ToLong(string platform, string id) => _vars.Get(platform, id, "points") is { } v ? Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture) : 0;

    private void Restart()
    {
        _points.Dispose();
        _file.Dispose();
        (_file, _points) = Open();
    }

    private async Task<long> TickAsync()
    {
        _points.Tick(_clock.Now);
        await _points.ResetDone;
        return _points.Get("Twitch", "1");
    }

    private static DateOnly Day(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(PointsResetEvery.Day, null, "2026-01-05", "2026-01-06")]
    [InlineData(PointsResetEvery.Week, null, "2026-01-05", "2026-01-12")]
    [InlineData(PointsResetEvery.Week, "2026-01-07", "2026-01-05", "2026-01-07")]   // not before the first one
    [InlineData(PointsResetEvery.Week, "2025-12-31", "2026-01-05", "2026-01-07")]   // Wednesdays
    [InlineData(PointsResetEvery.Week, "2025-12-31", "2026-01-07", "2026-01-14")]
    [InlineData(PointsResetEvery.Month, "2026-01-31", "2026-01-31", "2026-02-28")]
    [InlineData(PointsResetEvery.Month, "2026-01-31", "2026-02-28", "2026-03-31")]
    [InlineData(PointsResetEvery.Month, "2025-06-20", "2026-01-05", "2026-01-20")]
    [InlineData(PointsResetEvery.Month, "2025-06-20", "2026-12-24", "2027-01-20")]
    [InlineData(PointsResetEvery.Year, "2024-02-29", "2026-01-05", "2026-02-28")]
    [InlineData(PointsResetEvery.Year, "2024-02-29", "2027-03-01", "2028-02-29")]
    [InlineData(PointsResetEvery.Never, "2026-01-06", "2026-01-05", null)]
    [InlineData(PointsResetEvery.Never, null, "2026-01-05", null)]
    public void The_next_day_follows_from_the_last_one(PointsResetEvery every, string? first, string last, string? next) =>
        Assert.Equal(next is null ? null : Day(next), new PointsReset { Every = every, First = first is null ? null : Day(first) }.NextAfter(Day(last)));

    [Fact]
    public async Task A_reset_waits_until_an_import_is_done()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        await TickAsync();
        _clock.Set(2026, 1, 6, 0, 1);
        using (_points.HoldEarning(["points"])) Assert.Equal(100, await TickAsync());
        Assert.Equal(0, await TickAsync());
    }

    [Fact]
    public async Task A_reset_runs_at_midnight_here_with_a_backup_and_no_rank_or_variable_triggers()
    {
        _points.UpdateSettings(s => s.Ranks = [new("Bronze", 50)]);
        _points.AddCurrency("gems");
        _points.Set("Twitch", "1", "Alice", 7, "gems");
        var down = new EventRecorder(_bus, PointsEvents.RankDown);
        var each = 0;
        _vars.Changed += _ => each++;
        _points.ScheduleReset(null, PointsResetEvery.Day);
        Assert.Equal(100, await TickAsync());
        _clock.Set(2026, 1, 5, 23, 59);
        Assert.Equal(100, await TickAsync());
        _clock.Set(2026, 1, 6, 0, 0);
        Assert.Equal(0, await TickAsync());
        Assert.Equal([100L], _backups);
        Assert.Equal(7, _points.Get("Twitch", "1", "gems"));
        Assert.Empty(down.Events);
        Assert.Equal(0, each);
        _points.Set("Twitch", "1", "Alice", 5);
        _clock.Set(2026, 1, 6, 23, 59);
        Assert.Equal(5, await TickAsync());
        Assert.Equal(Day("2026-01-07"), _points.Settings.Reset!.Next);
    }

    [Fact]
    public async Task Missed_resets_run_once_after_sleep_or_a_restart()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _clock.Set(2026, 1, 25);   // asleep for weeks
        Assert.Equal(0, await TickAsync());
        _points.Set("Twitch", "1", "Alice", 40);
        Assert.Equal(40, await TickAsync());
        Restart();
        Assert.Equal(40, await TickAsync());
        _clock.Set(2026, 2, 20);   // closed meanwhile
        Restart();
        Assert.Equal(0, await TickAsync());
        _points.Set("Twitch", "1", "Alice", 3);
        Restart();
        Assert.Equal(3, await TickAsync());
        Assert.Equal([100L, 40L], _backups);
    }

    [Theory]
    [InlineData(3, 29)]    // 23 hours
    [InlineData(10, 25)]   // 25 hours
    public async Task A_day_with_a_clock_change_has_one_reset(int month, int day)
    {
        _clock.Set(2026, month, day - 1);
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _clock.Set(2026, month, day - 1, 23, 30);
        for (var i = 0; i < 26 * 4; i++)   // every quarter of an hour, to after the next midnight
        {
            _points.Set("Twitch", "1", "Alice", 100);
            await TickAsync();
            _clock.Advance(TimeSpan.FromMinutes(15));
        }
        Assert.Equal(2, _backups.Count);   // the midnight before and the one after
    }

    [Fact]
    public async Task Putting_the_clock_back_neither_repeats_nor_adds_a_reset()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _clock.Set(2026, 1, 6);
        Assert.Equal(0, await TickAsync());
        _points.Set("Twitch", "1", "Alice", 9);
        _clock.Set(2026, 1, 5);
        Assert.Equal(9, await TickAsync());
        _clock.Set(2020, 1, 1);   // an empty clock battery
        Assert.Equal(9, await TickAsync());
        _clock.Set(2026, 1, 6, 13);
        Assert.Equal(9, await TickAsync());
        _clock.Set(2026, 1, 7);
        Assert.Equal(0, await TickAsync());
    }

    [Fact]
    public async Task Nothing_is_reset_without_a_backup_and_it_is_tried_again()
    {
        _points.ScheduleReset(null, PointsResetEvery.Week);
        _clock.Set(2026, 1, 12);
        _backupFails = true;
        Assert.Equal(100, await TickAsync());
        _backupFails = false;
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(100, await TickAsync());
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, await TickAsync());

        _points.Set("Twitch", "1", "Alice", 8);
        _points.BackupBeforeReset = null;
        _clock.Set(2026, 1, 19);
        Assert.Equal(8, await TickAsync());
    }

    [Fact]
    public async Task Turning_it_off_while_the_backup_is_made_keeps_the_balances()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _points.BackupBeforeReset = () =>
        {
            _points.ScheduleReset(null, PointsResetEvery.Never);
            return "backup.zip";
        };
        _clock.Set(2026, 1, 6);
        Assert.Equal(100, await TickAsync());
        Assert.Null(_points.Settings.Reset);
    }

    [Fact]
    public async Task A_schedule_nobody_confirmed_does_nothing_and_a_late_yes_starts_from_today()
    {
        var made = _points.CreateCurrency(ImportedRules());
        _points.Set("Twitch", "1", "Alice", 70, made.VariableName);
        _clock.Set(2027, 6, 1);
        await TickAsync();
        Assert.Equal(70, _points.Get("Twitch", "1", "gems"));
        Assert.Null(_points.GetCurrency("gems")!.Reset!.Next);
        _points.ScheduleReset("gems", PointsResetEvery.Month, Day("2025-06-20"));
        await TickAsync();
        Assert.Equal(70, _points.Get("Twitch", "1", "gems"));
        Assert.Equal(Day("2027-06-20"), _points.GetCurrency("gems")!.Reset!.Next);
        Assert.Empty(_backups);
    }

    [Fact]
    public async Task A_copied_profile_needs_its_own_confirmation()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _file.Flush();
        var copy = Directory.CreateDirectory(Path.Combine(_dir, "copy"));
        foreach (var path in Directory.GetFiles(_dir)) File.Copy(path, Path.Combine(copy.FullName, Path.GetFileName(path)));
        _clock.Set(2026, 1, 6);
        using var file = new JsonFile<PointsSettings>(Path.Combine(copy.FullName, "points.json"), _log);
        using var other = new PointsService(_vars, file, _bus, _log, time: _clock) { BackupBeforeReset = () => "copy.zip" };
        other.Tick(_clock.Now);
        await other.ResetDone;
        Assert.False(other.Settings.Reset!.Confirmed);
        Assert.Equal(100, other.Get("Twitch", "1"));
        Assert.Equal(0, await TickAsync());
    }

    [Fact]
    public async Task Restoring_an_old_schedule_or_changing_the_balance_variable_needs_another_yes()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _file.Flush();
        var earlier = File.ReadAllText(_file.FilePath);
        _clock.Set(2026, 1, 6);
        Assert.Equal(0, await TickAsync());
        _points.Set("Twitch", "1", "Alice", 100);
        File.WriteAllText(_file.FilePath, earlier);
        Restart();
        Assert.Equal(100, await TickAsync());
        Assert.False(_points.Settings.Reset!.Confirmed);
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _points.UpdateSettings(s => s.VariableName = "other");
        Assert.False(_points.Settings.Reset!.Confirmed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_zone_or_a_clock_a_year_ahead_does_not_clear_points(bool zone)
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _clock.Abroad = zone;
        _clock.Set(zone ? 2026 : 2027, 1, 6);
        Assert.Equal(100, await TickAsync());
        Assert.Empty(_backups);
    }

    [Fact]
    public async Task Earnings_during_a_backup_are_never_deleted_from_under_it()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _points.BackupBeforeReset = () =>
        {
            _points.Add("Twitch", "1", "Alice", 5);
            _points.Add("Kick", "new", "New", 7);
            return "before.zip";
        };
        _clock.Set(2026, 1, 6);
        Assert.Equal(105, await TickAsync());
        Assert.Equal(7, _points.Get("Kick", "new"));
    }

    [Fact]
    public async Task A_failed_date_write_keeps_the_points()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        _file.Flush();
        var obstacle = _file.FilePath + ".tmp";
        _points.BackupBeforeReset = () => { Directory.CreateDirectory(obstacle); return "before.zip"; };
        _clock.Set(2026, 1, 6);
        try { Assert.Equal(100, await TickAsync()); }
        finally { Directory.Delete(obstacle); }
    }

    [Fact]
    public async Task A_late_refund_cannot_revive_a_reset_balance_after_new_earnings()
    {
        _points.ScheduleReset(null, PointsResetEvery.Day);
        var bill = new PointsService.CommandCharges(_points);
        Assert.Null(bill.Check("Twitch", "1", "Alice", null, 25, true));
        var receipt = _points.WithCommandCharges(bill.Commit);
        receipt.Notify();
        _clock.Set(2026, 1, 6);
        Assert.Equal(0, await TickAsync());
        _points.Add("Twitch", "1", "Alice", 5);
        receipt.Refund();
        Assert.Equal(5, _points.Get("Twitch", "1"));
    }

    [Fact]
    public async Task A_monthly_schedule_started_on_the_31st_recovers_after_February()
    {
        _clock.Set(2026, 1, 31);
        _points.ScheduleReset(null, PointsResetEvery.Month);
        _clock.Set(2026, 2, 28);
        Assert.Equal(0, await TickAsync());
        Assert.Equal(Day("2026-03-31"), _points.Settings.Reset!.Next);
    }

    [Fact]
    public async Task A_stale_file_is_not_a_backup_if_the_current_balances_cannot_be_saved()
    {
        var paths = new AppPaths(Path.Combine(_dir, "profile"));
        using var vars = new UserVariables(paths, _log, _clock);
        using var points = new PointsService(vars, null, _bus, _log, time: _clock);
        var called = false;
        points.BackupBeforeReset = () => { called = true; return "old.zip"; };
        points.ScheduleReset(null, PointsResetEvery.Day);
        points.Set("twitch", "1", "Alice", 10);
        vars.Flush();
        var obstacle = paths.File(UserVariables.FileName + ".tmp");
        Directory.CreateDirectory(obstacle);
        try
        {
            points.Add("twitch", "1", "Alice", 20);
            _clock.Set(2026, 1, 6);
            points.Tick(_clock.Now);
            await points.ResetDone;
            Assert.False(called);
            Assert.Equal(30, points.Get("twitch", "1"));
        }
        finally { Directory.Delete(obstacle); }
    }

    [Fact]
    public async Task Both_linked_shares_reset_once_and_the_date_is_already_safe_on_disk()
    {
        var links = new AccountLinks(null, _log, _clock);
        links.Link(new("twitch", "1", "Alice"), new("kick", "2", "Al"));
        using var service = new PointsService(_vars, _file, _bus, _log, time: _clock, links: links);
        service.Add("kick", "2", "Al", 8);
        service.ScheduleReset(null, PointsResetEvery.Day);
        service.BackupBeforeReset = () => { _backups.Add(service.Get("kick", "2")); return "before.zip"; };
        DateOnly? saved = null;
        _vars.BulkChanged += () =>
        {
            using var file = new JsonFile<PointsSettings>(_file.FilePath, _log);
            saved = file.Value.Reset!.Last;
        };
        _clock.Set(2026, 1, 6);
        service.Tick(_clock.Now);
        service.Tick(_clock.Now);
        await service.ResetDone;
        Assert.Equal([108L], _backups);
        Assert.Equal(service.Today, saved);
        Assert.Equal(0, service.Get("kick", "2"));
        service.Add("twitch", "1", "Alice", 6);
        Restart();
        Assert.Equal(6, await TickAsync());
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("close")]
    [InlineData("rename")]
    public async Task A_reset_stays_with_the_same_balance_during_a_profile_edit(string edit)
    {
        _points.AddCurrency("stars");
        _points.Set("twitch", "1", "Alice", 21, "stars");
        _points.ScheduleReset("stars", PointsResetEvery.Day);
        _points.BackupBeforeReset = () =>
        {
            if (edit == "remove") _points.RemoveCurrency("stars");
            if (edit == "close") _points.Dispose();
            if (edit == "rename") _points.UpdateCurrency("stars", c => c.Name = "Tokens");
            return "before.zip";
        };
        _clock.Set(2026, 1, 6);
        Assert.Equal(100, await TickAsync());
        if (edit == "rename") Assert.Equal(0, _points.Get("twitch", "1", "Tokens"));
        else Assert.Equal(21L, _vars.Get("twitch", "1", "stars"));
    }

    private static PointsCurrency ImportedRules()
    {
        var rules = PointsCurrency.Blank(" gems ");
        rules.PresentAmount = 5;
        rules.PresentIntervalMinutes = 10;
        rules.ActiveMinutes = 15;
        rules.GroupExtras = new() { ["@Followers"] = 1, ["Regulars"] = 2 };
        rules.Ranks = [new("Gold", 100), new("Bronze", 10)];
        rules.Reset = new() { Every = PointsResetEvery.Month, First = Day("2025-06-20"), Last = Day("2025-06-20"), Confirmed = true };
        return rules;
    }

    [Fact]
    public void An_import_creates_a_currency_with_its_rules_quietly()
    {
        _vars.Set("Twitch", "1", "Alice", "gems", 50L, persist: true);
        var events = new EventRecorder(_bus, PointsEvents.RankUp);
        var made = _points.CreateCurrency(ImportedRules());
        Assert.Equal(("gems", "gems", 5L, 10, 15, 0L, 0L), (made.Name, made.VariableName, made.PresentAmount, made.PresentIntervalMinutes,
            made.ActiveMinutes, made.MessageAmount, made.FollowBonus));
        Assert.Equal(["Bronze", "Gold"], made.Ranks!.Select(r => r.Name));
        Assert.Equal((false, null), (made.Reset!.Confirmed, made.Reset.Last));
        Assert.Equal(("Bronze", 50L), (_points.GetRank("Twitch", "1", "gems").Rank!.Name, _points.GetRank("Twitch", "1", "gems").ToNext));
        Assert.Empty(events.Events);
        Assert.Throws<InvalidOperationException>(() => _points.CreateCurrency(ImportedRules()));
        Assert.Throws<InvalidOperationException>(() => _points.CreateCurrency(PointsCurrency.Blank(" ")));
        var twice = PointsCurrency.Blank("stars");
        twice.Ranks = [new("A", 1), new("a", 2)];
        Assert.Throws<InvalidOperationException>(() => _points.CreateCurrency(twice));
        Assert.Equal(["points", "gems"], _points.CurrencyNames);
        Restart();
        Assert.Equal(2, _points.GetCurrency("gems")!.Ranks!.Count);
    }
}
