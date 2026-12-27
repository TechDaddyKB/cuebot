using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.ViewerQueues;

/// <summary>Registration for the viewer queue. The timer service creates it at start-up, so it hears bans and new streams.</summary>
internal static class ViewerQueueFeatures
{
    public const string Category = "Viewer queue";

    public static IServiceCollection AddViewerQueue(this IServiceCollection services)
    {
        services.AddSingleton(sp => new QueueRoles(sp.GetRequiredService<GroupStore>(), sp.GetRequiredService<ViewerStatusCache>(),
            sp.GetRequiredService<WatchTimeService>(), sp.GetRequiredService<UserRegistry>(), sp.GetRequiredService<AccountStandings>()));
        services.AddSingleton(sp => new ViewerQueue(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>(), sp.GetRequiredService<EventBus>(),
            sp.GetRequiredService<OverlayFeed>(), sp.GetRequiredService<QueueRoles>(), sp.GetRequiredService<AccountLinks>(),
            sp.GetRequiredService<IdentityLinks>(), sp.GetRequiredService<StreamLiveState>()));
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<ViewerQueue>());
        services.AddSingleton<IViewerDataStore>(sp => sp.GetRequiredService<ViewerQueue>());
        services.AddSingleton<ISubActionHandler, JoinQueueStep>();
        services.AddSingleton<ISubActionHandler, LeaveQueueStep>();
        services.AddSingleton<ISubActionHandler, QueuePositionStep>();
        services.AddSingleton<ISubActionHandler, GetQueueStep>();
        services.AddSingleton<ISubActionHandler, TakeFromQueueStep>();
        services.AddSingleton<ISubActionHandler, MoveInQueueStep>();
        services.AddSingleton<ISubActionHandler, ClearQueueStep>();
        services.AddSingleton<ISubActionHandler, OpenQueueStep>();
        services.AddSingleton<ITriggerProvider, ViewerQueueTriggers>();
        return services;
    }
}

internal sealed class ViewerQueueTriggers(ChatHub hub) : ITriggerProvider
{
    public IEnumerable<ITriggerType> GetTriggers() =>
    [
        About(ViewerQueueEvents.Joined, "Viewer joined the queue"),
        About(ViewerQueueEvents.Left, "Viewer left the queue"),
        About(ViewerQueueEvents.Taken, "Viewer taken from the queue"),
        new EventTriggerType(ViewerQueueEvents.Opened, ViewerQueueFeatures.Category, "Viewer queue opened", ViewerQueueEvents.Opened),
        new EventTriggerType(ViewerQueueEvents.Closed, ViewerQueueFeatures.Category, "Viewer queue closed", ViewerQueueEvents.Closed),
    ];

    private EventTriggerType About(string type, string name) => new(type, ViewerQueueFeatures.Category, name, type,
        [UserParameters.Platform(hub)], (e, s, _) => UserParameters.PlatformMatches(e.Args, s["platform"]));
}
