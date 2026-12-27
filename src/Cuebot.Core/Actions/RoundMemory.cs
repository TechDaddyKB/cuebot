namespace Cuebot.Core.Actions;

/// <summary>
/// Picks without repeats: every item once before any comes again, remembered per key until Cuebot closes. It survives
/// edits: a new item joins the running round, a removed one is forgotten, and a changed one counts as new (items are
/// recognised by <c>id</c>). A new round does not start with the item that ended the last one.
/// </summary>
public sealed class RoundMemory
{
    private readonly Dictionary<string, (HashSet<string> Used, string Last)> _rounds = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    /// <summary>
    /// A weighted pick among the items not used in this round; null when there is none to pick. Items with weight 0 or
    /// less are left out unless all of them are (as in <see cref="WeightedRandom"/>). <paramref name="taken"/> are never
    /// picked, for several picks in one go that must differ.
    /// </summary>
    public T? Pick<T>(string key, IReadOnlyList<T> items, Func<T, string> id, Func<T, double> weight, IRandomSource random,
        IReadOnlySet<string>? taken = null) where T : class
    {
        var pickable = items.Where(i => weight(i) > 0).ToArray();
        if (pickable.Length == 0) pickable = [.. items];
        if (taken is not null) pickable = pickable.Where(i => !taken.Contains(id(i))).ToArray();
        if (pickable.Length == 0) return null;

        lock (_gate)
        {
            var round = _rounds.TryGetValue(key, out var found) ? found : (Used: new HashSet<string>(StringComparer.Ordinal), Last: "");
            var left = pickable.Where(i => !round.Used.Contains(id(i))).ToArray();
            if (left.Length == 0)
            {
                round.Used.Clear();
                left = pickable.Where(i => id(i) != round.Last).ToArray();
                if (left.Length == 0) left = pickable;
            }
            var pick = WeightedRandom.Pick(left, weight, random)!;
            round.Used.Add(id(pick));
            _rounds[key] = (round.Used, id(pick));
            return pick;
        }
    }
}
