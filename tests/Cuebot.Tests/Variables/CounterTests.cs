using System.Globalization;
using System.Text;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Variables;

public sealed class CounterTests : IDisposable
{
    private readonly TempDir _data = new();
    private readonly TempDir _out = new();
    private readonly AppLog _log = new();
    private readonly ManualTimers _time = new();
    private readonly List<string> _warnings = [];

    public CounterTests() => _log.EntryAdded += e => { if (e.Level == LogLevel.Warning) _warnings.Add(e.Message); };

    private GlobalVariables Open() => new(new AppPaths(_data.Path), _log, new TextEnvironment { Log = _log, Clock = _time });

    private string Output(string name = "deaths.txt") => Path.Combine(_out.Path, name);

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Decimals_are_exact_and_written_with_a_point_in_any_language(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            using (var globals = Open())
            {
                globals.SetCounterOptions("km", new CounterOptions(TextFile: Output()));
                globals.Increment("km", 0.1m, persist: true);
                globals.Increment("km", 0.2m, persist: true);
                Assert.Equal("0.3", globals.Get("km"));
            }
            Assert.Equal("0.3", File.ReadAllText(Output()));
            Assert.Contains("\"km\": 0.3", File.ReadAllText(Path.Combine(_data.Path, "globals.json")));
            using var reloaded = Open();
            Assert.Equal(0.3m, reloaded.GetValue("km"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Two_changes_at_once_are_both_counted()
    {
        using var globals = Open();
        globals.SetCounterOptions("n", new CounterOptions(TextFile: Output()));
        Parallel.For(0, 1000, _ => globals.Increment("n", 0.1m, persist: true));
        Assert.Equal(100.0m, globals.GetValue("n"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("100", File.ReadAllText(Output()));
    }

    [Fact]
    public void Only_counters_with_extras_drop_an_integral_sum_s_trailing_zero()
    {
        using var globals = Open();
        globals.SetCounterOptions("counter", new CounterOptions(ResetOnStart: true));
        for (var i = 0; i < 10; i++)
        {
            globals.Increment("counter", 0.1m, persist: true);
            globals.Increment("legacy", 0.1m, persist: true);
        }
        Assert.Equal("1", globals.Get("counter"));
        Assert.Equal("1.0", globals.Get("legacy"));
    }

    [Fact]
    public void A_profile_switch_does_not_reset_the_counter()
    {
        using (var globals = Open())
        {
            globals.SetValue("deaths", 8L, persist: true);
            globals.SetCounterOptions("deaths", new CounterOptions(ResetOnStart: true));
        }
        using var next = new GlobalVariables(new AppPaths(_data.Path) { IsProfileSwitch = true }, _log);
        Assert.Equal(8L, next.GetValue("deaths"));
    }

    [Fact]
    public void A_counter_path_must_be_exclusive_and_cannot_point_to_Cuebot_data()
    {
        using var globals = Open();
        globals.SetCounterOptions("one", new CounterOptions(TextFile: Output()));
        Assert.Throws<ArgumentException>(() => globals.SetCounterOptions("two", new CounterOptions(TextFile: Output())));
        Assert.NotNull(globals.TextFileProblem(Path.Combine(_data.Path, "COMMANDS.JSON")));
        Assert.NotNull(globals.TextFileProblem(Path.Combine(_data.Path, "modlog.db")));
        if (OperatingSystem.IsWindows()) return; // Creating symlinks can require machine privileges.
        var alias = Output("data");
        Directory.CreateSymbolicLink(alias, _data.Path);
        Assert.NotNull(globals.TextFileProblem(Path.Combine(alias, "commands.json")));
        File.CreateSymbolicLink(Output("alias.txt"), Path.Combine(_data.Path, "commands.json"));
        Assert.NotNull(globals.TextFileProblem(Output("alias.txt")));
    }

    [Theory]
    [InlineData("/tmp")]
    [InlineData("/var/tmp")]
    public void Mac_system_links_allow_counter_files_without_allowing_two_paths_to_the_same_file(string folder)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var directory = Directory.CreateDirectory(Path.Combine(folder, $"cuebot-counter-{Guid.NewGuid():N}"));
        try
        {
            using var globals = Open();
            var path = Path.Combine(directory.FullName, "counter.txt");
            globals.SetCounterOptions("counter", new CounterOptions(TextFile: path));
            globals.SetValue("counter", 27L, persist: true);
            _time.Advance(TimeSpan.Zero);
            Assert.Equal("27", File.ReadAllText(path));
            Assert.NotNull(globals.TextFileProblem("/private" + path, "other"));
            Assert.Equal(path, globals.GetCounterOptions("counter").TextFile);
            var link = Path.Combine(directory.FullName, "link.txt");
            File.CreateSymbolicLink(link, path);
            Assert.NotNull(globals.TextFileProblem(link, "other"));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void Mac_rejects_Windows_counter_paths_instead_of_treating_a_share_as_local()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var globals = Open();
        foreach (var path in new[] { @"C:\stream\count.txt", @"\\host\share\count.txt", "//host/share/count.txt" })
            Assert.NotNull(globals.TextFileProblem(path));
    }

    [Fact]
    public void Mac_accented_paths_cannot_use_one_file_for_two_counters()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var path = Output("café.txt");
        var alias = path.Normalize(NormalizationForm.FormD);
        using var globals = Open();
        globals.SetCounterOptions("counter", new CounterOptions(TextFile: path));
        _time.Advance(TimeSpan.Zero);
        Assert.True(File.Exists(alias));
        Assert.NotNull(globals.TextFileProblem(alias, "other"));
        Assert.NotNull(globals.TextFileProblem(Output("CAFÉ.TXT"), "other"));
    }

    [Fact]
    public void A_copied_profile_needs_permission_to_use_its_saved_path()
    {
        using (var globals = Open())
        {
            globals.SetValue("counter", 3L, persist: true);
            globals.SetCounterOptions("counter", new CounterOptions(TextFile: Output()));
        }
        using var imported = new TempDir();
        foreach (var file in new[] { "globals.json", "counters.json" })
            File.Copy(Path.Combine(_data.Path, file), Path.Combine(imported.Path, file));

        File.WriteAllText(Output(), "untouched");
        using var moved = new GlobalVariables(new AppPaths(imported.Path), _log, new TextEnvironment { Log = _log, Clock = _time });
        moved.SetValue("counter", 4L, persist: true);
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("untouched", File.ReadAllText(Output()));
        Assert.Equal(Output(), moved.GetCounterOptions("counter").TextFile);

        moved.SetCounterOptions("counter", moved.GetCounterOptions("counter"));
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("4", File.ReadAllText(Output()));
    }

    [Fact]
    public void A_locked_file_is_retried_after_it_is_released()
    {
        using var globals = Open();
        File.WriteAllText(Output(), "old");
        using (var locked = new FileStream(Output(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            globals.SetValue("counter", 3L, persist: true);
            globals.SetCounterOptions("counter", new CounterOptions(TextFile: Output()));
            _time.Advance(TimeSpan.Zero);
            Assert.Single(_warnings);
            Assert.Equal(3L, globals.GetValue("counter"));
        }
        Assert.Equal("old", File.ReadAllText(Output()));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("3", File.ReadAllText(Output()));
    }

    [Fact]
    public void Writing_resumes_after_a_missing_folder_returns_and_exit_flushes_the_latest_value()
    {
        var folder = Output("removable");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "value.txt");
        using (var globals = Open())
        {
            globals.SetCounterOptions("counter", new CounterOptions(TextFile: file));
            globals.SetValue("counter", 1L, persist: true);
            Directory.Delete(folder);
            _time.Advance(TimeSpan.Zero);
            Assert.Single(_warnings);

            Directory.CreateDirectory(folder);
            globals.SetValue("counter", -90000000000000000000000.5m, persist: true);
            _time.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("-90000000000000000000000.5", File.ReadAllText(file));
            for (var i = 0; i < 1000; i++) globals.Increment("counter", 0.1m, persist: true);
            Assert.Equal("-90000000000000000000000.5", File.ReadAllText(file));
        }
        Assert.Equal("-89999999999999999999900.5", File.ReadAllText(file));
    }

    [Fact]
    public void Changing_the_file_cancels_a_value_waiting_to_be_written()
    {
        using var globals = Open();
        globals.SetValue("counter", 3L, persist: true);
        globals.SetCounterOptions("counter", new CounterOptions(TextFile: Output()));
        var next = Output("next.txt");
        globals.SetCounterOptions("counter", new CounterOptions(TextFile: next));
        _time.Advance(TimeSpan.Zero);
        Assert.False(File.Exists(Output()));
        Assert.Equal("3", File.ReadAllText(next));
    }

    [Theory]
    [InlineData(0.30000000000000004, "0.3")]
    [InlineData(5d, "5")]
    [InlineData(-2.25, "-2.25")]
    [InlineData(1e15, "1000000000000000")]
    [InlineData(9007199254740991d, "9007199254740991")]
    [InlineData(1e28, "10000000000000000000000000000")]
    public void Numbers_from_another_program_become_exact(double number, string text) =>
        Assert.Equal(text, VariableResolver.Format(CounterValues.FromNumber(number)));

    [Fact]
    public void Unusable_numbers_are_not_guessed()
    {
        Assert.Null(CounterValues.FromNumber(double.NaN));
        Assert.Null(CounterValues.FromNumber(double.PositiveInfinity));
        Assert.Null(CounterValues.FromNumber(1e40));
        Assert.Null(CounterValues.FromNumber(double.Epsilon));
        Assert.IsType<long>(CounterValues.FromNumber(7));
    }

    [Fact]
    public void Without_extras_nothing_new_is_saved_and_whole_numbers_stay_whole()
    {
        using (var globals = Open())
        {
            globals.Increment("deaths", 1, persist: true);
            globals.Increment("deaths", 1, persist: true);
            globals.SetCounterOptions("deaths", new CounterOptions());
        }
        Assert.Equal("{\n  \"deaths\": 2\n}", File.ReadAllText(Path.Combine(_data.Path, "globals.json")).ReplaceLineEndings("\n"));
        Assert.False(File.Exists(Path.Combine(_data.Path, "counters.json")));
        Assert.False(File.Exists(Path.Combine(_data.Path, GlobalVariables.CounterApprovalsFileName)));
        var path = Path.Combine(_data.Path, "globals.json");
        var before = File.ReadAllBytes(path);
        using (var reloaded = Open())
        {
            Assert.Equal(2L, reloaded.GetValue("deaths"));
            reloaded.Flush();
        }
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void A_counter_that_starts_over_is_zero_at_the_next_start_and_the_others_keep_their_value()
    {
        using (var globals = Open())
        {
            globals.SetValue("today", 7L, persist: true);
            globals.SetValue("ever", 7L, persist: true);
            globals.SetCounterOptions("Today", new CounterOptions(ResetOnStart: true, TextFile: Output()));
            globals.SetCounterOptions("gone", new CounterOptions(ResetOnStart: true));
            Assert.Equal(7L, globals.GetValue("today"));
        }
        using (var next = Open())
        {
            Assert.Equal(0L, next.GetValue("today"));
            Assert.Equal(7L, next.GetValue("ever"));
            Assert.False(next.Contains("gone"));
            Assert.True(next.GetCounterOptions("today").ResetOnStart);
        }
        Assert.Equal("0", File.ReadAllText(Output()));
        Assert.DoesNotContain("\"today\": 7", File.ReadAllText(Path.Combine(_data.Path, "globals.json")));
    }

    [Fact]
    public void The_text_file_follows_the_value_at_most_a_few_times_a_second()
    {
        using var globals = Open();
        globals.SetValue("deaths", 1L, persist: true);
        globals.SetCounterOptions("deaths", new CounterOptions(TextFile: Output()));
        Assert.False(File.Exists(Output()));   // never written on the caller's thread
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("1", File.ReadAllText(Output()));

        for (var i = 0; i < 50; i++) globals.Increment("deaths", 1, persist: true);
        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal("1", File.ReadAllText(Output()));
        _time.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal("51", File.ReadAllText(Output()));

        _time.Advance(TimeSpan.FromSeconds(1));
        globals.Remove("deaths");
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("", File.ReadAllText(Output()));
        globals.Increment("deaths", 1, persist: true);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("1", File.ReadAllText(Output()));
        globals.Clear();
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("", File.ReadAllText(Output()));
        Assert.Empty(Directory.GetFiles(_out.Path, "*.cuebot-tmp"));
    }

    [Fact]
    public void A_read_only_text_file_is_left_alone_reported_once_and_tried_again()
    {
        using var globals = Open();
        File.WriteAllText(Output(), "old");
        File.SetAttributes(Output(), FileAttributes.ReadOnly);
        try
        {
            globals.SetCounterOptions("deaths", new CounterOptions(TextFile: Output()));
            globals.SetCounterOptions("other", new CounterOptions(TextFile: Output("other.txt")));
            globals.SetValue("deaths", 3L, persist: true);
            _time.Advance(TimeSpan.Zero);
            _time.Advance(TimeSpan.FromSeconds(5));
            Assert.Equal("old", File.ReadAllText(Output()));
            Assert.Single(_warnings);
            Assert.Equal(3L, globals.GetValue("deaths"));

            globals.SetValue("other", 9L, persist: true);   // the failing file does not hold this one back
            _time.Advance(TimeSpan.FromMilliseconds(250));
            Assert.Equal("9", File.ReadAllText(Output("other.txt")));
        }
        finally { File.SetAttributes(Output(), FileAttributes.Normal); }
        _time.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal("3", File.ReadAllText(Output()));
    }

    [Fact]
    public void The_path_is_used_as_typed_and_must_be_a_whole_path_outside_Cuebots_own_files()
    {
        using var globals = Open();
        var literal = Output("%user% ~deaths~.txt");
        globals.SetCounterOptions("deaths", new CounterOptions(TextFile: "  " + literal + " "));
        globals.SetValue("deaths", 1L, persist: true);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("1", File.ReadAllText(literal));

        foreach (var bad in new[] { "deaths.txt", _out.Path, Path.Combine(_data.Path, "globals.json") })
            Assert.Throws<ArgumentException>(() => globals.SetCounterOptions("deaths", new CounterOptions(TextFile: bad)));
        Assert.Equal(literal, globals.GetCounterOptions("deaths").TextFile);
    }

    [Fact]
    public void A_save_that_dies_half_way_leaves_the_earlier_files()
    {
        using (var globals = Open())
        {
            globals.SetCounterOptions("deaths", new CounterOptions(ResetOnStart: false, TextFile: Output()));
            globals.SetValue("deaths", 4L, persist: true);
        }
        File.WriteAllText(Path.Combine(_data.Path, "counters.json.tmp"), "{\"deaths\":");
        File.WriteAllText(Output() + ".cuebot-tmp", "");
        using var reloaded = Open();
        Assert.Equal(Output(), reloaded.GetCounterOptions("deaths").TextFile);
        _time.Advance(TimeSpan.Zero);
        Assert.Equal("4", File.ReadAllText(Output()));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("score.txt:x")]
    [InlineData("score.txt.")]
    [InlineData("folder /score.txt")]
    public void Windows_device_names_streams_and_ambiguous_file_paths_are_rejected(string name)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var globals = Open();
        Assert.Throws<ArgumentException>(() => globals.SetCounterOptions("deaths", new CounterOptions(TextFile: Output(name))));
    }

    public void Dispose()
    {
        _log.Dispose();
        _data.Dispose();
        _out.Dispose();
    }

    /// <summary>A clock whose timers run on the test's thread when it is moved on.</summary>
    private sealed class ManualTimers : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private TimeSpan _now = TimeSpan.FromHours(1);

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            lock (_timers) _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            var end = _now + by;
            while (true)
            {
                ManualTimer? next;
                lock (_timers) next = _timers.Where(t => t.Due <= end).MinBy(t => t.Due);
                if (next is null) break;
                if (next.Due > _now) _now = next.Due.Value;
                next.Due = null;
                next.Fire();
            }
            _now = end;
        }

        private sealed class ManualTimer(ManualTimers clock, Action fire) : ITimer
        {
            public TimeSpan? Due { get; set; }
            public Action Fire { get; } = fire;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime;
                return true;
            }

            public void Dispose() => Due = null;
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
