using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>A platform that can say when an account was made.</summary>
public interface IAccountAgeSource
{
    string Platform { get; }

    /// <summary>When the accounts were made, without the ones it does not know. At most 100 ids; may throw.</summary>
    Task<IReadOnlyDictionary<string, DateTimeOffset>> CreatedAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);
}

/// <summary>
/// What auto-moderation knows about people, all in memory. A question without an answer passes and is looked up in the
/// background, for the person's next message.
/// </summary>
internal sealed class AutoModFacts(GroupStore? groups, ViewerStatusCache? status, WatchTimeService? watch, AccountStandings? standings,
    IEnumerable<IAccountAgeSource>? ages, Func<EmoteService?>? emotes, AppLog log, TimeProvider time) : IAutoModFacts
{
    private const int MaxPeople = 10_000;
    private const int StatusLookups = 5;   // of each kind, each time
    private static readonly TimeSpan AskAgain = TimeSpan.FromMinutes(10);

    private sealed record Permit(ViewerRef Who, DateTimeOffset Until, int Links);

    private readonly Dictionary<string, IAccountAgeSource> _ages = (ages ?? []).ToDictionary(a => a.Platform, StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly Dictionary<string, (DateTimeOffset? Created, DateTimeOffset Asked)> _created = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Platform, string UserId)> _askAge = new(StringComparer.Ordinal), _askFollower = new(StringComparer.Ordinal), _askTier = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (ViewerRef Who, Queue<(ulong Text, DateTimeOffset At)> Messages)> _written = new(StringComparer.Ordinal);
    private readonly List<Permit> _permits = [];
    private Task _lookup = Task.CompletedTask;

    public bool KnowsAccountAge(string platform) => _ages.ContainsKey(platform);
    public bool KnowsFollowers(string platform) => status?.HasSource(platform) == true;
    public bool KnowsWatchTime => watch?.Settings.Enabled == true;

    /// <summary>One person's account, by id where the platform gives one.</summary>
    public static string Key(string platform, string userId, string userName) =>
        platform.ToLowerInvariant() + (userId.Length > 0 ? ":" + userId : ":@" + userName.ToLowerInvariant());

    private static string Key(AutoModMessage m) => Key(m.Platform, m.UserId, m.UserName);

    public IReadOnlyList<(int Start, int Length)> Emotes(AutoModMessage message) =>
        emotes?.Invoke()?.FindEmotes(message.Platform, message.Text, message.Args).Select(e => (e.Start, e.Length)).ToArray() ?? [];

    public bool MayBeIn(IReadOnlyList<string> names, AutoModMessage message)
    {
        if (names.Count == 0) return false;
        var own = groups?.GroupsOf(message.Platform, message.UserId, message.UserName) ?? [];
        return names.Any(name => own.Contains(name, StringComparer.OrdinalIgnoreCase)
            || groups?.Exists(name) != true && IsInBuiltIn(name.Trim(), message));
    }

    private bool IsInBuiltIn(string name, AutoModMessage message)
    {
        bool Is(string group) => name.Equals(group, StringComparison.OrdinalIgnoreCase);
        var (platform, id) = (message.Platform, message.UserId);
        if (Is(BuiltInGroups.Vips)) return message.Args.GetBool("isVip");
        if (Is(BuiltInGroups.Subscribers)) return message.Args.GetBool("isSubscriber");
        if (Is(BuiltInGroups.Regulars)) return watch?.IsRegular(platform, id) == true;
        if (Is(BuiltInGroups.KnownBots)) return standings?.IsKnownBot(message.UserName) == true;
        if (Is(BuiltInGroups.Followers)) return KnowsFollowers(platform) && Follows(message) != false;
        if (!Is(BuiltInGroups.SubscribersT2) && !Is(BuiltInGroups.SubscribersT3) || !message.Args.GetBool("isSubscriber") || !KnowsFollowers(platform)) return false;
        var tier = status!.TierAtLeast(platform, id, Is(BuiltInGroups.SubscribersT3) ? 3 : 2);
        if (tier == ViewerFact.Unknown) Ask(_askTier, message);
        return tier != ViewerFact.No;
    }

    public TimeSpan? AccountAge(AutoModMessage message)
    {
        if (message.UserId.Length == 0 || !_ages.ContainsKey(message.Platform)) return null;
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (_created.TryGetValue(Key(message), out var known) && (known.Created is not null || now - known.Asked < AskAgain))
                return now - known.Created;
        }
        Ask(_askAge, message);
        return null;
    }

    public bool? Follows(AutoModMessage message)
    {
        if (message.UserId.Length == 0 || !KnowsFollowers(message.Platform)) return null;
        var fact = status!.Follower(message.Platform, message.UserId);
        if (fact == ViewerFact.Unknown) Ask(_askFollower, message);
        return fact switch { ViewerFact.Yes => true, ViewerFact.No => false, _ => null };
    }

    public long? WatchedMinutes(AutoModMessage message) =>
        message.UserId.Length > 0 && KnowsWatchTime ? watch!.Get(message.Platform, message.UserId, message.UserName).Minutes : null;

    public int TimesWritten(AutoModMessage message, string text, TimeSpan within)
    {
        // Only a number made from the text is kept, not the text.
        var hash = BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (_written.Count >= MaxPeople) Trim(now - within);
            if (!_written.TryGetValue(Key(message), out var mine))
                _written[Key(message)] = mine = (new(message.Platform, message.UserId, message.UserName), new());
            while (mine.Messages.Count >= 50 || mine.Messages.TryPeek(out var first) && now - first.At >= within) mine.Messages.Dequeue();
            mine.Messages.Enqueue((hash, now));
            return mine.Messages.Count(m => m.Text == hash);
        }
    }

    private void Trim(DateTimeOffset before)
    {
        foreach (var key in _written.Where(w => w.Value.Messages.All(m => m.At < before)).Select(w => w.Key).ToArray()) _written.Remove(key);
        if (_written.Count >= MaxPeople) _written.Clear();
    }

    // ---- permits ----

    public void AddPermit(string platform, string userId, string userName, TimeSpan duration, int links)
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            var who = new ViewerRef(platform, userId, userName);
            _permits.RemoveAll(p => p.Until <= now || Fits(p.Who, who));
            _permits.Add(new(who, now + duration, links));
        }
    }

    public bool HasPermit(AutoModMessage message, int links)
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            _permits.RemoveAll(p => p.Until <= now);
            var at = _permits.FindIndex(p => p.Links >= links && Fits(p.Who, new(message.Platform, message.UserId, message.UserName)));
            if (at < 0) return false;
            if (_permits[at].Links == links) _permits.RemoveAt(at);
            else _permits[at] = _permits[at] with { Links = _permits[at].Links - links };
            return true;
        }
    }

    /// <summary>By id where both have one, else by name. A permit without a platform is for the name on any of them.</summary>
    private static bool Fits(ViewerRef a, ViewerRef b) =>
        (a.Platform.Length == 0 || b.Platform.Length == 0 || a.Platform.Equals(b.Platform, StringComparison.OrdinalIgnoreCase))
        && (a.UserId.Length > 0 && b.UserId.Length > 0 ? a.UserId == b.UserId
            : a.UserName.Length > 0 && a.UserName.Equals(b.UserName, StringComparison.OrdinalIgnoreCase));

    // ---- looking up ----

    private void Ask(Dictionary<string, (string, string)> list, AutoModMessage message)
    {
        lock (_gate)
            if (list.Count < 1000) list.TryAdd(Key(message), (message.Platform, message.UserId));
    }

    /// <summary>Starts looking up what was asked since the last time, unless that still runs.</summary>
    public Task LookUp(CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_lookup.IsCompleted || _askAge.Count + _askFollower.Count + _askTier.Count == 0) return _lookup;
            var ages = _askAge.Values.GroupBy(a => a.Platform, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Select(a => a.UserId).Take(100).ToArray())).ToArray();
            foreach (var (platform, ids) in ages)
                foreach (var id in ids) _askAge.Remove(Key(platform, id, ""));
            var followers = Take(_askFollower);
            var tiers = Take(_askTier);
            return _lookup = Task.Run(() => LookUpAsync(ages, followers, tiers, ct));
        }
    }

    private static (string Platform, string UserId)[] Take(Dictionary<string, (string, string)> list)
    {
        var first = list.Take(StatusLookups).ToArray();
        foreach (var f in first) list.Remove(f.Key);
        return [.. first.Select(f => f.Value)];
    }

    private async Task LookUpAsync((string Platform, string[] Ids)[] ages, (string Platform, string UserId)[] followers, (string Platform, string UserId)[] tiers, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20), time);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        foreach (var (platform, ids) in ages)
        {
            if (limit.IsCancellationRequested) return;
            IReadOnlyDictionary<string, DateTimeOffset> found = new Dictionary<string, DateTimeOffset>();
            try { found = await _ages[platform].CreatedAsync(ids, limit.Token).ConfigureAwait(false); }
            catch (Exception ex) { log.Debug("Auto-moderation", $"Could not look up the age of {ids.Length} {platform} accounts: {ex.Message}"); }
            lock (_gate)
            {
                if (_created.Count + ids.Length > MaxPeople) _created.Clear();
                foreach (var id in ids) _created[Key(platform, id, "")] = (found.TryGetValue(id, out var created) ? created : null, time.GetUtcNow());
            }
        }
        // The cache remembers a failure for a minute and never throws.
        foreach (var (platform, id) in followers)
            if (!limit.IsCancellationRequested) await status!.RefreshAsync(platform, id, follower: true, tier: false, limit.Token).ConfigureAwait(false);
        foreach (var (platform, id) in tiers)
            if (!limit.IsCancellationRequested) await status!.RefreshAsync(platform, id, follower: false, tier: true, limit.Token).ConfigureAwait(false);
    }

    public void Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            foreach (var key in _written.Where(w => match(w.Value.Who)).Select(w => w.Key).ToArray()) _written.Remove(key);
            foreach (var key in _created.Keys.Where(k => k.IndexOf(':') is var c && match(new(k[..c], k[(c + 1)..], ""))).ToArray()) _created.Remove(key);
            _permits.RemoveAll(p => match(p.Who));
        }
    }
}
