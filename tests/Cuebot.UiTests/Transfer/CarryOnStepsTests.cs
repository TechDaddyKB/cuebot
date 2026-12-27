using System.Net;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Integrations;
using Cuebot.Integrations.NowPlaying;
using Cuebot.Integrations.Spotify;
using Cuebot.StreamApps;
using Cuebot.StreamApps.Veadotube;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Transfer;

/// <summary>The whole app with nothing connected or signed in. Nothing here can reach a real program or the internet.</summary>
public sealed class NothingConnected : IAsyncLifetime
{
    private readonly string _folder = Directory.CreateTempSubdirectory("cuebot-ui-miss-").FullName;
    private AppHost _host = null!;

    /// <summary>What the internet does: nobody answers, or a server that says no.</summary>
    internal Func<HttpRequestMessage, HttpResponseMessage>? Answer { get; set; }

    public ValueTask InitializeAsync()
    {
        _host = AppHost.Create(new AppPaths(_folder), overrides: s =>
        {
            s.AddSingleton(new HttpClient(new Http(this)));
            s.AddSingleton(sp => new NowPlayingService(sp.GetRequiredService<JsonFile<IntegrationsSettings>>(), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>(),
                sp.GetRequiredService<SpotifyService>(), new UnsupportedMediaSource("test"), _folder));
            s.AddSingleton(sp => new VeadotubeService(sp.GetRequiredService<JsonFile<StreamAppsSettings>>(), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>(),
                () => throw new InvalidOperationException("no sockets in this test"), () => [], StreamAppsTimings.Default));
        });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { }
    }

    internal T Get<T>() where T : notnull => _host.Get<T>();

    private sealed class Http(NothingConnected owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => owner.Answer is { } answer
            ? Task.FromResult(answer(request)) : throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");
    }
}

/// <summary>Every step an import marks, run by the real engine, with the mark and without it.</summary>
public sealed class CarryOnStepsTests(NothingConnected app) : IClassFixture<NothingConnected>
{
    /// <summary>Settings that are right, so that only the missing program can be the reason. The rest is filled in by its kind.</summary>
    private static readonly Dictionary<string, (string Key, string Value)[]> Settings = new()
    {
        ["points.add"] = [("userName", "Nobody")],
        ["points.remove"] = [("userName", "Nobody")],
        ["points.transfer"] = [("userName", "Nobody")],
        ["chat.moderate"] = [("user", "Nobody")],
        ["overlays.layer"] = [("layer", "10000000-1000-4000-8000-000000000001/10000000-1000-4000-8000-000000000002/Title")],
        ["overlays.showOnce"] = [("overlay", "10000000-1000-4000-8000-000000000001")],
        ["speech.speak"] = [("alias", "Missing"), ("sourceAlias", "Missing"), ("sourceVoiceId", "10000000-1000-4000-8000-000000000001"), ("silent", "true"), ("text", "Hello")],
        ["obs.callVendorRequest"] = [("requestData", "{}")],
        ["obs.screenshot"] = [("file", Path.Combine(Path.GetTempPath(), "cuebot-no-shot.png")), ("width", ""), ("height", "")],
        ["obs.setSourceTransform"] = [("scene", "Game"), ("source", "Cam"), ("positionX", "10")],
        ["polypop.triggerAlert"] = [("variables", "who=somebody")],
        ["lumia.setColor"] = [("color", "#112233"), ("lights", "")],
        ["lumia.sendCommand"] = [("extraSettings", "")],
        ["rahituber.state"] = [("state", "Happy"), ("how", "Press")],
        ["ifttt.notificationAdvanced"] = [("arguments", "Value1=on")],
        ["vtubestudio.moveModel"] = [("time", "0"), ("positionX", "0.5"), ("positionY", ""), ("rotation", ""), ("size", "")],
        ["mtion.sendTrigger"] = [("parameters", "0=a")],
        ["subathon.addTime"] = [("seconds", "10")],
        ["audio.playSound"] = [("file", "no-such-sound.wav")],
        ["discord.sendMessage"] = [("channel", "123456789012345678")],
        ["discord.sendFile"] = [("channel", "123456789012345678")],
    };

    /// <summary>These take only what is listed above: all their other settings may stay empty.</summary>
    private static readonly string[] OnlyListed = ["obs.setSourceTransform", "points.add", "points.remove", "points.transfer", "chat.moderate", "overlays.layer", "overlays.showOnce", "speech.speak"];

    /// <summary>Without these it is the streamer's own connection, canvas and key, which are not set up here.</summary>
    private static readonly string[] LeftOut = ["connection", "canvas", "key"];

