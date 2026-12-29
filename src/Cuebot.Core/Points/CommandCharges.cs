using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

public sealed partial class PointsService
{
    /// <summary>Balances stay as they are while <paramref name="check"/> works out and commits its <see cref="CommandCharges"/>.</summary>
    internal T WithCommandCharges<T>(Func<T> check)
    {
        lock (_gate) return _vars.Locked(check);
    }

    /// <summary>One viewer's spending, staged in memory. A failed check simply drops the plan, with no writes or notifications.</summary>
    internal sealed class CommandCharges(PointsService points)
    {
        private sealed record Debit(string Platform, string Id, string? User, string Variable, long Amount, PointsCurrency Currency, long Generation);
        private readonly Dictionary<(string Account, string Variable), Debit> _debits = [];
        private readonly Dictionary<(string Account, string Variable), (PointsChange Change, PointsCurrency Currency)> _changes = [];

        public string? Check(string platform, string id, string user, string? currency, long amount, bool spend)
        {
            if (points.Find(currency) is not { } c) return "That kind of points isn't set up.";
            var wallet = points.Wallet(platform, id);
            var variable = c.VariableName.ToUpperInvariant();
            var balance = wallet.Sum(a => (decimal)points.ReadOwn(c, a.Platform, a.UserId));
            var available = balance - wallet.Sum(a => (decimal)(_debits.GetValueOrDefault((UserKey(a.Platform, a.UserId), variable))?.Amount ?? 0));
            if (balance > long.MaxValue || balance < 0) return "That balance needs checking.";
            if ((spend ? available : balance) < amount) return $"You need more {c.Name}.";
            if (!spend || amount == 0) return null;

            var remaining = amount;
            foreach (var account in wallet)
            {
                var key = (UserKey(account.Platform, account.UserId), variable);
                var taken = _debits.GetValueOrDefault(key)?.Amount ?? 0;
                var own = points.ReadOwn(c, account.Platform, account.UserId);
                if (own <= taken) continue;
                var take = Math.Min(remaining, own - taken);
                _debits[key] = new(account.Platform, account.UserId, key.Item1 == UserKey(platform, id) ? user : null,
                    c.VariableName, taken + take, c, points._resetGeneration.GetValueOrDefault(c.VariableName));
                remaining -= take;
                if (remaining == 0) break;
            }
            // Repeated costs in one currency are one balance change, including for threshold listeners.
            _changes[(UserKey(platform, id), variable)] = (new PointsChange(UserVariables.NormalizePlatform(platform), id, user,
                (long)balance, (long)available - amount, "spend", c.Name), c);
            return null;
        }

        public (Action Notify, Action Refund) Commit()
        {
            var paid = Commit(queue: false);
            return (paid.Notify, paid.Refund);
        }

        public (Action Notify, Action Refund, Action? Keep) Commit(bool queue)
        {
            var notify = Apply(refund: false);
            Guid? receipt = null;
            if (queue && _debits.Count != 0)
            {
                var id = Guid.NewGuid();
                receipt = id;
                points._vars.HoldQueuePrice(_debits.Values.Select(d => new OpenStake(id, d.Platform, d.Id, d.Variable, d.Amount) { QueuePrice = true }));
            }
            return (notify, () =>
            {
                Action publish;
                lock (points._gate) publish = points._vars.Locked<Action>(() =>
                {
                    if (receipt is { } id && !points._vars.ReleaseQueuePrice(id)) return () => { };
                    return Apply(refund: true);
                });
                publish();
            }, receipt is not null ? Keep : null);

            void Keep()
            {
                if (receipt is { } id && points._vars.Locked(() => points._vars.ReleaseQueuePrice(id)))
                    points._vars.Flush();
            }
        }

        private Action Apply(bool refund)
        {
            // Give back the exact shares we took, even if the viewer has unlinked an account since.
            var changes = refund ? new Dictionary<(string, string), (PointsChange, PointsCurrency)>() : _changes;
            // A balance that is gone was erased or reset since, and a refund must not bring it (or the viewer) back.
            var writes = _debits.Values.Where(d => !refund ||
                d.Generation == points._resetGeneration.GetValueOrDefault(d.Variable) && points._vars.TryGet(d.Platform, d.Id, d.Variable, out _)).Select(d =>
            {
                var current = ToLong(points._vars.Get(d.Platform, d.Id, d.Variable));
                var value = refund ? (long)Math.Min(long.MaxValue - points._vars.Held(d.Platform, d.Id, d.Variable), (decimal)current + d.Amount) : current - d.Amount;
                if (refund)
                {
                    var wallet = points.Wallet(d.Platform, d.Id);
                    var key = (wallet.Select(a => a.Key).Min(StringComparer.Ordinal)!, d.Variable);
                    var before = wallet.Sum(a => (decimal)ToLong(points._vars.Get(a.Platform, a.UserId, d.Variable)));
                    var old = (long)Math.Clamp(before, long.MinValue, long.MaxValue);
                    var change = changes.TryGetValue(key, out var previous) ? previous.Item1 :
                        new PointsChange(d.Platform, d.Id, d.User ?? (wallet[0].UserName is { Length: > 0 } name ? name : d.Id), old, old, "refund", d.Currency.Name);
                    var after = (long)Math.Min(long.MaxValue, (decimal)change.NewPoints + value - current);
                    changes[key] = (change with { NewPoints = after }, d.Currency);
                }
                return (d.Platform, d.Id, d.User, d.Variable, value);
            }).ToArray();
            var notify = points._vars.SetBalances(writes);
            foreach (var (change, currency) in changes.Values) points.QueueRank(change, currency);
            return () =>
            {
                try { notify(); }
                catch (Exception ex) { points._log.Error("Points", "A balance listener failed", ex); }
                foreach (var (change, currency) in changes.Values)
                {
                    try { points.Publish(change, currency); }
                    catch (Exception ex) { points._log.Error("Points", "A command points listener failed", ex); }
                }
            };
        }
    }
}
