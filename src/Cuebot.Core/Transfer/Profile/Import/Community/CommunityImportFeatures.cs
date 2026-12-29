using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Users.YouTube;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Registers what the import brings over about the community: points, quotes and viewers.</summary>
internal static class CommunityImportFeatures
{
    public static IServiceCollection AddCommunityImport(this IServiceCollection services)
    {
        services.AddSingleton(sp => new ImportedViewers(new(sp.GetRequiredService<PointsService>(), sp.GetRequiredService<UserVariables>(), sp.GetRequiredService<WatchTimeService>(),
            sp.GetRequiredService<AccountLinks>(), sp.GetRequiredService<GroupStore>(), sp.GetRequiredService<ViewerNotes>(), sp.GetRequiredService<YouTubeViewerKeeper>(),
            sp.GetRequiredService<UserRegistry>(), sp.GetRequiredService<Chat.AutoModeration.AutoModService>()), sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IViewerDataStore>(sp => sp.GetRequiredService<ImportedViewers>());
        services.AddSingleton(sp => new CurrencyImport(sp.GetRequiredService<PointsService>(), sp.GetRequiredService<UserVariables>(), sp.GetRequiredService<ImportedViewers>()));
        services.AddSingleton<IProfileImportPart>(sp => sp.GetRequiredService<CurrencyImport>());
        services.AddSingleton<IImportLinks>(sp => sp.GetRequiredService<CurrencyImport>());
        services.AddSingleton<IImportStore>(sp => new CurrencyStore(sp.GetRequiredService<PointsService>()));
        services.AddSingleton<IProfileImportPart, RegularHoursImport>();
        services.AddSingleton<IImportStore>(sp => new RegularHoursStore(sp.GetRequiredService<WatchTimeService>()));
        services.AddSingleton<IProfileImportPart, QuoteImport>();
        services.AddSingleton<IImportStore>(sp => new QuoteImportStore(sp.GetRequiredService<QuoteStore>()));
        services.AddSingleton<IProfileImportPart, ViewerImport>();
        services.AddSingleton<IImportStore>(sp => sp.GetRequiredService<ImportedViewers>());
        return services;
    }
}
