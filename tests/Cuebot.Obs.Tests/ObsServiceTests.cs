using System.Net.WebSockets;
using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;
using Cuebot.Obs.Protocol;
using Cuebot.Obs.Tests.Fakes;

namespace Cuebot.Obs.Tests;

public sealed class ObsServiceTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cuebot-obs-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly BusRecorder _recorder;
    private readonly FakeObsServer _server = FakeObsServer.Start(password: "pw");
    private readonly ObsService _obs;
    private string[] _sceneNames = ["Starting", "Gaming"];
    private bool _webcamEnabled = true;

    public ObsServiceTests()
    {
        Directory.CreateDirectory(_directory);
        _bus = new EventBus(_log);
        _recorder = new BusRecorder(_bus);
        var settings = new JsonFile<ObsSettings>(Path.Combine(_directory, "obs.json"), _log);
        settings.Value.Host = "localhost";
        settings.Value.Port = _server.Port;
        settings.Value.Password = "pw";
        _obs = new ObsService(settings, _bus, _log, reconnectDelay: TimeSpan.FromMilliseconds(100));
        _server.Handler = Answer;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _obs.DisposeAsync();
        await _server.DisposeAsync();
        _recorder.Dispose();
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Connect_loads_scenes_and_inputs_and_publishes_connected()
    {
        await _obs.ConnectAsync();

        await _recorder.WaitForAsync(ObsEvents.Connected);
        Assert.Equal(ConnectionState.Connected, _obs.State);
        Assert.Equal(["Gaming", "Starting"], _obs.Scenes); // OBS lists the highest index first
        Assert.Equal(["Mic", "Webcam"], _obs.Inputs);
        Assert.Equal("Starting", _obs.CurrentScene);
    }

    [Fact]
    public async Task An_obs_that_is_still_loading_is_asked_again_before_connected_is_published()
    {
        _obs.Default.NotReadyDelay = TimeSpan.FromMilliseconds(20);
        var ready = false;
        _server.Handler = (type, data) => Volatile.Read(ref ready) ? Answer(type, data) : NotReady;

        var connecting = _obs.ConnectAsync();
        for (var i = 0; i < 500 && _server.Batches.Count < 3; i++) await Task.Delay(10);
        Assert.True(_server.Batches.Count >= 3);
        Assert.DoesNotContain(_recorder.Events, e => e.Type == ObsEvents.Connected);
        Assert.Contains("Waiting for OBS", _obs.StatusMessage);
        Volatile.Write(ref ready, true);
        await connecting;

        await _recorder.WaitForAsync(ObsEvents.Connected);
        Assert.Equal(["Gaming", "Starting"], _obs.Scenes);
        Assert.Equal($"Connected to localhost:{_server.Port}", _obs.StatusMessage);
    }

    [Fact]
    public async Task An_obs_that_never_gets_ready_is_reported()
    {
        _obs.Default.NotReadyDelay = TimeSpan.FromMilliseconds(20);
        _obs.Default.NotReadyLimit = TimeSpan.FromMilliseconds(100);
        _server.Handler = (_, _) => NotReady;

        await _obs.ConnectAsync();

        await _recorder.WaitForAsync(ObsEvents.Connected);
        Assert.Contains("still not ready", _obs.StatusMessage);
        Assert.Empty(_obs.Scenes);
    }

    private static FakeReply NotReady => FakeReply.Fail(207, "OBS is not ready to perform the request.");

    [Fact]
    public async Task Wrong_password_sets_an_error_status()
    {
        _obs.Settings.Password = "nope";

        await Assert.ThrowsAsync<ObsAuthenticationException>(() => _obs.ConnectAsync());

        Assert.Equal(ConnectionState.Error, _obs.State);
        Assert.Contains("password", _obs.StatusMessage);
    }

    [Fact]
    public async Task Requests_fail_clearly_when_not_connected()
    {
        var error = await Assert.ThrowsAsync<ObsConnectionException>(() => _obs.SetCurrentSceneAsync("Gaming"));

        Assert.Equal("OBS is not connected.", error.Message);
    }

    [Fact]
    public async Task Scene_change_publishes_scene_and_previous_scene()
    {
        await _obs.ConnectAsync();

        await _server.SendEventAsync("CurrentProgramSceneChanged", new { sceneName = "Gaming" });

        var e = await _recorder.WaitForAsync(ObsEvents.SceneChanged);
        Assert.Equal("Gaming", e.Args["sceneName"]);
        Assert.Equal("Starting", e.Args["previousScene"]);
        Assert.Equal("Gaming", _obs.CurrentScene);
    }

    [Fact]
    public async Task Output_state_changes_publish_stream_and_record_events()
    {
        await _obs.ConnectAsync();

        await _server.SendEventAsync("StreamStateChanged", new { outputActive = false, outputState = "OBS_WEBSOCKET_OUTPUT_STARTING" });
        await _server.SendEventAsync("StreamStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED" });
        await _server.SendEventAsync("RecordStateChanged",
            new { outputActive = false, outputState = "OBS_WEBSOCKET_OUTPUT_STOPPED", outputPath = "/videos/rec.mkv" });

        await _recorder.WaitForAsync(ObsEvents.StreamStarted);
        var stopped = await _recorder.WaitForAsync(ObsEvents.RecordStopped);
        Assert.Equal("/videos/rec.mkv", stopped.Args["outputPath"]);
        Assert.Single(_recorder.Events, e => e.Type == ObsEvents.StreamStarted);
    }

    [Fact]
    public async Task Scene_created_refreshes_the_scene_list()
    {
        await _obs.ConnectAsync();
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _obs.ScenesChanged += () => { if (_obs.Scenes.Contains("BRB")) refreshed.TrySetResult(); };
        _sceneNames = ["Starting", "Gaming", "BRB"];

        await _server.SendEventAsync("SceneCreated", new { sceneName = "BRB", isGroup = false });

        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(["BRB", "Gaming", "Starting"], _obs.Scenes);
    }

    [Theory]
    [InlineData(VisibilityMode.Toggle, true, false)]
    [InlineData(VisibilityMode.Toggle, false, true)]
    [InlineData(VisibilityMode.Visible, false, true)]
    [InlineData(VisibilityMode.Hidden, true, false)]
    public async Task Source_visibility_resolves_the_target_state(VisibilityMode mode, bool before, bool expected)
    {
        _webcamEnabled = before;
        await _obs.ConnectAsync();

        var visible = await _obs.SetSourceVisibilityAsync("Gaming", "Webcam", mode);

        Assert.Equal(expected, visible);
        Assert.Equal(expected, _webcamEnabled);
        Assert.Equal(mode == VisibilityMode.Toggle, _server.Requests.Any(r => r.Type == "GetSceneItemEnabled"));
    }

    [Fact]
    public async Task Output_and_mute_commands_send_the_matching_requests()
    {
        await _obs.ConnectAsync();

        await _obs.ControlStreamAsync(OutputCommand.Toggle);
        await _obs.ControlRecordAsync(OutputCommand.Stop);
        var muted = await _obs.SetInputMuteAsync("Mic", MuteMode.Mute);
        await _obs.SetInputTextAsync("Title", "Hello");

        Assert.True(muted);
        var requests = _server.Requests.Select(r => r.Type).ToArray();
        Assert.Contains("ToggleStream", requests);
        Assert.Contains("StopRecord", requests);
        var text = _server.Requests.Single(r => r.Type == "SetInputSettings").Data;
        Assert.Equal("Hello", text.GetProperty("inputSettings").GetProperty("text").GetString());
    }

    [Fact]
    public async Task Manual_disconnect_publishes_disconnected()
    {
        await _obs.ConnectAsync();

        await _obs.DisconnectAsync();

        await _recorder.WaitForAsync(ObsEvents.Disconnected);
        Assert.Equal(ConnectionState.Disconnected, _obs.State);
        Assert.Null(_obs.CurrentScene);
        Assert.NotEmpty(_obs.Scenes);
    }

    [Fact]
    public async Task Auto_connect_reconnects_after_obs_drops_the_connection()
    {
        _obs.Settings.AutoConnect = true;
        await _obs.StartAsync();
        await _recorder.WaitForAsync(ObsEvents.Connected);

        await _server.CloseSessionAsync();

        await _recorder.WaitForAsync(ObsEvents.Disconnected);
        await _recorder.WaitForAsync(ObsEvents.Connected, occurrence: 2);
        Assert.Equal(ConnectionState.Connected, _obs.State);
    }

    [Fact]
    public async Task Kicked_by_obs_4011_stops_auto_reconnect_until_connect_is_clicked()
    {
        _obs.Settings.AutoConnect = true;
        await _obs.StartAsync();
        await _recorder.WaitForAsync(ObsEvents.Connected);
        Assert.Equal(1, _server.HandshakeCount);

        await _server.CloseSessionAsync((WebSocketCloseStatus)4011, "Session invalidated");

        await _recorder.WaitForAsync(ObsEvents.Disconnected);
        await Task.Delay(1500);   // without the stop: retries after ~0.1, 0.3, 0.7 s...
        Assert.Equal(1, _server.HandshakeCount);
        Assert.Equal(ConnectionState.Disconnected, _obs.State);
        Assert.Contains("Click Connect", _obs.StatusMessage);

        await _obs.ConnectAsync();
        await _recorder.WaitForAsync(ObsEvents.Connected, occurrence: 2);
        Assert.Equal(ConnectionState.Connected, _obs.State);
    }

    [Fact]
    public async Task Wrong_password_stops_auto_reconnect_until_the_password_changes()
    {
        _obs.Settings.Password = "wrong";
        _obs.Settings.AutoConnect = true;
        await _obs.StartAsync();

        await WaitUntil(() => _obs.State == ConnectionState.Error);
        await Task.Delay(1500);   // without the stop: retries after ~0.1, 0.3, 0.7 s...
        Assert.Equal(1, _server.HandshakeCount);
        Assert.Contains("stops retrying", _obs.StatusMessage);

        _obs.Settings.Password = "pw";
        await _recorder.WaitForAsync(ObsEvents.Connected);
        Assert.Equal(ConnectionState.Connected, _obs.State);
    }

    [Fact]
    public async Task Reconnect_backs_off_while_obs_is_unreachable()
    {
        _obs.Settings.Port = 1;   // nothing listens there: every attempt is refused at once
        _obs.Settings.AutoConnect = true;
        // 100 ms doubling with jitter: about 6 attempts in 3 s instead of 30 with a fixed delay.
        var attempts = 0;
        _obs.Default.StatusChanged += () => { if (_obs.State == ConnectionState.Connecting) Interlocked.Increment(ref attempts); };
        var started = System.Diagnostics.Stopwatch.StartNew();
        await _obs.StartAsync();
        // Windows takes about 2 s to refuse a loopback connection, so wait for the second attempt instead of a fixed window.
        await WaitUntil(() => Volatile.Read(ref attempts) >= 2);
        var rest = TimeSpan.FromSeconds(3) - started.Elapsed;
        if (rest > TimeSpan.Zero) await Task.Delay(rest);
        Assert.InRange(Volatile.Read(ref attempts), 2, 10);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met within 10 s");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task What_an_import_needs_is_unknown_offline_and_read_from_the_lists_when_connected()
    {
        var source = new ObsDependencySource(_obs);
        DependencyAnswer Check(DependencyKind kind, string value, string connection = "", bool triggers = false, string canvas = "") =>
            source.Check(new DependencyQuery(kind, value, connection, canvas, triggers));

        Assert.All(new[] { DependencyKind.ObsScene, DependencyKind.ObsSource, DependencyKind.ObsInput, DependencyKind.ObsTransition, DependencyKind.StreamlabsScene },
            kind => Assert.Equal(DependencyState.Unknown, Check(kind, "Nowhere").State));
        await _obs.ConnectAsync();
        var requests = _server.Requests.Count;
        var batches = _server.Batches.Count;

        var found = Check(DependencyKind.ObsScene, "Gaming");
        Assert.Equal(DependencyState.Present, found.State);
        var missing = Check(DependencyKind.ObsScene, "gaming");   // OBS cares about capitals
        Assert.Equal(DependencyState.Missing, missing.State);
        Assert.Equal(["Gaming", "Starting"], missing.Choices);
        Assert.Equal(DependencyState.Present, Check(DependencyKind.ObsScene, "gaming", triggers: true).State);   // triggers do not
        Assert.Equal(DependencyState.Present, Check(DependencyKind.ObsInput, "Mic").State);
        Assert.Equal(DependencyState.Missing, Check(DependencyKind.ObsInput, "Gaming").State);
        Assert.Equal(DependencyState.Present, Check(DependencyKind.ObsSource, "Gaming").State);   // a nested scene is a source
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsScene, "Gaming", canvas: "Vertical").State);
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsScene, "Gaming", "No such connection").State);
        Assert.Equal(DependencyState.Missing, Check(DependencyKind.ObsConnection, "No such connection").State);
        Assert.Equal(DependencyState.Missing, Check(DependencyKind.ObsFile, Path.Combine(_directory, "gone.png")).State);

        // A second OBS that is off: the same scene there is unknown, and a trigger may still mean that one.
        var second = _obs.AddConnection("Stream PC", "192.0.2.1");
        Assert.False(second.IsConnected);
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsScene, "Gaming", "stream pc").State);
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsScene, "Nowhere", triggers: true).State);
        Assert.Equal(DependencyState.Missing, Check(DependencyKind.ObsScene, "Nowhere").State);
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsFile, Path.Combine(_directory, "gone.png"), "Stream PC").State);
        Assert.Equal((requests, batches), (_server.Requests.Count, _server.Batches.Count));   // nothing was sent to OBS

        // The lists are kept after a disconnect for the editors, but say nothing about now.
        await _obs.DisconnectAsync();
        Assert.NotEmpty(_obs.Scenes);
        Assert.Equal(DependencyState.Unknown, Check(DependencyKind.ObsScene, "Gaming").State);
    }

    [Fact]
    public async Task Scenes_of_an_obs_that_did_not_list_them_are_not_missing()
    {
        _obs.Default.NotReadyLimit = TimeSpan.Zero;
        _server.Handler = (type, data) => type == "GetSceneList" ? FakeReply.Fail(207, "Not ready") : Answer(type, data);
        await _obs.ConnectAsync();
        Assert.Equal(DependencyState.Unknown, new ObsDependencySource(_obs).Check(new DependencyQuery(DependencyKind.ObsScene, "Gaming", "", "", false)).State);
    }

    private FakeReply? Answer(string requestType, JsonElement data) => requestType switch
    {
        "GetSceneList" => FakeReply.Ok(new
        {
            currentProgramSceneName = "Starting",
            scenes = _sceneNames.Select((name, index) => new { sceneName = name, sceneIndex = index }).ToArray(),
        }),
        "GetInputList" => FakeReply.Ok(new { inputs = new[] { new { inputName = "Mic" }, new { inputName = "Webcam" } } }),
        "GetSceneItemId" => data.GetProperty("sourceName").GetString() == "Webcam"
            ? FakeReply.Ok(new { sceneItemId = 7 })
            : FakeReply.Fail(600, "No scene items were found."),
        "GetSceneItemEnabled" => FakeReply.Ok(new { sceneItemEnabled = _webcamEnabled }),
        "SetSceneItemEnabled" => SetWebcam(data.GetProperty("sceneItemEnabled").GetBoolean()),
        _ => FakeReply.Ok(),
    };

    private FakeReply SetWebcam(bool enabled)
    {
        _webcamEnabled = enabled;
        return FakeReply.Ok();
    }
}
