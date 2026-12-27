using Cuebot.Core.Actions;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Chat.Pronouns;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Chat;

/// <summary>
/// Registration for chat extras: emotes (7TV/BTTV/FFZ + platform emotes), pronouns, moderation lookup, the mod log,
/// identity links and <see cref="ModerationService"/>.
/// </summary>
public static class ChatExtrasFeatures
{
    public static IServiceCollection AddChatExtrasFeatures(this IServiceCollection services)
    {
        services.AddSettingsFile<EmoteSettings>("emotes.json");
        services.AddSingleton<IEmoteProvider>(sp => new SevenTvEmoteProvider(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IEmoteProvider>(sp => new BttvEmoteProvider(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IEmoteProvider>(sp => new FfzEmoteProvider(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton(sp =>
        {
            // Resolved once: the chat page can still ask for emotes while the app shuts down and the provider is gone.
            var settings = sp.GetRequiredService<JsonFile<EmoteSettings>>();
            return new EmoteService(
                sp.GetRequiredService<Events.EventBus>(),
                sp.GetRequiredService<AppLog>(),
                EmoteDiskCache.For(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>()),
                () => settings.Value,
                sp.GetServices<IEmoteProvider>(),
                sp.GetServices<IEmoteChannelSource>());
        });
        services.AddSingleton<Users.IViewerDataStore>(sp => sp.GetRequiredService<ChatHub>());
        services.AddSingleton<Users.IViewerDataStore>(sp => sp.GetRequiredService<EmoteService>());
        services.AddSingleton<ISubActionHandler, RefreshEmotesSubAction>();
        services.AddSingleton<ITriggerProvider, EmoteTriggers>();
        services.AddSingleton<IScriptFunctionProvider, EmoteScriptFunctions>();

        services.AddSingleton(sp => new PronounService(sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton<ISubActionHandler, AddPronounsSubAction>();
        services.AddSingleton<IScriptFunctionProvider, PronounScriptFunctions>();

        services.AddSingleton(sp => new ChatModerationService(sp.GetServices<IChatModerator>(), sp.GetServices<IChatAnnouncer>()));
        // The mod log (modlog.db in the profile folder, so backups include it) and the one way into moderation.
        services.AddSettingsFile<ModerationSettings>("moderation.json");
        services.AddSingleton(sp => new ModLog(sp.GetRequiredService<AppPaths>().File(ModLog.FileName)));
        // Identity links and notes (phase 4): in the mod log database, behind the streamer's setting (off by default).
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<JsonFile<ModerationSettings>>();
            return new Users.IdentityLinks(sp.GetRequiredService<ModLog>(), () => settings.Value, sp.GetServices<IProtectedAccounts>(),
                sp.GetServices<IChannelRoles>(), sp.GetService<Users.UserRegistry>(), sp.GetService<ChatHub>(), sp.GetServices<Users.IAccountLookup>(),
                sp.GetRequiredService<AppLog>(), youTube: sp.GetService<Users.YouTube.YouTubeViewerKeeper>());
        });
        services.AddSingleton<Users.IPersonDataStore>(sp => sp.GetRequiredService<Users.IdentityLinks>());
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<JsonFile<ModerationSettings>>();
            return new ModerationService(sp.GetRequiredService<ChatModerationService>(), sp.GetRequiredService<ModLog>(),
                sp.GetService<ChatHub>(), sp.GetServices<IProtectedAccounts>(), sp.GetServices<IPlatformQuota>(),
                sp.GetServices<IChannelRoles>(), () => settings.Value, sp.GetRequiredService<AppLog>())
            {
                Links = sp.GetRequiredService<Users.IdentityLinks>(),
            };
        });
        // Resolved when the step runs: the platform moderators depend on services that need the step registry.
        services.AddSingleton<ISubActionHandler>(sp => new ModerateSubAction(sp.GetRequiredService<ModerationService>,
            () => sp.GetService<Users.UserRegistry>()));
        return services;
    }
}
