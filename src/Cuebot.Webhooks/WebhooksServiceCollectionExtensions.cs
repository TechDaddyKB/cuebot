using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Cuebot.Core.Webhooks;
using Cuebot.Webhooks.Outgoing;
using Cuebot.Webhooks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Webhooks;

/// <summary>Registers the webhook services (Ko-fi, Patreon, Fourthwall, Shopify, Throne, Buy Me a Coffee, custom hooks).</summary>
public static class WebhooksServiceCollectionExtensions
{
    /// <summary>
    /// Adds settings (webhooks.json), one <see cref="IWebhookHandler"/> per service (routes kofi, patreon,
    /// fourthwall, shopify, throne, buymeacoffee, custom; each also registered as its concrete type and in <see cref="WebhookServices"/>),
    /// their activity-feed adapters, triggers and script functions. Nothing to start: handlers only react to deliveries.
    /// </summary>
    public static IServiceCollection AddWebhooks(this IServiceCollection services)
    {
        services.AddSettingsFile<WebhooksSettings>("webhooks.json");
        // Ids already handled, on disk so a delivery the own relay replays after a crash or quit is not counted twice.
        services.AddSingleton(sp => new RecentIds(path: sp.GetRequiredService<AppPaths>().File("webhooks-seen.json")));
        services.AddSingleton(sp => new KofiTracker(sp.GetRequiredService<JsonFile<WebhooksSettings>>(), sp.GetRequiredService<EventBus>(),
            sp.GetRequiredService<AppLog>(), sp.GetRequiredService<AppPaths>().File("kofi.json")));
        services.AddSingleton<Cuebot.Core.Overlays.Session.ISessionDataSource>(sp => sp.GetRequiredService<KofiTracker>());
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<KofiTracker>());
        Add<KofiWebhookHandler>(services, (s, b, l) => new KofiWebhookHandler(s, b, l), (sp, h) => h.Tracker = sp.GetRequiredService<KofiTracker>());
        services.AddSingleton(sp => new PatreonTracker(sp.GetRequiredService<JsonFile<WebhooksSettings>>(), sp.GetRequiredService<AppLog>(),
            sp.GetService<HttpClient>(), sp.GetRequiredService<AppPaths>().File("patreon.json"))
        {
            Globals = sp.GetService<Cuebot.Core.Actions.GlobalVariables>(),
            UserVariables = sp.GetService<Cuebot.Core.Variables.UserVariables>(),
            Users = sp.GetService<Cuebot.Core.Users.UserRegistry>(),
        });
        services.AddSingleton<Cuebot.Core.Overlays.Session.ISessionDataSource>(sp => sp.GetRequiredService<PatreonTracker>());
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<PatreonTracker>());
        Add<PatreonWebhookHandler>(services, (s, b, l) => new PatreonWebhookHandler(s, b, l), (sp, h) => h.Tracker = sp.GetRequiredService<PatreonTracker>());
        services.AddSingleton(sp => new FourthwallTracker(sp.GetRequiredService<JsonFile<WebhooksSettings>>(), sp.GetRequiredService<AppLog>(),
            sp.GetService<HttpClient>(), sp.GetRequiredService<AppPaths>().File("fourthwall.json"))
        {
            Globals = sp.GetService<Cuebot.Core.Actions.GlobalVariables>(),
        });
        services.AddSingleton<Cuebot.Core.Overlays.Session.ISessionDataSource>(sp => sp.GetRequiredService<FourthwallTracker>());
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<FourthwallTracker>());
        Add<FourthwallWebhookHandler>(services, (s, b, l) => new FourthwallWebhookHandler(s, b, l), (sp, h) =>
        {
            var tracker = sp.GetRequiredService<FourthwallTracker>();
            h.Tracker = tracker;
            tracker.Replay = h.ReplayAsync;
            // Gift draw entries from Twitch chat and the Twitch stream going live / offline.
            sp.GetRequiredService<EventBus>().Subscribe(tracker.OnEvent);
        });
        services.AddSingleton(sp => new ShopifyTracker(sp.GetRequiredService<JsonFile<WebhooksSettings>>(), sp.GetRequiredService<AppLog>(),
            sp.GetService<HttpClient>(), sp.GetRequiredService<AppPaths>().File("shopify.json")));
        services.AddSingleton<Cuebot.Core.Overlays.Session.ISessionDataSource>(sp => sp.GetRequiredService<ShopifyTracker>());
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<ShopifyTracker>());
        Add<ShopifyWebhookHandler>(services, (s, b, l) => new ShopifyWebhookHandler(s, b, l), (sp, h) =>
        {
            var tracker = sp.GetRequiredService<ShopifyTracker>();
            h.Tracker = tracker;
            tracker.Replay = h.ReplayAsync;
            // A stream going live starts the merch counter again.
            sp.GetRequiredService<EventBus>().Subscribe(tracker.OnEvent);
        });
        Add<ThroneWebhookHandler>(services, (s, b, l) => new ThroneWebhookHandler(s, b, l));
        Add<BuyMeACoffeeWebhookHandler>(services, (s, b, l) => new BuyMeACoffeeWebhookHandler(s, b, l));
        Add<CustomWebhookHandler>(services, (s, b, l) => new CustomWebhookHandler(s, b, l));
        services.AddSingleton<WebhookServices>();
        foreach (var adapter in WebhookChatAdapter.All()) services.AddSingleton<IChatEventAdapter>(adapter);
        foreach (var adapter in WebhookOverlayAdapter.All()) services.AddSingleton<Cuebot.Core.Overlays.Events.IOverlayEventAdapter>(adapter);
        services.AddSingleton<ITriggerProvider, KofiTriggers>();
        services.AddSingleton<ITriggerProvider>(sp => new PatreonTriggers(sp.GetRequiredService<PatreonTracker>()));
        services.AddSingleton<ITriggerProvider, ShopifyTriggers>();
        services.AddSingleton<ITriggerProvider, FourthwallTriggers>();
        services.AddSingleton<ITriggerProvider, ThroneTriggers>();
        services.AddSingleton<ITriggerProvider, BuyMeACoffeeTriggers>();
        services.AddSingleton<ITriggerProvider, CustomWebhookTriggers>();
        services.AddSingleton<IScriptFunctionProvider, WebhooksScriptFunctions>();
        services.AddSingleton<IScriptFunctionProvider>(sp => new KofiScriptFunctions(sp.GetRequiredService<KofiTracker>()));
        services.AddSingleton(sp => new KofiSubActionSet(KofiSubActions.Create(sp.GetRequiredService<KofiTracker>())));
        foreach (var typeId in KofiSubActionSet.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<KofiSubActionSet>().Get(typeId));
        services.AddSingleton<IScriptFunctionProvider>(sp => new FourthwallScriptFunctions(sp.GetRequiredService<FourthwallTracker>()));
        services.AddSingleton(sp => new FourthwallSubActionSet(FourthwallSubActions.Create(sp.GetRequiredService<FourthwallTracker>())));
        foreach (var typeId in FourthwallSubActions.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<FourthwallSubActionSet>().Get(typeId));
        services.AddSingleton<IScriptFunctionProvider>(sp => new ShopifyScriptFunctions(sp.GetRequiredService<ShopifyTracker>()));
        services.AddSingleton(sp => new ShopifySubActionSet(ShopifySubActions.Create(sp.GetRequiredService<ShopifyTracker>())));
        foreach (var typeId in ShopifySubActions.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<ShopifySubActionSet>().Get(typeId));
        services.AddSingleton<IScriptFunctionProvider>(sp => new PatreonScriptFunctions(sp.GetRequiredService<PatreonTracker>()));
        services.AddSingleton(sp => new PatreonSubActionSet(PatreonSubActions.Create(sp.GetRequiredService<PatreonTracker>())));
        foreach (var typeId in PatreonSubActions.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<PatreonSubActionSet>().Get(typeId));

        // Outgoing webhooks: Discord Basic Webhook, IFTTT Notification (Basic / Advanced). One registration per
        // sub-action so the Registry sees each one.
        services.AddSingleton(sp => new DiscordWebhookClient(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(sp => new IftttWebhookClient(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(sp => new OutgoingSubActionSet(OutgoingWebhookSubActions.Create(sp.GetRequiredService<DiscordWebhookClient>(),
            sp.GetRequiredService<IftttWebhookClient>(), sp.GetRequiredService<JsonFile<WebhooksSettings>>())));
        foreach (var typeId in OutgoingWebhookSubActions.TypeIds)
            services.AddSingleton<ISubActionHandler>(sp => sp.GetRequiredService<OutgoingSubActionSet>().Get(typeId));
        return services;
    }

    private static void Add<T>(IServiceCollection services, Func<JsonFile<WebhooksSettings>, EventBus, AppLog, T> create,
        Action<IServiceProvider, T>? setUp = null)
        where T : WebhookServiceBase
    {
        services.AddSingleton(sp =>
        {
            var handler = create(sp.GetRequiredService<JsonFile<WebhooksSettings>>(), sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>());
            handler.Seen = sp.GetRequiredService<RecentIds>();
            setUp?.Invoke(sp, handler);
            return handler;
        });
        services.AddSingleton<IWebhookHandler>(sp => sp.GetRequiredService<T>());
    }
}

/// <summary>The Ko-fi sub-actions, made once so each DI registration hands out the same instance.</summary>
internal sealed class KofiSubActionSet(IReadOnlyList<ISubActionHandler> steps)
{
    public static readonly string[] TypeIds =
    [
        "kofi.getGoal", "kofi.setGoal", "kofi.addToGoal", "kofi.resetGoal",
        "kofi.addCommission", "kofi.completeCommission", "kofi.getCommissions", "kofi.clearCommissions",
    ];

    public ISubActionHandler Get(string typeId) => steps.Single(s => s.TypeId == typeId);
}

/// <summary>All webhook services, in page order (for the Webhooks page and script functions).</summary>
public sealed class WebhookServices(
    KofiWebhookHandler kofi, PatreonWebhookHandler patreon, FourthwallWebhookHandler fourthwall,
    ShopifyWebhookHandler shopify, ThroneWebhookHandler throne, BuyMeACoffeeWebhookHandler buyMeACoffee,
    CustomWebhookHandler custom, JsonFile<WebhooksSettings> settings)
{
    public KofiWebhookHandler Kofi { get; } = kofi;
    public PatreonWebhookHandler Patreon { get; } = patreon;
    public FourthwallWebhookHandler Fourthwall { get; } = fourthwall;
    public ShopifyWebhookHandler Shopify { get; } = shopify;
    public ThroneWebhookHandler Throne { get; } = throne;
    public BuyMeACoffeeWebhookHandler BuyMeACoffee { get; } = buyMeACoffee;
    public CustomWebhookHandler Custom { get; } = custom;

    public IReadOnlyList<WebhookServiceBase> All => [Kofi, Patreon, Fourthwall, Shopify, Throne, BuyMeACoffee, Custom];

    /// <summary>
    /// Outgoing: the IFTTT Webhooks key the IFTTT Notification steps use when they give none. Saved as a secret
    /// (encrypted, never in webhooks.json itself); setting it trims and saves.
    /// </summary>
    public string IftttKey
    {
        get => settings.Value.IftttKey;
        set
        {
            var trimmed = value.Trim();
            if (trimmed == settings.Value.IftttKey) return;
            settings.Value.IftttKey = trimmed;
            settings.ScheduleSave();
        }
    }

    public WebhookServiceBase? Find(string service) =>
        All.FirstOrDefault(s => string.Equals(s.Service, service.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Script functions: <c>webhooks.sendTestEvent</c>, <c>webhooks.status</c>.</summary>
internal sealed class WebhooksScriptFunctions(WebhookServices services) : IScriptFunctionProvider
{
    public IEnumerable<ScriptFunction> GetFunctions() =>
    [
        new("webhooks.sendTestEvent", "Publish a local test event for a webhook service (kofi, patreon, fourthwall, shopify, throne, buymeacoffee, custom) and kind",
            ["service", "kind"], (_, args, _) =>
            {
                var service = services.Find(args.GetString("service"));
                var kind = args.GetString("kind");
                if (service is null) return Task.FromResult<object?>(false);
                if (kind.Length == 0) kind = service.TestEventKinds.FirstOrDefault() ?? "";
                return Task.FromResult<object?>(service.SendTestEvent(kind));
            }),
        new("webhooks.status", "Configured/enabled state and last delivery of each webhook service", [], (_, _, _) =>
            Task.FromResult<object?>(services.All.Select(s => new
            {
                service = s.Service,
                name = s.DisplayName,
                configured = s.IsConfigured,
                enabled = s.Enabled,
                lastDelivery = s.LastDelivery?.Time,
                lastOutcome = s.LastDelivery?.Outcome.ToString(),
                testKinds = s.TestEventKinds,
            }).ToArray())),
    ];
}
