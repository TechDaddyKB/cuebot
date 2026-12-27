namespace Cuebot.Core.Users.WatchTime;

/// <summary>An account that is watching now, as far as Cuebot can tell.</summary>
internal readonly record struct WatchingAccount(string Platform, string UserId, string UserName)
{
    public string Key => ViewerMove.Key(Platform, UserId);
}

/// <summary>
/// Who is watching. A platform with a list of viewers: everybody on the last list, and who chatted since. Without a
/// list, or when none came for a while: who chatted within the given time. An empty list is a hiccup of the platform
/// (the streamer is always on it), so the one before stays. Times are those of <see cref="WatchTimeClock"/>.
/// Not thread-safe.
/// </summary>
internal sealed class WatchTimePresence
{
    private sealed record ViewerList(Dictionary<string, WatchingAccount> People, TimeSpan At, bool Cut);

    private readonly Dictionary<string, ViewerList> _lists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, (WatchingAccount Who, TimeSpan At)>> _chatted = new(StringComparer.Ordinal);

    public void Chatted(WatchingAccount who, TimeSpan at)
    {
        if (!_chatted.TryGetValue(who.Platform, out var people)) _chatted[who.Platform] = people = new(StringComparer.Ordinal);
        if (!people.TryGetValue(who.UserId, out var last) || last.At <= at) people[who.UserId] = (who, at);
    }

    public void Listed(string platform, IEnumerable<WatchingAccount> people, TimeSpan at, int limit)
    {
        var list = new Dictionary<string, WatchingAccount>(StringComparer.Ordinal);
        foreach (var who in people) list[who.UserId] = who;
        if (list.Count > 0) _lists[platform] = new ViewerList(list, at, list.Count >= limit);
    }

    /// <summary>True while the platform's last list still counts: two missed ones are forgiven.</summary>
    public bool HasList(string platform, TimeSpan? interval, TimeSpan now) =>
        interval is { } every && _lists.TryGetValue(platform, out var list) && now - list.At <= every * 2 + TimeSpan.FromMinutes(1);

    public IEnumerable<string> Platforms => _lists.Keys.Union(_chatted.Keys, StringComparer.Ordinal);

    public IEnumerable<WatchingAccount> Watching(string platform, TimeSpan? interval, TimeSpan now, TimeSpan chatTime)
    {
        var people = HasList(platform, interval, now) ? _lists[platform] : null;
        if (people is not null)
            foreach (var who in people.People.Values) yield return who;
        if (!_chatted.TryGetValue(platform, out var chatted)) yield break;
        var since = people is { Cut: false } ? people.At : now - chatTime;
        foreach (var (who, at) in chatted.Values)
            if (at >= since && people?.People.ContainsKey(who.UserId) != true) yield return who;
    }

    /// <summary>Drops chat messages that are too old to matter.</summary>
    public void Trim(TimeSpan before)
    {
        foreach (var people in _chatted.Values)
            foreach (var (id, (_, at)) in people)
                if (at < before) people.Remove(id);   // allowed while enumerating
    }

    public void Forget(Func<ViewerRef, bool> match)
    {
        foreach (var people in _chatted.Values)
            foreach (var (id, (who, _)) in people)
                if (Matches(who)) people.Remove(id);
        foreach (var list in _lists.Values)
            foreach (var (id, who) in list.People)
                if (Matches(who)) list.People.Remove(id);

        bool Matches(WatchingAccount who) => match(new ViewerRef(who.Platform, who.UserId, who.UserName));
    }

    public void Clear()
    {
        _lists.Clear();
        _chatted.Clear();
    }
}
