using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Cuebot.Integrations.HeartRate;
using Cuebot.Integrations.HeartRate.HypeRate;
using Cuebot.Integrations.HeartRate.Pulsoid;
using Cuebot.Integrations.CrowdControl;
using Cuebot.Integrations.NowPlaying;
using Cuebot.Integrations.Spotify;
using Cuebot.Integrations.StreamLoots;
using Cuebot.Integrations.VTubeStudio;
using Cuebot.Integrations.Voicemod;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cuebot.Integrations;

/// <summary>
/// Registers the stream-app integrations: VTube Studio, Voicemod, Pulsoid, HypeRate, StreamLoots, Crowd Control, and
/// music (now playing from the computer's players, Spotify).
/// </summary>
public static class IntegrationsServiceCollectionExtensions
{
    /// <summary>
    /// Adds settings (integrations.json), <see cref="VTubeStudioService"/>, <see cref="VoicemodService"/>,
    /// <see cref="PulsoidService"/>, <see cref="HypeRateService"/>, <see cref="StreamLootsService"/> and <see cref="CrowdControlService"/> (all <see cref="IConnectionStatus"/>), the shared
    /// <see cref="HeartRateHub"/>, triggers, sub-actions and script functions. Call <c>StartAsync</c> on the six services
    /// at startup; each connects only when its auto-connect option is on (default off).
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services)
    {
        services.AddSettingsFile<IntegrationsSettings>("integrations.json");
        services.AddSingleton<Cuebot.Core.Transfer.StreamerBot.Folder.IStreamerBotPart, StreamerBotIntegrationsPart>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<Steam.ISteamSource>(_ => new Steam.SteamFiles());
        services.AddSingleton(sp => new Steam.SteamGameWatcher(sp.GetRequiredService<Steam.ISteamSource>(), Settings(sp),
            sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<Steam.SteamGameWatcher>());
        services.AddSingleton(sp => new HeartRateHub(sp.GetService<GlobalVariables>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new VTubeStudioService(Settings(sp), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new VoicemodService(Settings(sp), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new PulsoidService(Settings(sp), sp.GetRequiredService<HeartRateHub>(),
            sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new HypeRateService(Settings(sp), sp.GetRequiredService<HeartRateHub>(),
            sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<VTubeStudioService>());
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<VoicemodService>());
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<PulsoidService>());
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<HypeRateService>());
        services.AddSingleton(sp => new StreamLootsService(Settings(sp), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new CrowdControlService(Settings(sp), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<StreamLootsService>());
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<CrowdControlService>());
        services.AddSingleton(sp => new SpotifyService(Settings(sp), sp.GetRequiredService<AppLog>(), sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(sp => new NowPlayingService(Settings(sp), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>(),
            sp.GetRequiredService<SpotifyService>(), SystemMediaSources.ForThisSystem(sp.GetRequiredService<AppLog>()),
            sp.GetRequiredService<AppPaths>().Root));
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<SpotifyService>());
        services.AddSingleton(sp => new Cuebot.Core.Transfer.ImportAccount("Spotify", () => sp.GetRequiredService<SpotifyService>().IsSignedIn));
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<NowPlayingService>());
        services.AddSingleton<IChatEventAdapter, StreamLootsFeedAdapter>();
        services.AddSingleton<IChatEventAdapter, CrowdControlFeedAdapter>();

        services.AddSingleton<ITriggerProvider>(sp => new VTubeStudioTriggers(sp.GetRequiredService<VTubeStudioService>()));
        services.AddSingleton<ITriggerProvider>(sp => new VoicemodTriggers(sp.GetRequiredService<VoicemodService>()));
        services.AddSingleton<ITriggerProvider>(sp => new HeartRateTriggers("Pulsoid", HeartRateEventTypes.Pulsoid,
            sp.GetRequiredService<TimeProvider>(), clips: false));
        services.AddSingleton<ITriggerProvider>(sp => new HeartRateTriggers("HypeRate", HeartRateEventTypes.HypeRate,
            sp.GetRequiredService<TimeProvider>(), clips: true));
        services.AddSingleton<ITriggerProvider, StreamLootsTriggers>();
        services.AddSingleton<ITriggerProvider, CrowdControlTriggers>();
        services.AddSingleton<ITriggerProvider, NowPlayingTriggers>();

        services.AddSingleton<SubActionSet>(sp => new SubActionSet(
        [
            .. VTubeStudioSubActions.Create(sp.GetRequiredService<VTubeStudioService>()),
            .. VoicemodSubActions.Create(sp.GetRequiredService<VoicemodService>()),
            .. HeartRateSubActions.Create(sp.GetRequiredService<HeartRateHub>(), sp.GetRequiredService<TimeProvider>()),
            .. StreamLootsSubActions.Create(sp.GetRequiredService<StreamLootsService>()),
            .. CrowdControlSubActions.Create(sp.GetRequiredService<CrowdControlService>()),
            .. NowPlayingSubActions.Create(sp.GetRequiredService<NowPlayingService>()),
            .. SpotifySubActions.Create(sp.GetRequiredService<SpotifyService>()),
        ]));
        // One registration per sub-action so the Registry sees each one.
        foreach (var typeId in SubActionSet.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<SubActionSet>().Get(typeId));

        services.AddSingleton<IScriptFunctionProvider>(sp => new IntegrationsScriptFunctions(
            sp.GetRequiredService<VTubeStudioService>(), sp.GetRequiredService<VoicemodService>(), sp.GetRequiredService<PulsoidService>(),
            sp.GetRequiredService<HypeRateService>(), sp.GetRequiredService<HeartRateHub>(),
            sp.GetRequiredService<StreamLootsService>(), sp.GetRequiredService<CrowdControlService>()));
        services.AddSingleton<IScriptFunctionProvider>(sp => new NowPlayingScriptFunctions(
            sp.GetRequiredService<NowPlayingService>(), sp.GetRequiredService<SpotifyService>()));
        return services;
    }

    private static JsonFile<IntegrationsSettings> Settings(IServiceProvider sp) => sp.GetRequiredService<JsonFile<IntegrationsSettings>>();

    /// <summary>The module's sub-actions, built once (their tables need the services).</summary>
    internal sealed class SubActionSet(IReadOnlyList<ISubActionHandler> handlers)
    {
        private readonly Dictionary<string, ISubActionHandler> _byId = handlers.ToDictionary(h => h.TypeId, StringComparer.OrdinalIgnoreCase);

        /// <summary>Every type id, known without building the services (kept in sync by a test).</summary>
        public static readonly string[] TypeIds =
        [
            "vtubestudio.triggerHotkey", "vtubestudio.loadModel", "vtubestudio.moveModel", "vtubestudio.setExpression",
            "vtubestudio.removeAllExpressions", "vtubestudio.injectParameters", "vtubestudio.colorTint", "vtubestudio.resetColorTint",
            "vtubestudio.loadItem", "vtubestudio.unloadItem", "vtubestudio.moveItem", "vtubestudio.getCurrentModel", "vtubestudio.getModels",
            "vtubestudio.getHotkeys", "vtubestudio.getExpressions", "vtubestudio.rawRequest",
            "vtubestudio.changeModel", "vtubestudio.loadVfxPreset", "vtubestudio.setVfx", "vtubestudio.setVfxValues", "vtubestudio.randomizeVfx",
            "vtubestudio.getVfx", "vtubestudio.throwItems", "vtubestudio.pinItem", "vtubestudio.unpinItem", "vtubestudio.getItems",
            "vtubestudio.itemAnimation", "vtubestudio.sortItem", "vtubestudio.rainbowTint", "vtubestudio.pickArtMeshes", "vtubestudio.getArtMeshes",
            "vtubestudio.createParameter", "vtubestudio.deleteParameter", "vtubestudio.setParameter", "vtubestudio.stopParameter",
            "vtubestudio.physics", "vtubestudio.getPhysics", "vtubestudio.requestPermission", "vtubestudio.ndi", "vtubestudio.getStatistics",
            "vtubestudio.getSceneLighting", "vtubestudio.getTracking",
            "voicemod.selectVoice", "voicemod.selectRandomVoice", "voicemod.getCurrentVoice", "voicemod.getVoices", "voicemod.setVoiceChanger",
            "voicemod.setHearMyself", "voicemod.setBackgroundEffects", "voicemod.setMute", "voicemod.playSound", "voicemod.stopAllSounds",
            "voicemod.getSounds", "voicemod.setCensorBeep",
            "heartrate.get",
            "streamloots.sendTestEvent", "crowdcontrol.getSession", "crowdcontrol.sendTestEvent",
            .. NowPlayingSubActions.TypeIds, .. SpotifySubActions.TypeIds,
        ];

        public IReadOnlyList<ISubActionHandler> All => handlers;

        public ISubActionHandler Get(string typeId) => _byId[typeId];
    }
}