    /// <summary>These say in a variable that the program is not there, and never fail for it.</summary>
    private static readonly string[] Quiet = ["mtion.sendTrigger", "meldstudio.takeScreenshot"];

    public static TheoryData<string> Types => [.. CarryOnSteps.Types.Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Types))]
    public async Task A_step_without_its_program_ends_the_list_and_the_mark_carries_on(string type)
    {
        // Kick answers some questions without a sign-in. Here it knows nobody and no category.
        app.Answer = !type.StartsWith("kick.", StringComparison.Ordinal) ? null : request => request.RequestUri!.AbsolutePath.StartsWith("/api/v2/channels/", StringComparison.Ordinal)
            ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"made-up","expires_in":3600,"data":[]}""") };
        var (plain, plainSteps) = await Run(type, null);
        var (marked, markedSteps) = await Run(type, AfterMiss.NextStep);
        Assert.Equal((null, ActionStepState.Ok), (markedSteps[1].State == ActionStepState.Ok ? null : markedSteps[0].Error, markedSteps[1].State));
        if (Quiet.Contains(type))
        {
            Assert.Equal((ActionRunState.Completed, ActionStepState.Ok), (plain.State, plainSteps[1].State));
            return;
        }
        Assert.Equal((ActionRunState.Failed, ActionStepState.Skipped), (plain.State, plainSteps[1].State));
        Assert.Equal((ActionRunState.Failed, ActionStepState.Failed, "Carried on"), (marked.State, markedSteps[0].State, markedSteps[0].Note));
        Assert.Equal(plainSteps[0].Error, markedSteps[0].Error);
        Assert.Equal(plain.Error + " (carried on)", marked.Error);
    }

    [Fact]
    public void Every_marked_type_is_a_step_of_Cuebot_and_the_exceptions_are_not_marked()
    {
        var known = app.Get<Registry>();
        Assert.All(CarryOnSteps.Types, t => Assert.NotNull(known.GetSubAction(t)));
        string[] never = ["warudo.webSocketMessage", "spotify.addToQueue", "core.httpRequest", "core.group", "core.switch", "core.setArgument", "core.writeFile", "twitch.ban", "twitch.timeout", "kick.ban", "youtube.ban"];
        Assert.DoesNotContain(CarryOnSteps.Types, never.Contains);
    }

    [Theory]
    [InlineData(null)]                           // nobody answers at an address outside this computer: it may have arrived
    [InlineData(HttpStatusCode.Unauthorized)]    // the key was refused
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_refused_or_lost_request_is_never_carried_on_after(HttpStatusCode? status)
    {
        app.Answer = status is { } code ? _ => new(code) { Content = new StringContent("no") } : null;
        var (run, steps) = await Run("ifttt.notificationBasic", AfterMiss.NextStep, ("key", "made-up"));
        Assert.Equal((ActionRunState.Failed, ActionStepState.Skipped), (run.State, steps[1].State));
        Assert.DoesNotContain("carried on", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_setting_is_never_carried_on_after()
    {
        var (_, steps) = await Run("obs.setScene", AfterMiss.NextStep, ("connection", "no such connection"));
        Assert.Equal(ActionStepState.Skipped, steps[1].State);
    }

    private async Task<(ActionRunEntry Run, IReadOnlyList<ActionStepRun> Steps)> Run(string type, AfterMiss? after, params (string Key, string Value)[] more)
    {
        var handler = app.Get<Registry>().GetSubAction(type)!;
        var step = new SubActionDefinition { Type = type, AfterMiss = after };
        foreach (var setting in handler.Parameters.Where(p => string.IsNullOrEmpty(p.DefaultValue) && p.Kind != ParameterKind.Boolean && !LeftOut.Contains(p.Key) && !OnlyListed.Contains(type)))
            step.Parameters[setting.Key] = setting.Kind == ParameterKind.Number ? "1" : setting.Choices is { Count: > 0 } choices ? choices[0] : "something";
        foreach (var (key, value) in (Settings.GetValueOrDefault(type) ?? []).Concat(more)) step.Parameters[key] = value;
        var action = new ActionDefinition { Name = type, SubActions = [step, new() { Type = "core.setArgument", Parameters = new() { ["name"] = "after", ["value"] = "1" } }] };
        var engine = app.Get<ActionEngine>();
        await engine.RunAsync(action, new Dictionary<string, object?> { ["redemptionId"] = "r1", ["rewardId"] = "r1", ["userId"] = "1", ["platform"] = "Twitch" });
        var run = engine.History.Entries.First(e => e.ActionId == action.Id);
        return (run, run.Steps);
    }
}
