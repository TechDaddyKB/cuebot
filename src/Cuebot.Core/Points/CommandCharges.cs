using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

public sealed partial class PointsService
{
    internal T WithCommandCharges<T>(Func<CommandCharges, T> check)
    {
        lock (_gate) return _vars.Locked(() => check(new CommandCharges(this)));
    }

    /// <summary>Stage spending in memory. A failed check simply drops the plan, with no writes or notifications.</summary>
    internal sealed class CommandCharges(PointsService points)
    {
        private sealed record Debit(string Platform, string Id, string? User, string Variable, long Amount);
        private readonly Dictionary<(string Account, string Variable), Debit> _debits = [];
        private readonly List<(PointsChange Change, PointsCurrency Currency)> _changes = [];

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
                    c.VariableName, taken + take);
                remaining -= take;
                if (remaining == 0) break;
            }
            _changes.Add((new PointsChange(UserVariables.NormalizePlatform(platform), id, user,
                (long)available, (long)available - amount, "spend", c.Name), c));
            return null;
        }

        public (Action Notify, Action Refund) Commit()
        {
            var notify = Apply(refund: false);
            return (notify, () =>
            {
                Action publish;
                lock (points._gate) publish = points._vars.Locked(() => Apply(refund: true));
                publish();
            });
        }

        private Action Apply(bool refund)
        {
            // Give back the exact shares we took, even if the viewer has unlinked an account since.
            var writes = _debits.Values.Select(d =>
            {
                var current = ToLong(points._vars.Get(d.Platform, d.Id, d.Variable));
                var value = refund ? (long)Math.Min(long.MaxValue, (decimal)current + d.Amount) : current - d.Amount;
                return (d.Platform, d.Id, d.User, d.Variable, value);
            }).ToArray();
            var notify = points._vars.SetBalances(writes);
            return () =>
            {
                try { notify(); }
                catch (Exception ex) { points._log.Error("Points", "A balance listener failed", ex); }
                foreach (var (change, currency) in _changes)
                {
                    try
                    {
                        var update = change;
                        if (refund)
                        {
                            var value = points.Get(change.Platform, change.UserId, currency.Name);
                            update = change with { Reason = "refund", NewPoints = value, OldPoints = value - (change.OldPoints - change.NewPoints) };
                        }
                        points.Publish(update, currency);
                    }
                    catch (Exception ex) { points._log.Error("Points", "A command points listener failed", ex); }
                }
            };
        }
    }
}
