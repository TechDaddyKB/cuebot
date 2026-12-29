using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Tests.Engine;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Overlays;

public sealed class OverlayLiveTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly AssetStore _assets = new(null);
    private readonly Clock _time = new();
    private readonly EventBus _bus;
    private readonly OverlayStore _store;
    private readonly ElementStore _elements;
    private readonly WidgetCodeStore _code = new(null);
    private readonly WidgetLibrary _widgets;
    private readonly OverlayLive _live;
    private readonly Overlay _page;
    private readonly OverlayLayer _title;
    private readonly ShowOnceStep _show;
    private readonly LayerStep _layer;
    private string Target { get; }

    public OverlayLiveTests()
    {
        _store = new(null, _log);
        _elements = new(null, _log);
        _bus = new(_log);
        _widgets = new(_store, _elements, _code);
        _live = new(_store, _widgets, _bus, _time);
        _show = new(_live, _store, _assets);
        _layer = new(_live, _store, _assets);
        _page = _store.Create("Stage");
        _title = OverlayLayerTypes.NewStatic("text", _page);
        Target = OverlayLive.Target(_page.Id, _title.Id, _title.Name);
        _store.Update(_page.Id, o => o.Layers.AddRange([_title, OverlayLayerTypes.NewStatic("text", _page)]));
    }

    private bool Change(string mode, params (string, string)[] values)
    {
        var raw = values.ToDictionary(p => p.Item1, p => p.Item2);
        raw["mode"] = mode;
        raw.TryAdd("layer", Target);
        return _live.Change(ParameterValues.From(_layer.Parameters, raw), _assets);
    }

    private (Guid Id, Task<string> Finished) Show(params (string, string)[] values)
    {
        var raw = values.ToDictionary(p => p.Item1, p => p.Item2);
        raw["overlay"] = _page.Id.ToString();
        return _live.Show(ParameterValues.From(_show.Parameters, raw), _assets);
    }

    private Overlay Saved => _store.Get(_page.Id)!;

    [Fact]
    public void A_saved_change_never_copies_live_fields_even_with_duplicate_names()
    {
        Assert.False(Change("Hide"));
        Assert.False(Change("Read"));
        Assert.True(Saved.Layers[0].Visible);
        Change("Text", ("text", "Temporary"));
        Change("Colour", ("color", "#0088ff"), ("save", "true"));
        Change("Move or resize", ("x", "-30"), ("width", "125"));
        var layer = Assert.Single(_live.Overrides(Saved));
        Assert.Equal((-30, 125, false), (layer.X, layer.Width, layer.Visible));
        Assert.Equal("Temporary", (string?)layer.Settings!["text"]);
        Assert.Equal("Your text here", (string?)Saved.Layers[0].Settings!["text"]);
        Assert.Equal("#0088ff", (string?)Saved.Layers[0].Settings!["color"]);
        Assert.Equal("#ffffff", (string?)Saved.Layers[1].Settings!["color"]);
        Assert.True(Change("Toggle"));
        Assert.False(Change("Toggle", ("save", "True")));
        Assert.False(Change("Reset"));
        Assert.Empty(_live.Overrides(Saved));
        using var restarted = new OverlayLive(_store, _widgets, _bus, _time);
        Assert.Empty(restarted.Overrides(Saved));
        Assert.False(Saved.Layers[0].Visible);
    }

    [Fact]
    public void A_renamed_or_deleted_target_never_falls_back_to_the_other_layer()
    {
        Change("Hide");
        _store.Update(_page.Id, o => o.Layers[0].Name = "New");
        Assert.Empty(_live.Overrides(Saved));
        Assert.Contains("renamed", Assert.Throws<InvalidOperationException>(() => Change("Hide")).Message);
        _store.Delete(_page.Id);
        Assert.Contains("deleted", Assert.Throws<InvalidOperationException>(() => Change("Hide")).Message);
    }

    [Fact]
    public void A_hidden_import_needs_design_review_even_for_an_approved_action()
    {
        var element = _elements.Add(new OverlayElement { Review = new CodeReview() });
        var custom = new OverlayLayer { Type = "custom", ElementId = element.Id, Visible = false };
        var target = OverlayLive.Target(_page.Id, custom.Id, custom.Name);
        _store.Update(_page.Id, o => o.Layers.Add(custom));
        foreach (var mode in new[] { "Show", "Toggle", "Move or resize" })
            foreach (var save in new[] { "true", "false" })
                Assert.Throws<InvalidOperationException>(() => Change(mode, ("layer", target), ("save", save)));
        Assert.False(Saved.Layers.Last().Visible);
        _store.Update(_page.Id, o => o.Layers.Last().Visible = true);
        Assert.True(Change("Read", ("layer", target)));
        Assert.False(Change("Toggle", ("layer", target)));
        Assert.False(Assert.Single(_live.Overrides(Saved)).Visible);
        Assert.False(Change("Hide", ("layer", target), ("save", "true")));
        Assert.False(Saved.Layers.Last().Visible);
        Assert.Throws<InvalidOperationException>(() => Change("Show", ("layer", target)));
    }

    [Fact]
    public async Task No_browser_or_decoder_can_hold_the_next_step()
    {
        using var h = new EngineHarness(extra: [_show, _layer]);
        var action = h.Add("Live", Step("overlays.layer", ("layer", Target), ("mode", "Text"), ("text", "%message%")),
            Step("overlays.showOnce", ("kind", "Video"), ("overlay", _page.Id.ToString()), ("seconds", "0"),
                ("media", "https://example.invalid/missing.mp4"), ("wait", "true"), ("timeout", "3")),
            Record("next %overlayItemStatus%"));
        const string hostile = "<script>%user%</script> ~g~";
        var run = h.Run(action, new Dictionary<string, object?> { ["user"] = "Ann", ["message"] = hostile });
        await _time.WaitScheduled.Task.WaitAsync(TestTimeout);
        Assert.Equal(hostile, (string?)Assert.Single(_live.Overrides(Saved)).Settings!["text"]);
        _time.Advance(3);
        Assert.True(await run.WaitAsync(TestTimeout));
        Assert.Equal(["next Wait timed out"], h.Calls);
        _time.Advance(9);
        Assert.Empty(_live.Playing(_page.Id));
    }

    [Fact]
    public async Task A_deleted_asset_releases_the_next_step_without_publishing_a_path()
    {
        using var h = new EngineHarness(extra: [_show]);
        var name = await _assets.AddAsync(new MemoryStream([1, 2]), "chime.wav");
        var action = h.Add("Sound", Step("overlays.showOnce", ("overlay", _page.Id.ToString()), ("kind", "Sound"),
            ("media", "/assets/" + name), ("wait", "true")), Record("next %overlayItemStatus%"));
        Assert.True(_assets.Delete(name));
        Assert.True(await h.Run(action).WaitAsync(TestTimeout));
        Assert.Equal(["next File missing"], h.Calls);
        Assert.Empty(_live.Playing(_page.Id));
        if (!OperatingSystem.IsWindows())
        {
            var other = await _assets.AddAsync(new MemoryStream([3, 4]), "other.wav");
            File.CreateSymbolicLink(Path.Combine(_assets.Folder, name), _assets.PathOf(other)!);
            Assert.Null(_assets.PathOf(name));
        }
    }

    [Fact]
    public async Task Queue_waits_for_all_and_media_metadata_is_accepted_only_once_on_its_page()
    {
        var first = Show(("kind", "Sound"), ("media", "https://example.invalid/f.ogg"), ("seconds", "0"), ("start", "2"));
        var together = Show(("seconds", "2"));
        var last = Show(("overlap", "Queue"), ("enter", "fadeIn"), ("exit", "zoomOut"));
        Assert.Equal(2, _live.Playing(_page.Id).Count);
        _live.MediaLength(Guid.NewGuid(), first.Id, 1);
        _live.MediaLength(_page.Id, first.Id, 6);
        _live.MediaLength(_page.Id, first.Id, 60);
        _time.Advance(2);
        Assert.Equal("Finished", await together.Finished);
        Assert.Equal(2, Assert.Single(_live.Playing(_page.Id)).Elapsed);
        _time.Advance(2);
        Assert.Equal("Finished", await first.Finished);
        Assert.Equal(7, Assert.Single(_live.Playing(_page.Id)).Duration);
        _time.Advance(7);
        Assert.Equal("Finished", await last.Finished);
        Assert.Empty(_live.Playing(_page.Id));
    }

    [Fact]
    public async Task Stop_replace_and_the_end_of_the_stream_release_waiters()
    {
        var first = Show();
        var next = Show(("overlap", "Queue"));
        _live.Stop(_page.Id, first.Id);
        Assert.Equal("Stopped", await first.Finished);
        Assert.Equal(next.Id, Assert.Single(_live.Playing(_page.Id)).Id);
        var replace = Show(("overlap", "Replace"));
        Assert.Equal("Replaced", await next.Finished);
        _live.Stop(_page.Id, null);
        Assert.Equal("Stopped", await replace.Finished);
        Event("one", "StreamOnline");
        Event("two", "StreamOnline");
        Change("Hide");
        Event("one", "StreamOffline");
        _time.Advance(3600);
        Assert.False(Change("Read"));
        Event("two", "StreamOffline");
        _time.Advance(600);
        var last = Show(("seconds", "600"));
        _time.Advance(300);
        Assert.True(Change("Read"));
        Assert.Equal("Stopped", await last.Finished.WaitAsync(TestTimeout));
    }

    [Fact]
    public void A_short_drop_of_the_only_platform_never_brings_a_hidden_layer_back()
    {
        Event("one", "StreamOnline");
        Change("Hide");
        for (var i = 0; i < 3; i++)
        {
            Event("one", "StreamOffline");
            _time.Advance(600);
            Event("one", "StreamOnline");
            _time.Advance(600);
        }
        Assert.False(Change("Read"));
        Event("one", "StreamOffline");
        _time.Advance(600);
        Event("one", "StreamOffline");   // the same news twice does not start the wait again
        _time.Advance(300);
        Assert.True(Change("Read"));
    }

    [Fact]
    public async Task Stopping_after_a_missing_file_does_not_end_the_action()
    {
        using var h = new EngineHarness(extra: [_show, new StopOnceStep(_live, _store, _assets)]);
        var action = h.Add("Sound", Step("overlays.showOnce", ("overlay", _page.Id.ToString()), ("kind", "Sound"),
            ("media", "/assets/" + new string('a', 64) + ".wav")), Step("overlays.stopOnce", ("overlay", _page.Id.ToString())), Record("next"));
        await h.Run(action).WaitAsync(TestTimeout);
        Assert.Equal(["next"], h.Calls);
    }

    private void Event(string platform, string kind) => _bus.Publish(new BotEvent(ChatHub.ActivityEvent,
        new Dictionary<string, object?> { ["platform"] = platform, ["kind"] = kind }));

    [Theory]
    [InlineData("file:///secret")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png,a")]
    [InlineData("/assets/../../secret.png")]
    [InlineData("//example.invalid/a")]
    [InlineData("/assets/%2e%2e/file")]
    [InlineData("https://name:password@example.invalid/")]
    [InlineData("%message%")]
    public void Media_needs_a_fixed_web_address_or_approved_asset(string path) =>
        Assert.Throws<ArgumentException>(() => Show(("kind", "Image"), ("media", path)));

    [Fact]
    public void An_oversized_file_is_an_error_even_when_a_missing_file_is_expected()
    {
        var name = new string('a', 64) + ".wav";
        using (var file = File.Create(Path.Combine(_assets.Folder, name))) file.SetLength(AssetStore.MaxBytes + 1);
        var error = Assert.Throws<InvalidDataException>(() => Show(("kind", "Sound"), ("media", "/assets/" + name)));
        Assert.Null(error.Miss());
    }

    [Fact]
    public async Task Local_assets_are_typed_and_live_media_does_not_change_the_design()
    {
        foreach (var (kind, file) in new[] { ("Image", "a.png"), ("Video", "a.webm") })
        {
            var media = "/assets/" + await _assets.AddAsync(new MemoryStream([1, 2]), file);
            var layer = OverlayLayerTypes.NewStatic(kind.ToLowerInvariant(), _page);
            _store.Update(_page.Id, o => o.Layers.Add(layer));
            Change(kind, ("layer", OverlayLive.Target(_page.Id, layer.Id, layer.Name)), ("media", media));
            Assert.Equal(media, (string?)_live.Overrides(Saved).Last().Settings!["url"]);
            Assert.Equal("", (string?)Saved.Layers.Last().Settings!["url"]);
            Show(("kind", kind), ("media", media));
            Assert.Throws<ArgumentException>(() => Show(("kind", "Sound"), ("media", media)));
        }
    }

    [Fact]
    public void Bounds_reject_invalid_input_and_bursts()
    {
        Assert.Throws<ArgumentException>(() => Change("Colour", ("color", "url(https://example.invalid)")));
        Assert.Throws<ArgumentException>(() => Change("Move or resize", ("width", "NaN")));
        Assert.Throws<ArgumentException>(() => Show(("seconds", "601")));
        Assert.Throws<ArgumentException>(() => Show(("x", "101")));
        Assert.Throws<ArgumentException>(() => Show(("text", new string('a', 4097))));
        Assert.Throws<ArgumentException>(() => Show(("enter", "bad;")));
        _time.Advance(1);
        for (var i = 0; i < 24; i++) Show();
        Assert.Throws<InvalidOperationException>(() => Show());
        _time.Advance(1);
        for (var i = 0; i < 8; i++) Show();
        Assert.Throws<InvalidOperationException>(() => Show());
    }

    public void Dispose()
    {
        _live.Dispose();
        _store.Dispose();
        _code.Dispose();
        _elements.Dispose();
        _assets.Dispose();
        _log.Dispose();
    }

    private sealed class Clock : TimeProvider
    {
        public readonly TaskCompletionSource WaitScheduled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<Alarm> _alarms = [];
        private TimeSpan _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var alarm = new Alarm(this, () => callback(state));
            alarm.Change(dueTime, period);
            _alarms.Add(alarm);
            if (dueTime == TimeSpan.FromSeconds(3)) WaitScheduled.TrySetResult();
            return alarm;
        }

        public void Advance(int seconds)
        {
            var end = _now + TimeSpan.FromSeconds(seconds);
            while (_alarms.Where(a => a.Due <= end).MinBy(a => a.Due) is { } alarm)
            {
                _now = alarm.Due!.Value;
                alarm.Dispose();
                alarm.Fire();
            }
            _now = end;
        }

        private sealed class Alarm(Clock clock, Action fire) : ITimer
        {
            public Action Fire => fire;
            public TimeSpan? Due { get; private set; }
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime;
                return true;
            }
            public void Dispose() => Due = null;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
