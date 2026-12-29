using Cuebot.Core.Actions;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays.Events;
using Cuebot.Core.Overlays.Session;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Overlays;

/// <summary>
/// Registration for overlays: overlays.json, elements.json, the asset folder, the feed to overlay pages, the alert queue
/// controls and their sub-actions (with "Show alert"), the bridge that
/// fills it from bot events (platform modules add <see cref="IOverlayEventAdapter"/>s) and the stream totals
/// (session-data.json). The app creates the bridge and the totals at startup.
/// </summary>
public static class OverlayFeatures
{
    public static IServiceCollection AddOverlayFeatures(this IServiceCollection services)
    {
        services.AddSingleton(sp => new OverlayStore(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new ElementStore(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new AssetStore(sp.GetRequiredService<AppPaths>()));
        services.AddSingleton(sp => new Widgets.WidgetCodeStore(sp.GetRequiredService<AppPaths>()));
        services.AddSingleton(sp => new Widgets.WidgetKeyValueStore(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new Widgets.WidgetLibrary(sp.GetRequiredService<OverlayStore>(), sp.GetRequiredService<ElementStore>(),
            sp.GetRequiredService<Widgets.WidgetCodeStore>()));
        services.AddSingleton(sp => new Sharing.OverlayPackages(sp.GetRequiredService<OverlayStore>(), sp.GetRequiredService<ElementStore>(),
            sp.GetRequiredService<Widgets.WidgetCodeStore>(), sp.GetRequiredService<AssetStore>(), sp.GetRequiredService<Widgets.WidgetLibrary>()));
        services.AddSingleton(sp => new Sharing.OverlayGallery(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(sp => new OverlayFeed(sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new OverlayAlertQueue(sp.GetRequiredService<OverlayFeed>()));
        services.AddSingleton<ISubActionHandler, AlertQueueSubAction>();
        services.AddSingleton<ISubActionHandler, ShowAlertSubAction>();
        services.AddSingleton<OverlayLive>();
        Wheels.WheelStep.Register(services);
        services.AddSingleton<ISubActionHandler, LayerStep>();
        services.AddSingleton<ISubActionHandler, ShowOnceStep>();
        services.AddSingleton<ISubActionHandler, StopOnceStep>();
        services.AddSingleton(sp => new OverlayEventBridge(sp.GetRequiredService<EventBus>(), sp.GetRequiredService<OverlayFeed>(),
            sp.GetServices<IOverlayEventAdapter>(), sp.GetRequiredService<AppLog>(), sp.GetService<EmoteService>(),
            sp.GetService<Chat.Pronouns.PronounService>(), sp.GetService<Chat.AccountStandings>())
        {
            WidgetStore = sp.GetService<Widgets.WidgetKeyValueStore>(),
        });
        services.AddSingleton(sp => new SessionDataStore(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>(),
            sp.GetRequiredService<EventBus>(), sp.GetRequiredService<OverlayFeed>(), sp.GetRequiredService<OverlayEventBridge>(),
            sources: sp.GetServices<ISessionDataSource>()));
        services.AddSingleton<Users.IViewerDataStore>(sp => sp.GetRequiredService<SessionDataStore>());
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<SessionDataStore>());
        services.AddSingleton<ISubActionHandler, StreamTotalsGetSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsResetSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsSetGoalSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsSetSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsSetLatestSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsSetTopDonationSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsRemoveEventsSubAction>();
        services.AddSingleton<ISubActionHandler, StreamTotalsResetModeSubAction>();
        return services;
    }
}
