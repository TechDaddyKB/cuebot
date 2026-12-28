using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Variables;

/// <summary>When viewer variables (points among them) reach the disk.</summary>
public sealed class UserVariablesSavingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cuebot-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public UserVariablesSavingTests() => _paths = new AppPaths(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Viewer_files_with_comments_and_trailing_commas_still_load()
    {
        File.WriteAllText(_paths.File(UserVariables.FileName), """
            { /* viewer */ "users": [{"platform":"kick","userId":"7","variables":{"coins":54,}},], }
            """);
        using var users = new UserVariables(_paths, new AppLog(), new ManualClock());
        Assert.Equal(54L, users.Get("kick", "7", "coins"));
    }

    [Fact]
    public void Watch_time_snapshots_keep_fractional_seconds_and_offset_escaping()
    {
        var path = _paths.File(WatchTimeStore.FileName);
        using var file = new JsonFile<WatchTimeFile>(path, new AppLog());
        var snapshot = new WatchTimeFile
        {
            Revision = 27,
            Viewers = [new("twitch", "9", "漢字+", 10, DateTimeOffset.UnixEpoch.AddTicks(1234000).ToOffset(TimeSpan.FromHours(5.5))) { OfflineMinutes = 3 },
                new("kick", "1", "a", 20, DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(-4)))],
        };
        file.SaveSnapshot(snapshot);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(SecretJson.Serialize(snapshot, path)), File.ReadAllBytes(path));
    }

    [Fact]
    public void A_viewer_snapshot_is_byte_for_byte_the_same_as_the_secret_writer()
    {
        using var users = new UserVariables(_paths, new AppLog(), new ManualClock());
        object?[] values = [true, null, 1.250m, -9L, 1.7e-20, "a\n<&🌼\"%$~", "00007"];
        for (var i = 0; i < values.Length; i++)
            users.Set("Kick", "7", "e🌱", "v" + i, values[i], persist: true);
        users.FlushChecked();
        var file = _paths.File(UserVariables.FileName);
        var snapshot = new UserVariablesDocument
        {
            Users = [new() { Platform = "kick", UserId = "7", UserName = "e🌱", LastWrite = DateTimeOffset.UnixEpoch,
                Variables = values.Select((v, i) => ("v" + i, v)).ToDictionary(p => p.Item1, p => p.v) }],
        };
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(SecretJson.Serialize(snapshot, file)), File.ReadAllBytes(file));
    }

    [Fact]
    public void Open_bets_keep_the_fast_way_of_saving_and_the_same_file()
    {
        var path = _paths.File(UserVariables.FileName);
        var snapshot = new UserVariablesDocument
        {
            OpenBets = [new(Guid.NewGuid(), "twitch", "7", "coins", 40)],
            RecentGameMessages = new() { ["twitch:Abc+1"] = DateTimeOffset.UnixEpoch.AddTicks(1234000).ToOffset(TimeSpan.FromHours(2)) },
            Users = [new() { Platform = "twitch", UserId = "7", UserName = "ann", LastWrite = DateTimeOffset.UnixEpoch, Variables = new() { ["coins"] = 60L } }],
        };
        Assert.True(SecretJson.CanStream(snapshot, path));   // otherwise each save builds a JSON tree of all viewers
        using (var file = new JsonFile<UserVariablesDocument>(path, new AppLog())) file.SaveSnapshot(snapshot);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(SecretJson.Serialize(snapshot, path)), File.ReadAllBytes(path));
        var read = SecretJson.ReadViewers<UserVariablesDocument>(path)!;
        Assert.Equal(snapshot.OpenBets, read.OpenBets);
        Assert.Equal(snapshot.RecentGameMessages, read.RecentGameMessages);
    }

    [Fact]
    public void A_single_change_is_saved_after_a_short_quiet_time()
    {
        var clock = new ManualClock();
        using var users = new UserVariables(_paths, new AppLog(), clock);
        users.Set("twitch", "1", "ann", "points", 5, persist: true);
        clock.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Null(Saved());
        clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal("5", Saved());
    }

    [Fact]
    public void Values_are_exchanged_all_or_none_and_put_back_exactly()
    {
        using var users = new UserVariables(_paths, new AppLog(), new ManualClock());
        users.Set("twitch", "1", "ann", "points", 5, persist: true);
        var (single, bulk) = (0, 0);
        users.Changed += _ => single++;
        users.BulkChanged += () => bulk++;
        var before = users.ExactValues("points");
        var ann = before[ViewerMove.Key("twitch", "1")];
        var wrong = ann with { Value = 6L };
        VariableExchange To(string id, StoredVariable? from, long? to) => new("twitch", id, "someone", "points", from, to is { } v ? new(v, true, default) : null);

        Assert.False(users.Exchange([To("2", null, 9), To("1", wrong, 7)]));
        Assert.Equal(before, users.ExactValues("points"));
        Assert.Equal((0, 0), (single, bulk));
        Assert.True(users.Exchange([To("2", null, 9), To("1", ann, 7)]));
        Assert.Equal((0, 1), (single, bulk));
        Assert.Equal(9L, users.Get("twitch", "2", "points"));

        var now = users.ExactValues("points");
        Assert.True(users.Exchange([To("2", now[ViewerMove.Key("twitch", "2")], null), To("1", now[ViewerMove.Key("twitch", "1")], null) with { After = ann }]));
        Assert.Equal(before, users.ExactValues("points"));
    }

    [Fact]
    public void Steady_changes_are_saved_within_seconds()
    {
        var clock = new ManualClock();
        using var users = new UserVariables(_paths, new AppLog(), clock);
        for (var i = 1; i <= 120; i++)   // twelve seconds, never quiet for long enough
        {
            users.Set("twitch", "1", "ann", "points", i, persist: true);
            clock.Advance(TimeSpan.FromMilliseconds(100));
            if (i >= 50) Assert.InRange(int.Parse(Saved() ?? "0"), i - 50, i);
        }
    }

    [Fact]
    public async Task Changes_made_during_saves_all_reach_the_disk()
    {
        using (var users = new UserVariables(_paths, new AppLog()))
        {
            var writers = Enumerable.Range(0, 4).Select(w => Task.Run(() =>
            {
                for (var i = 0; i < 500; i++) users.Increment("twitch", (i % 50).ToString(), null, "points", 1, persist: true);
            })).ToArray();
            var all = Task.WhenAll(writers);
            while (!all.IsCompleted) users.Flush();
            await all;
        }
        using var reloaded = new UserVariables(_paths, new AppLog());
        Assert.All(Enumerable.Range(0, 50), id => Assert.Equal("40", reloaded.GetText("twitch", id.ToString(), "points")));
    }

    /// <summary>What a restart would read now.</summary>
    private string? Saved()
    {
        var file = _paths.File(UserVariables.FileName);
        if (!File.Exists(file)) return null;
        using var json = new JsonFile<UserVariablesDocument>(file, new AppLog());
        return json.Value.Users.SingleOrDefault()?.Variables["points"]?.ToString();
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _now;
        private readonly List<ManualTimer> _timers = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_now);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan time)
        {
            _now += time.Ticks;
            foreach (var timer in _timers) timer.FireIfDue();
        }

        private sealed class ManualTimer(ManualClock clock, Action fire) : ITimer
        {
            private long? _due;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime.Ticks;
                return true;
            }

            public void FireIfDue()
            {
                if (_due is not { } due || due > clock._now) return;
                _due = null;
                fire();
            }

            public void Dispose() => _due = null;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    [Fact]
    public async Task A_save_during_bulk_changes_keeps_the_complete_batch()
    {
        using var log = new AppLog();
        using (var users = new UserVariables(_paths, log))
        {
            users.Set("twitch", "1", null, "points", 0, true);
            var batch = Enumerable.Range(1, 1000).Select(i => ("twitch",
                i.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)null, (object?)5L)).ToArray();
            await Task.WhenAll(Task.Run(users.Flush), Task.Run(() => users.SetMany("points", batch, true)));
        }
        using var reloaded = new UserVariables(_paths, log);
        Assert.Equal(1000, reloaded.Snapshot().Count);
        Assert.All(reloaded.Snapshot(), v => Assert.Equal("5", v.Text));
    }
}
