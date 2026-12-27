using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Points;

namespace Cuebot.Core.ChatGames;

public sealed partial class RoundCoordinator
{
    private void Finish(Round r, List<Action> after, bool cancel = false, bool silent = false)
    {
        var game = r.Game;
        var enough = r.Players.Count >= (game.Versus ? 2 : game.Kind == ChatGameKind.Heist ? game.MinimumPlayers : 1);
        var play = !cancel && enough && Valid(r);
        r.Aborting = true; // a failed settlement retries as a refund, never as a second draw
        if (play && Settle(r, after)) return;
        silent |= r.Players.Any(p => !_points.HasShares(p.Bet)); // never announce an erased player or claim a reset was refunded
        after.Add(_points.ReturnBets(r.Id, r.Currency));
        _rounds.Remove(game.Id);
        foreach (var p in r.Players) p.Admission?.Refund();
        if (!silent) Emit(after, r, r.Players[0], "refunded", game.Refunded);
    }

    private bool Settle(Round r, List<Action> after)
    {
        var game = r.Game;
        var draws = r.Players.Take(game.Versus ? 1 : r.Players.Count).Select(p =>
            _rules.Draw(game, p.Role, p.Bet.Amount, Chance(game, p))).ToArray();
        var payouts = draws.Select((d, i) => (r.Players[i].Bet, d.Gross)).ToList();
        if (game.Versus)
        {
            var other = r.Players[1].Bet;
            var won = draws[0].Index == 0;
            payouts.Add((other, won ? 0m : (decimal)other.Amount * (game.Kind == ChatGameKind.Duel ? 2 : 1)));
        }
        var changes = new List<PointsChange>();
        if (_points.PayBets(r.Id, r.Currency, payouts, game.Versus, changes) is not { } notify) return false;
        _rounds.Remove(game.Id);
        after.Add(notify);
        var total = changes.Sum(c => (decimal)c.NewPoints - c.OldPoints);
        var winners = draws.Select((draw, i) => (draw, i)).Where(x => x.draw.Index == 0)
            .Select(x => r.Players[x.i].Bet.Player.UserName).ToList();
        if (game.Kind == ChatGameKind.Duel && winners.Count == 0) winners.Add(r.Players[1].Bet.Player.UserName);
        for (var i = 0; i < draws.Length; i++)
        {
            var outcome = game.Outcomes[draws[i].Index];
            Emit(after, r, r.Players[i], "outcome", outcome.Reply, outcome.Name, changes[i], draws[i].Reels,
                total, winners, chat: game.Kind != ChatGameKind.Heist);
        }
        if (game.Kind == ChatGameKind.Heist)
        {
            var tier = GameRules.CrewTier(winners.Count, r.Players.Count);
            Emit(after, r, r.Players[0], "finished", game.CrewResults[tier],
                new[] { "None", "Few", "Some", "Most", "All" }[tier], total: total, winners: winners);
        }
        return true;
    }

    private int? Chance(ChatGame game, Player player)
    {
        if (game.Kind != ChatGameKind.Heist) return null;
        var name = game.Outcomes[0].Rates[player.Role].ChanceVariable;
        var v = player.Bet.Player;
        return name.Length > 0 && int.TryParse(Variables?.GetText(v.Platform, v.UserId, name), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var chance) ? chance : null;
    }

    private void Emit(List<Action> after, Round round, Player p, string phase, GameReply reply, string outcome = "",
        PointsChange? change = null, string reels = "", decimal total = 0, List<string>? winners = null, bool chat = true)
    {
        var game = round.Game;
        var v = p.Bet.Player;
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["game"] = game.Name, ["gameId"] = game.Id.ToString(), ["roundId"] = round.Id.ToString(),
            ["phase"] = phase, ["outcome"] = outcome, ["command"] = game.Command, ["seconds"] = game.Seconds,
            ["platform"] = v.Platform, ["user"] = v.UserName, ["userName"] = v.UserName, ["userId"] = v.UserId,
            ["targetName"] = round.Target?.UserName ?? "", ["targetUserId"] = round.Target?.UserId ?? "",
            ["currency"] = round.Currency.Name, ["bet"] = p.Bet.Amount, ["players"] = round.Players.Count,
            ["pot"] = round.Players.Sum(x => (decimal)x.Bet.Amount), ["reels"] = reels,
            ["balance"] = change?.NewPoints ?? (phase == "refunded" ? null : _points.Get(v.Platform, v.UserId, round.Currency.VariableName)),
            ["payout"] = change is null ? 0 : change.NewPoints - change.OldPoints, ["totalPayout"] = total,
            ["winners"] = string.Join(", ", winners ?? []), ["winnerCount"] = winners?.Count ?? 0,
            ["winner"] = winners?.FirstOrDefault() ?? "",
        };
        var type = phase switch { "outcome" => "chatGame.outcome", "refunded" => "chatGame.refunded", _ => "chatGame.phase" };
        after.Add(() =>
        {
            var e = new BotEvent(type, args);
            _bus.Publish(e);
            if (reply.ActionId is Guid id && _profile.Snapshot.FindAction(id) is { Enabled: true } action &&
                ActionReadiness.Of(_profile.Snapshot, action) is null && Engine is not null)
                _ = Engine().RunAsync(action, args, source: "Chat games");
            if (chat && !string.IsNullOrWhiteSpace(reply.Text))
                _ = Say(v.Platform, VariableResolver.Resolve(reply.Text, args));
        });
    }

    // One chat message at most. A long list of winners must not be refused by the platform or fill the chat.
    private static string Short(string text, string platform)
    {
        var limit = platform is "youtube" or "rumble" ? 200 : 500;
        if (text.Length <= limit) return text;
        var end = 0;
        while (end + StringInfo.GetNextTextElementLength(text, end) is var next && next < limit) end = next;
        return text[..end].TrimEnd() + "…";
    }

    private async Task Say(string platform, string text)
    {
        if (Send is null) return;
        try { await Send(platform, Short(text.ReplaceLineEndings(" "), platform)).ConfigureAwait(false); }
        catch (Exception ex) { _log.Warn("Chat games", $"Could not send the game message: {ex.Message}"); }
    }
}
