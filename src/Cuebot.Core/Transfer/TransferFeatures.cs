using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Profiles;
using Cuebot.Core.Scripting;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer;

/// <summary>Registers import/export (Cuebot bundles and Streamer.bot import strings).</summary>
public static class TransferFeatures
{
    public static IServiceCollection AddTransferFeatures(this IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(TransferService))) return services; // idempotent
        services.AddSingleton(sp => new TransferService(
            sp.GetRequiredService<ProfileService>(), sp.GetRequiredService<CommandStore>(), sp.GetRequiredService<GlobalVariables>(),
            // The registry is read lazily: it is built from handlers that need ScriptApi, which includes our script functions.
            () => sp.GetService<Registry>(), sp.GetService<AppPaths>(), sp.GetService<AppLog>(),
            () => sp.GetServices<IImportDependencySource>())
        {
            ActiveProfile = () => sp.GetService<ProfileSwitcher>() is { } switcher ? (switcher.Current?.Id, switcher.IsSwitching) : (null, false),
        });
        services.AddSingleton<Func<SourceTextServices>>(sp => () => new(
            sp.GetService<Users.UserRegistry>(), sp.GetService<Points.PointsService>(), sp.GetService<Quotes.QuoteStore>(),
            sp.GetService<Chat.ChatHub>(), sp.GetService<Users.AccountLinks>(), sp.GetServices<ISourceTextProvider>(),
            sp.GetService<Users.WatchTime.WatchTimeService>(), sp.GetService<Users.ViewerNotes>(), sp.GetService<ViewerQueues.ViewerQueue>())
        {
            LeftOut = (platform, id, name) => sp.GetService<Profile.Import.ImportedViewers>()?.State.Group is { } group &&
                sp.GetService<Users.GroupStore>()?.GroupsOf(platform, id, name).Contains(group, StringComparer.OrdinalIgnoreCase) == true,
        });
        services.AddSingleton(sp => new Profile.SourceProfileReader(sp.GetRequiredService<AppPaths>(), sp.GetService<AppLog>()));
        services.AddProfileImport();
        services.AddStreamerBotCommunityParts();
        services.AddSingleton(sp => new StreamerBot.Folder.StreamerBotFolderImport(sp.GetRequiredService<TransferService>(),
            sp.GetServices<StreamerBot.Folder.IStreamerBotPart>, sp.GetRequiredService<AppLog>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotSupportPart(sp.GetRequiredService<Spending.SpendingLedger>(),
            sp.GetRequiredService<Users.UserRegistry>(), sp.GetRequiredService<Users.YouTube.YouTubeViewerKeeper>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotHistoryPart(sp.GetRequiredService<Variables.UserVariables>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotWatchersPart(sp.GetRequiredService<SystemTools.WatcherService>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotEmotesPart(sp.GetRequiredService<Storage.JsonFile<Chat.Emotes.EmoteSettings>>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotCreditsPart(sp.GetRequiredService<Credits.CreditsCollector>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart, StreamerBot.Folder.StreamerBotLeftoversPart>();
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotFilesPart(sp.GetRequiredService<ProfileService>(), sp.GetRequiredService<AppPaths>()));
        services.AddSingleton<StreamerBot.Folder.IStreamerBotPart>(sp => new StreamerBot.Folder.StreamerBotSignInsPart(sp.GetRequiredService<ProfileService>(), sp.GetServices<ImportAccount>));
        services.AddSingleton<IImportDependencySource>(sp => new CoreDependencySource(sp.GetServices<ImportAccount>, sp.GetServices<IConnectionStatus>,
            sp.GetService<OverlayStore>, sp.GetService<ElementStore>));
        services.AddSingleton<IScriptFunctionProvider>(sp => new TransferScriptFunctions(sp.GetRequiredService<TransferService>(),
            sp.GetRequiredService<ProfileService>(), sp.GetRequiredService<CommandStore>()));
        return services;
    }
}

/// <summary><c>transfer.export</c>: builds a Cuebot import string from actions, commands and timers named by the script.</summary>
public sealed class TransferScriptFunctions(TransferService transfer, ProfileService profile, CommandStore commands) : IScriptFunctionProvider
{
    public IEnumerable<ScriptFunction> GetFunctions() =>
    [
        new("transfer.export",
            "Build a Cuebot import string (CUEBOT1:…). Names are comma separated; dependencies are included unless includeDependencies is false",
            ["actions", "commands", "timers", "includeDependencies", "name", "author", "description"],
            (_, a, _) => Task.FromResult<object?>(Export(a))),
    ];

    private string Export(JsonElement a)
    {
        var snapshot = profile.Snapshot;
        var selection = new ExportSelection
        {
            IncludeDependencies = a.GetBool("includeDependencies", true),
            Header = new TransferHeader { Name = a.GetString("name"), Author = a.GetString("author"), Description = a.GetString("description") },
        };
        foreach (var name in Names(a, "actions"))
            selection.ActionIds.Add((snapshot.FindAction(name) ?? throw new ScriptException($"No action named '{name}'")).Id);
        foreach (var name in Names(a, "commands"))
            selection.CommandIds.Add((BundleExporter.FindCommand(commands.Snapshot, name) ?? throw new ScriptException($"No command named '{name}'")).Id);
        foreach (var name in Names(a, "timers"))
            selection.TimerIds.Add((BundleExporter.FindTimer(snapshot.Timers, name) ?? throw new ScriptException($"No timer named '{name}'")).Id);
        return transfer.ExportString(selection);
    }

    private static IEnumerable<string> Names(JsonElement a, string key) =>
        a.GetString(key).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
