namespace Cuebot.Core.Transfer.Profile;

/// <summary>Adds up amounts over all rows. A sum too large to be exact becomes null instead of a wrong number.</summary>
internal sealed class SourceSums
{
    private sealed class Side
    {
        public long? Sum = 0;
        public long Rows, Negative;

        public void Add(long amount)
        {
            Rows++;
            if (amount < 0) Negative++;
            Sum = SourceSums.Add(Sum, amount);
        }
    }

    private readonly Dictionary<(SourceSection, Guid, Guid?), (Side Viewers, Side Pending, bool Known)> _sums = [];

    public long? Minutes { get; private set; } = 0;
    public long? PendingMinutes { get; private set; } = 0;

    /// <summary>Called first, so what nobody has is listed with 0.</summary>
    public void Know(SourceSection section, Guid id, Guid? item = null) => _sums.TryAdd((section, id, item), (new(), new(), true));

    /// <summary>False when the currency, pass or item is not in the profile any more.</summary>
    public bool Add(SourceSection section, Guid id, Guid? item, long amount, bool pending)
    {
        var key = (section, id, item);
        if (!_sums.TryGetValue(key, out var sum)) _sums.Add(key, sum = (new(), new(), false));
        (pending ? sum.Pending : sum.Viewers).Add(amount);
        return sum.Known;
    }

    public void AddMinutes(long minutes, bool pending)
    {
        if (pending) PendingMinutes = Add(PendingMinutes, minutes);
        else Minutes = Add(Minutes, minutes);
    }

    public IReadOnlyList<SourceSum> Finish(SourceReadLog log)
    {
        var all = _sums.Select(s => new SourceSum(s.Key.Item1, s.Key.Item2, s.Key.Item3, s.Value.Known, s.Value.Viewers.Sum, s.Value.Pending.Sum,
            s.Value.Viewers.Rows, s.Value.Pending.Rows, s.Value.Viewers.Negative + s.Value.Pending.Negative)).ToList();
        foreach (var sum in all.Where(s => s.Total is null)) log.Problem(SourceProblemCode.SumTooLarge, SourceId.Of(sum.Section, sum.Id));
        return all;
    }

    private static long? Add(long? sum, long amount)
    {
        try
        {
            return checked(sum + amount);
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
