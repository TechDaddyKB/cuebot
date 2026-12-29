using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Cuebot.Twitch.Triggers;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Twitch;

/// <summary>Registers the Twitch module.</summary>
public static class TwitchServiceCollectionExtensions
{
    /// <summary>Adds Twitch settings (twitch.json), <see cref="TwitchService"/>, triggers, sub-actions and script functions.</summary>
    public static IServiceCollection AddTwitch(this IServiceCollection services)
    {
        services.AddSettingsFile<TwitchSettings>("twitch.json");
        services.AddSingleton(sp => new TwitchService(
            sp.GetRequiredService<JsonFile<TwitchSettings>>(),
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<EventBus>(),
            sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<TwitchService>());
        services.AddSingleton(sp => new Cuebot.Core.Transfer.ImportAccount("Twitch", () => sp.GetRequiredService<TwitchService>().IsAuthorized, CanChat: true));
        services.AddSingleton(sp => new Cuebot.Core.Transfer.ImportAccount("Twitch bot", () => sp.GetRequiredService<TwitchService>().IsBotAuthorized));
        services.AddSingleton<Cuebot.Core.Chat.IStreamLiveStatus>(sp => sp.GetRequiredService<TwitchService>());
        services.AddSingleton<Cuebot.Core.Users.WatchTime.IViewerListSource>(sp => sp.GetRequiredService<TwitchService>());
        services.AddSingleton<Cuebot.Core.Transfer.Profile.Import.ISourceTextProvider, TwitchSourceText>();
        services.AddSingleton<Cuebot.Core.Transfer.StreamerBot.Folder.IStreamerBotPart, Transfer.StreamerBotTwitchRewardsPart>();
        services.AddSingleton<Cuebot.Core.Transfer.StreamerBot.Folder.IStreamerBotPart, Transfer.StreamerBotSubCounterPart>();
        services.AddSingleton<Cuebot.Core.Games.IStreamCategoryTarget>(sp => new TwitchCategoryTarget(sp.GetRequiredService<TwitchService>()));
        services.AddSingleton<Cuebot.Core.Rewards.IChannelRewards>(sp => new TwitchChannelRewards(sp.GetRequiredService<TwitchService>()));
        services.AddSingleton<ITriggerProvider>(sp =>
            new TwitchTriggers(TimeProvider.System, () => sp.GetRequiredService<TwitchService>().CustomPowerUpTitles,
                () => sp.GetRequiredService<TwitchService>().Api.RewardTitles,
                () => sp.GetService<Cuebot.Core.Chat.AccountStandings>()));
        foreach (var spec in TwitchSubActions.All)
            services.AddSingleton<ISubActionHandler>(sp => new TwitchSubAction(spec, () => sp.GetRequiredService<TwitchService>().Api));
        services.AddSingleton<IScriptFunctionProvider, TwitchScriptFunctions>();
        services.AddSingleton<Cuebot.Core.Chat.IChatEventAdapter, TwitchChatAdapter>();
        services.AddSingleton<Cuebot.Core.Overlays.Events.IOverlayEventAdapter>(sp => new TwitchOverlayAdapter(sp.GetRequiredService<TwitchService>()));
        services.AddSingleton<Cuebot.Core.Polls.IPollAdapter, TwitchPollAdapter>();
        services.AddSingleton<Cuebot.Core.Chat.IChatSender, TwitchChatSender>();
        services.AddSingleton<Cuebot.Core.Chat.Moderation.IChatModerator>(sp =>
        {
            var twitch = sp.GetRequiredService<TwitchService>();
            var moderator = new TwitchChatModerator(() => twitch.Api, () => twitch.State == Cuebot.Core.ConnectionState.Connected && twitch.IsAuthorized);
            // Held messages, Shield Mode and suspicious users come from the Twitch events.
            sp.GetRequiredService<EventBus>().Subscribe(moderator.OnEvent);
            twitch.StatusChanged += () =>
            {
                if (twitch.State == Cuebot.Core.ConnectionState.Connected) _ = moderator.RefreshAsync();
            };
            return moderator;
        });
        services.AddSingleton<Cuebot.Core.Chat.Moderation.IProtectedAccounts>(sp =>
            new TwitchProtectedAccounts(() => sp.GetRequiredService<TwitchService>().Api));
        services.AddSingleton<Cuebot.Core.Chat.Moderation.IChannelRoles>(sp =>
            new TwitchChannelRoles(() => sp.GetRequiredService<TwitchService>().Api, sp.GetRequiredService<AppLog>()));
        services.AddSingleton<Cuebot.Core.Commands.IViewerStatusSource>(sp => new TwitchViewerStatus(() => sp.GetRequiredService<TwitchService>().Api));
        services.AddSingleton<Cuebot.Core.Chat.IBanListSource>(sp => new TwitchViewerStatus(() => sp.GetRequiredService<TwitchService>().Api));
        services.AddSingleton<Cuebot.Core.Chat.AutoModeration.IAccountAgeSource>(sp => new TwitchViewerStatus(() => sp.GetRequiredService<TwitchService>().Api));
        return services;
    }
}
