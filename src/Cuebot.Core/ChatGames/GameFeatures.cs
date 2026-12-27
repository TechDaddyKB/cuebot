using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Polls;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.ChatGames;

internal static class GameFeatures
{
    public static IServiceCollection AddChatGames(this IServiceCollection services)
    {
        services.AddSingleton(sp => new RoundCoordinator(sp.GetRequiredService<ProfileService>(), sp.GetRequiredService<PointsService>(),
            sp.GetRequiredService<EventBus>(), sp.GetRequiredService<AppLog>(), sp.GetRequiredService<CommandRequirements>())
        {
            Variables = sp.GetRequiredService<UserVariables>(),
            Standings = sp.GetRequiredService<AccountStandings>(),
            Engine = sp.GetRequiredService<ActionEngine>,
            Send = (platform, text) => sp.GetRequiredService<ChatHub>().SendAsync(platform, text),
            Reserved = () => ReservedWords(sp),
        });
        services.AddSingleton<IPeriodicService>(sp => sp.GetRequiredService<RoundCoordinator>());
        services.AddSingleton<IViewerDataStore>(sp => sp.GetRequiredService<RoundCoordinator>());
        foreach (var step in new[] { "close", "cancel", "status" })
            services.AddSingleton<ISubActionHandler>(sp => new GameStep(sp.GetRequiredService<RoundCoordinator>(), sp.GetRequiredService<ProfileService>(), step));
        foreach (var (id, label) in new[] { ("phase", "Chat game progress"), ("outcome", "Chat game result"), ("refunded", "Chat game refunded") })
            services.AddSingleton<ITriggerType>(new EventTriggerType("chatGame." + id, "Chat games", label, "chatGame." + id,
                [new("game", "Game"), new("result", "Result or stage")], (e, settings, _) =>
                    Matches(settings["game"], e.Args.GetString("game")) &&
                    Matches(settings["result"], e.Args.GetString(id == "outcome" ? "outcome" : "phase"))));
        return services;
    }

    private static bool Matches(string filter, string value) =>
        string.IsNullOrWhiteSpace(filter) || string.Equals(filter.Trim(), value, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> ReservedWords(IServiceProvider sp)
    {
        var polls = sp.GetRequiredService<ChatPolls>();
        yield return polls.BetCommand;
        yield return polls.VoteCommand;
        var giveaway = sp.GetRequiredService<Giveaways.Giveaways>();
        if (giveaway.Running && giveaway.Snapshot()?["command"]?.GetValue<string>() is { } join) yield return join;
        yield return sp.GetRequiredService<Store.PointsStore>().Command;
        var media = sp.GetRequiredService<Media.MediaRequests>().Settings;
        yield return media.Command;
        yield return media.SkipCommand;
        yield return media.WrongCommand;
        foreach (var c in sp.GetRequiredService<PointsChatCommands>().Settings.Commands.Where(c => c.Enabled))
            foreach (var word in c.WordList()) yield return word;
        foreach (var c in sp.GetRequiredService<CommandStore>().Snapshot.Where(c => c.Enabled && c.Mode == CommandMode.Basic))
            foreach (var word in c.Commands) yield return word.Trim();
        foreach (var a in sp.GetRequiredService<ProfileService>().Snapshot.Actions.Where(a => a.Enabled))
            foreach (var t in a.Triggers.Where(t => t.Enabled && t.Type is "twitch.command" or "rumble.command"))
                yield return t.Settings.GetValueOrDefault("command", "");
    }
}

internal sealed class GameStep(RoundCoordinator rounds, ProfileService profile, string operation) : ISubActionHandler
{
    public string TypeId => "chatGame." + operation;
    public string Category => "Chat games";
    public string DisplayName => operation switch { "close" => "Close chat game", "cancel" => "Cancel chat game", _ => "Get chat game" };
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [new("game", "Game"), new("round", "Round ID")];

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var game = profile.Snapshot.ChatGames.FirstOrDefault(g => string.Equals(p["game"].Trim(), g.Name, StringComparison.OrdinalIgnoreCase));
        var status = game is null ? null : rounds.Status(game.Id);
        context.Args["success"] = status is not null && (string.IsNullOrEmpty(p["round"]) || p["round"] == status.Id.ToString()) &&
            (operation == "status" || rounds.Close(game!.Id, status.Id, operation == "cancel"));
        context.Args["roundId"] = status?.Id.ToString() ?? "";
        context.Args["players"] = status?.Players ?? 0;
        context.Args["pot"] = status?.Held ?? 0;
        return Task.FromResult(SubActionResult.Next);
    }
}
