using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Registers what the import brings over about the community: points, quotes and viewers.</summary>
internal static class CommunityImportFeatures
{
    public static IServiceCollection AddCommunityImport(this IServiceCollection services)
    {
        services.AddSingleton(sp => new CurrencyImport(sp.GetRequiredService<PointsService>(), sp.GetRequiredService<UserVariables>()));
        services.AddSingleton<IProfileImportPart>(sp => sp.GetRequiredService<CurrencyImport>());
        services.AddSingleton<IImportLinks>(sp => sp.GetRequiredService<CurrencyImport>());
        services.AddSingleton<IImportStore>(sp => new CurrencyStore(sp.GetRequiredService<PointsService>()));
        services.AddSingleton<IProfileImportPart, RegularHoursImport>();
        services.AddSingleton<IImportStore>(sp => new RegularHoursStore(sp.GetRequiredService<WatchTimeService>()));
        services.AddSingleton<IProfileImportPart, QuoteImport>();
        services.AddSingleton<IImportStore>(sp => new QuoteImportStore(sp.GetRequiredService<QuoteStore>()));
        return services;
    }
}
