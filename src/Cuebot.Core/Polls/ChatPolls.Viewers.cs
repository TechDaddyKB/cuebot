using Cuebot.Core.Users;

namespace Cuebot.Core.Polls;

/// <summary>What a running poll or prediction keeps about viewers.</summary>
public sealed partial class ChatPolls
{
    string IViewerDataStore.Name => "polls and bets";

    /// <summary>A bet may still pay out, so it is worth keeping someone for; a vote is not.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
        {
            var bets = (Doc.Prediction?.Bets.Values ?? Enumerable.Empty<ChatBet>())
                .Where(b => b.UserId.Length > 0 && string.Equals(b.Platform, platform, StringComparison.OrdinalIgnoreCase))
                .Select(b => new ViewerHolding(b.UserId, b.UserName, true));
            var prefix = platform.ToLowerInvariant() + ":";
            var votes = (Doc.Poll?.Votes.Keys ?? Enumerable.Empty<string>()).Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
                .Select(k => new ViewerHolding(k[prefix.Length..], "", false));
            return bets.Concat(votes).ToArray();
        }
    }

    /// <summary>The vote and the bet stay without a name, so the result and the pot do not change for the others.</summary>
    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var count = 0;
            if (Doc.Poll is { } poll)
                foreach (var (key, choice) in poll.Votes.ToArray())
                {
                    var colon = key.IndexOf(':');
                    if (colon <= 0 || !match(new ViewerRef(key[..colon], key[(colon + 1)..], ""))) continue;
                    poll.Votes.Remove(key);
                    poll.Votes[Nobody()] = choice;
                    count++;
                }
            if (Doc.Prediction is { } prediction)
                foreach (var (key, bet) in prediction.Bets.ToArray())
                {
                    if (bet.UserId.Length == 0 || !match(new ViewerRef(bet.Platform, bet.UserId, bet.UserName))) continue;
                    prediction.Bets.Remove(key);
                    prediction.Bets[Nobody()] = new ChatBet { Outcome = bet.Outcome, Amount = bet.Amount };
                    count++;
                }
            if (count > 0) Save();
            return count;
        }

        static string Nobody() => "erased:" + Guid.NewGuid().ToString("N");
    }

    /// <summary>What a bet pays goes to the linked account.</summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            if (Doc.Prediction is not { } prediction) return;
            var changed = false;
            var to = moves.ToDictionary(m => m.From.Key, m => m.To);
            foreach (var (key, bet) in prediction.Bets.ToArray())
            {
                if (bet.UserId.Length == 0 || !to.TryGetValue(UserRecord.KeyOf(bet.Platform, bet.UserId, bet.UserName), out var other)) continue;
                prediction.Bets.Remove(key);
                (bet.Platform, bet.UserId, bet.UserName) = (other.Platform, other.UserId, other.UserName);
                var otherKey = $"{other.Platform.ToLowerInvariant()}:{other.UserId}";
                if (!prediction.Bets.TryGetValue(otherKey, out var theirs)) prediction.Bets[otherKey] = bet;
                else if (theirs.Outcome == bet.Outcome) theirs.Amount += bet.Amount;
                else prediction.Bets[otherKey + "#2"] = bet;   // the two accounts bet on different outcomes: both bets stand
                changed = true;
            }
            if (changed) Save();
            if (_file?.TrySave() is { } error) throw new IOException("Could not save the new refund account.", error);
        }
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var bet in (Doc.Prediction?.Bets.Values ?? Enumerable.Empty<ChatBet>()).Where(b => string.Equals(b.Platform, platform, StringComparison.OrdinalIgnoreCase)))
            {
                if (!names.TryGetValue(bet.UserId, out var name)) continue;
                bet.UserName = name.Replace(bet.UserName);
                changed = true;
            }
            if (changed) Save();
        }
    }
}
