using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Registers the import of another bot's profile. A module adds what it can bring over with an
/// <see cref="ISourceStepTranslator"/>, an <see cref="ISourceStartTranslator"/>, an <see cref="IProfileImportPart"/> or an
/// <see cref="IImportStore"/>. The last translator for a kind wins. Parts run in order and each store needs its own kind.
/// </summary>
public static class ProfileImportFeatures
{
    public static IServiceCollection AddProfileImport(this IServiceCollection services)
    {
        services.TryAddSingleton<ISourceTextConverter, SourceTextConverter>();
        services.AddSingleton<IImportStore, ModerationStore>();
        services.AddSingleton<IProfileImportPart, ModerationImport>();
        services.AddCommunityImport();
        services.AddSingleton<IImportStore, GameStore>();
        services.AddSingleton<ISourceStepTranslator, ChatStep>();
        services.AddSingleton<ISourceStepTranslator, WaitStep>();
        services.AddSingleton<ISourceStepTranslator, ContainerSteps>();
        services.AddSingleton<ISourceStepTranslator, CounterStep>();
        services.AddSingleton<ISourceStepTranslator, SetTextStep>();
        services.AddSingleton<ISourceStepTranslator, ConditionStep>();
        services.AddSingleton<ISourceStepTranslator, CommandStep>();
        services.AddSingleton<ISourceStepTranslator, SystemSteps>();
        services.AddSingleton<ISourceStepTranslator, FileStep>();
        services.AddSingleton<ISourceStepTranslator, ViewerSteps>();
        services.AddSingleton<ISourceStepTranslator, AudioSteps>();
        services.AddSingleton<ISourceStepTranslator, QueueSteps>();
        services.AddSingleton<ISourceStartTranslator, CommandStarts>();
        services.AddSingleton<IImportStore, HotkeyImportStore>();
        services.AddSingleton<Func<CommandService>>(sp => sp.GetRequiredService<CommandService>);
        services.AddServiceSteps();
        OverlayImport.Register(services);
        ViewerQueueImport.Register(services);
        services.AddSingleton<IProfileImportPart, CounterImport>();
        services.AddSingleton<IProfileImportPart>(sp => new CommandImport(sp.GetServices<ISourceStepTranslator>(), sp.GetServices<ISourceStartTranslator>(),
            sp.GetRequiredService<ISourceTextConverter>(), sp.GetRequiredService<IImportLinks>(),
            sp.GetService<ChatGames.RoundCoordinator>()?.Reserved));
        services.AddSingleton<IProfileImportPart, TimerImport>();
        services.AddSingleton(sp => new ProfileImportService(sp.GetRequiredService<ProfileService>(), sp.GetRequiredService<CommandStore>(),
            sp.GetRequiredService<GlobalVariables>(), sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>(),
            sp.GetServices<IProfileImportPart>, sp.GetServices<IImportStore>(), links: sp.GetRequiredService<IImportLinks>(), voices: () => sp.GetService<IImportAudio>()?.Inventory())
        {
            QueueIsJoining = () => sp.GetService<Variables.UserVariables>() is { } balances && balances.Locked(() => balances.Bets.Any(b => b.QueuePrice)),
            GameIsOpen = () => sp.GetService<Variables.UserVariables>() is { } variables && variables.Locked(() => variables.Bets.Count > 0),
            WheelIsOpen = () => sp.GetService<Overlays.Wheels.WheelService>()?.IsOpen == true,
            Hold = sp.GetRequiredService<Events.EventBus>().HoldAsync,
            ActiveProfile = () => sp.GetService<ProfileSwitcher>() is { } switcher ? (switcher.Current?.Id, switcher.IsSwitching) : (null, false),
        });
        return services;
    }
}
