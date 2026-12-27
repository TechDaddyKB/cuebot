using System.Text.Json.Nodes;
using Cuebot.Core.Logging;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Users;

/// <summary>The exact accounts and wallet transfers shown in the confirmation.</summary>
public sealed record ViewerForgetPlan(IReadOnlyList<ViewerRef> Accounts, IReadOnlyList<ViewerMove> Moves, bool IncludeLinked);

/// <summary>What <see cref="ViewerData"/> removed, per store.</summary>
public sealed record ForgetResult(IReadOnlyDictionary<string, int> PerStore)
{
    public bool Incomplete { get; init; }
    public int Total => PerStore.Values.Sum();
}

/// <summary>
/// Forgets viewers across every store that keeps data about them (users, variables, groups, command counters,
/// quotes, voice settings, ...), on request (a viewer asks to be deleted) and for YouTube on a schedule: YouTube's
/// developer policies allow keeping API data only while it is refreshed, so YouTube viewers not seen in chat for
/// <see cref="YouTubeRetentionDays"/> days are forgotten, unless <see cref="YouTubeViewerKeeper"/> checked them with
/// YouTube. A forgotten YouTube account that shares a wallet with another account leaves its points there. Daily logs and backups are not touched. Stores whose data spans
/// linked accounts (<see cref="IPersonDataStore"/>: identity links, notes and the mod log) make "forget this viewer"
/// reach every account confirmed or verified as the same person, and can export what they hold first.
/// </summary>
public sealed class ViewerData(IEnumerable<IViewerDataStore> stores, UserRegistry users, AppLog log, TimeProvider? time = null,
    IEnumerable<IPersonDataStore>? persons = null, AccountLinks? links = null, YouTubeViewerKeeper? youTube = null) : IDisposable
{
    private readonly IReadOnlyList<IPersonDataStore> _persons = persons?.ToArray() ?? [];

    public const int YouTubeRetentionDays = 30;
    public const string YouTube = "youtube";
    private static readonly TimeSpan RetentionInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan KeeperInterval = TimeSpan.FromHours(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly CancellationTokenSource _stopping = new();
    private ITimer? _timer;

    /// <summary>Starts the YouTube retention check: shortly after start, then every few hours.</summary>
    public void Start() =>
        _timer ??= _time.CreateTimer(_ => _ = RunRetentionAsync(), null, TimeSpan.FromMinutes(1), youTube is null ? RetentionInterval : KeeperInterval);

    /// <summary>What every store holds about the viewers of a platform.</summary>
    internal IEnumerable<ViewerHolding> Holdings(string platform) =>
        stores.SelectMany(s => s.Holdings(platform)).Concat(_persons.SelectMany(p => p.Holdings(platform)))
            .Where(h => h.UserId.Length > 0 || h.UserName.Length > 0);   // what is left of someone erased has neither

    /// <summary>Puts current names, by user id, in every store.</summary>
    internal void Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        foreach (var store in stores) Try(store.Name, "rename viewers in", () => store.Rename(platform, names));
        foreach (var store in _persons) Try(store.Name, "rename viewers in", () => store.Rename(platform, names));
    }

    /// <summary>A date in the future was written while the clock was wrong, and does not count.</summary>
    internal bool SeenSince(ViewerRef viewer, DateTimeOffset since) =>
        users.LastSeen(viewer.Key) is { } seen && seen >= since && seen <= _time.GetUtcNow().AddDays(1);

    /// <summary>
    /// Forgets YouTube viewers on schedule: the ones in <paramref name="viewers"/> also in the notes, links and mod log, and
    /// with their shared points moved to a linked account first. Only the YouTube account goes, never a linked one.
    /// </summary>
    internal ForgetResult ForgetYouTube(IReadOnlyCollection<ViewerRef> viewers, Func<ViewerRef, bool> match)
    {
        var gone = viewers.Where(v => v.UserId.Length > 0 && match(v)).ToArray();
        if (!MoveShared(MovesFor(gone), out var moved)) return new ForgetResult(new Dictionary<string, int>()) { Incomplete = true };
        if (gone.Length > 0 && !stores.All(s => Try(s.Name, "erase viewers in", () => s.Expired(gone)))) return new ForgetResult(new Dictionary<string, int>()) { Incomplete = true };
        var result = ForgetWhere(v => IsYouTube(v.Platform) && match(v), moved);
        if (gone.Length > 0)
            foreach (var store in _persons)
                if (!Try(store.Name, "forget viewers in", () => store.Erase(gone))) result = result with { Incomplete = true };
        return result;
    }

    private IReadOnlyList<ViewerMove> MovesFor(IReadOnlyCollection<ViewerRef> viewers)
    {
        var leaving = viewers.Where(v => v.UserId.Length > 0).Select(v => ViewerMove.Key(v.Platform, v.UserId)).ToHashSet(StringComparer.Ordinal);
        if (links is null || leaving.Count == 0) return [];
        var moves = new List<ViewerMove>();
        foreach (var group in links.Groups)
        {
            var to = group.Accounts.Where(a => !IsYouTube(a.Platform) && !leaving.Contains(a.Key))
                .OrderBy(a => a.Platform switch { "twitch" => 0, "kick" => 1, _ => 2 }).FirstOrDefault();
            if (to is null) continue;
            foreach (var from in group.Accounts.Where(a => IsYouTube(a.Platform) && leaving.Contains(a.Key)))
                moves.Add(new ViewerMove(Ref(from), Ref(to)));
        }
        return moves;

        static ViewerRef Ref(LinkedAccount a) => new(a.Platform, a.UserId, a.UserName);
    }

    // Stop before removing links if a balance or an outstanding refund could not be saved.
    private bool MoveShared(IReadOnlyList<ViewerMove> moves, out HashSet<string> moved)
    {
        moved = new HashSet<string>(StringComparer.Ordinal);
        if (moves.Count == 0) return true;
        if (stores.OfType<Points.PointsService>().FirstOrDefault() is not IViewerDataStore wallet) return false;
        if (!Try(wallet.Name, "move shared points in", () => wallet.MoveTo(moves))) return false;
        moved.UnionWith(moves.Select(m => m.SourceKey));
        foreach (var store in stores)
            if (store != wallet && !Try(store.Name, "move shared points in", () => store.MoveTo(moves))) return false;
        return true;
    }

    // First, so a crash in the middle cannot leave an erased viewer that comes back.
    private bool TellErased(IReadOnlyList<ViewerRef> accounts, bool wholePerson) =>
        accounts.Count == 0 || stores.All(s => Try(s.Name, "erase viewers in", () => s.Erased(accounts, wholePerson)));

    private bool Try(string store, string what, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            log.Error("Users", $"Could not {what} {store}", ex);
            return false;
        }
    }

    /// <summary>
    /// The viewer's accounts: this one, and those confirmed or verified as the same person by an identity link (suggested
    /// links are not followed, so a wrong guess never erases someone else).
    /// </summary>
    public IReadOnlyList<ViewerRef> AccountsOf(string platform, string userId, string userName)
    {
        var accounts = new List<ViewerRef> { new(platform, userId, userName) };
        foreach (var store in _persons)
        {
            try
            {
                foreach (var a in store.LinkedAccounts(platform, userId, userName))
                    if (!accounts.Any(x => Same(x, a.Platform, a.UserId, a.UserName))) accounts.Add(a);
            }
            catch (Exception ex)
            {
                log.Error("Users", $"Could not find linked accounts in {store.Name}", ex);
            }
        }
        return accounts;
    }

    /// <summary>
    /// Forgets one viewer everywhere, on every linked account (<see cref="AccountsOf"/>). Matches by user id when known,
    /// otherwise by user name. The mod log keeps active bans (the row and the platform user id), so they still work.
    /// </summary>
    public ForgetResult Forget(string platform, string userId, string userName) =>
        ForgetAccounts(PreviewForget(new ViewerRef(platform, userId, userName), includeLinked: true));

    public ViewerForgetPlan PreviewForget(ViewerRef viewer, bool includeLinked)
    {
        IReadOnlyList<ViewerRef> accounts = includeLinked ? AccountsOf(viewer.Platform, viewer.UserId, viewer.UserName) : [viewer];
        return new ViewerForgetPlan(accounts, MovesFor(accounts), includeLinked);
    }

    public ForgetResult Forget(ViewerForgetPlan confirmed)
    {
        var current = PreviewForget(confirmed.Accounts[0], confirmed.IncludeLinked);
        if (!current.Accounts.SequenceEqual(confirmed.Accounts) || !current.Moves.SequenceEqual(confirmed.Moves))
            return new ForgetResult(new Dictionary<string, int>()) { Incomplete = true };
        return ForgetAccounts(current);
    }

    private ForgetResult ForgetAccounts(ViewerForgetPlan plan)
    {
        var accounts = plan.Accounts;
        var platform = accounts[0].Platform;
        if (!MoveShared(plan.Moves, out var moved)) return new ForgetResult(new Dictionary<string, int>()) { Incomplete = true };
        if (!TellErased(accounts, plan.IncludeLinked)) return new ForgetResult(new Dictionary<string, int>()) { Incomplete = true };
        var result = ForgetWhere(v => accounts.Any(a => Same(v, a.Platform, a.UserId, a.UserName)), moved);
        var counts = new Dictionary<string, int>(result.PerStore, StringComparer.Ordinal);
        foreach (var store in _persons)
        {
            try
            {
                var n = store.Erase(accounts);
                if (n > 0) counts[store.Name] = counts.GetValueOrDefault(store.Name) + n;
            }
            catch (Exception ex)
            {
                result = result with { Incomplete = true };
                log.Error("Users", $"Could not forget viewers in {store.Name}", ex);
            }
        }
        result = result with { PerStore = counts };
        log.Info("Users", $"Forgot a {platform} viewer on {accounts.Count} account(s) ({result.Total} record(s) removed)");
        return result;
    }

    /// <summary>
    /// What Cuebot holds about a viewer, for an access request (section 9.2 of the mod chat plan): their accounts, what
    /// the viewer list knows, their watch time, and each person store's data (links, notes, mod log rows). Other stores
    /// (variables, quotes, voice settings) are listed by name only.
    /// </summary>
    public JsonObject Export(string platform, string userId, string userName)
    {
        var accounts = AccountsOf(platform, userId, userName);
        var viewers = new JsonArray();
        foreach (var a in accounts)
            if ((a.UserId.Length > 0 ? users.Get(a.Platform, a.UserId) : users.FindByName(a.Platform, a.UserName)) is { } u)
                viewers.Add(new JsonObject
                {
                    ["platform"] = u.Platform, ["userId"] = u.UserId, ["userName"] = u.UserName, ["displayName"] = u.DisplayName,
                    ["firstSeen"] = u.FirstSeen.ToString("O"), ["lastSeen"] = u.LastSeen.ToString("O"), ["messages"] = u.MessageCount,
                });
        var result = new JsonObject
        {
            ["exportedAt"] = (_time.GetUtcNow()).ToString("O"),
            ["accounts"] = new JsonArray(accounts.Select(a => (JsonNode)new JsonObject { ["platform"] = a.Platform, ["userId"] = a.UserId, ["name"] = a.UserName }).ToArray()),
            ["viewers"] = viewers,
            ["otherStores"] = new JsonArray(stores.Select(s => (JsonNode)JsonValue.Create(s.Name)).ToArray()),
        };
        foreach (var store in stores)
        {
            try
            {
                if (store.Export(accounts) is { } held) result[store.Name] = held;
            }
            catch (Exception ex) { log.Error("Users", $"Could not export from {store.Name}", ex); }
        }
        foreach (var store in _persons)
        {
            try { result[store.Name] = store.Export(accounts); }
            catch (Exception ex) { log.Error("Users", $"Could not export from {store.Name}", ex); }
        }
        return result;
    }

    public ForgetResult ForgetWhere(Func<ViewerRef, bool> match) => ForgetWhere(match, null);

    private ForgetResult ForgetWhere(Func<ViewerRef, bool> match, HashSet<string>? moved)
    {
        var incomplete = false;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var store in stores)
        {
            try
            {
                // The wallet transaction already removed those variables. Anything there now is newer.
                var n = store is Variables.UserVariables && moved is { Count: > 0 }
                    ? store.Forget(v => !moved.Contains(ViewerMove.Key(v.Platform, v.UserId)) && match(v))
                    : store.Forget(match);
                if (n > 0) counts[store.Name] = n;
            }
            catch (Exception ex)
            {
                incomplete = true;
                log.Error("Users", $"Could not forget viewers in {store.Name}", ex);
            }
        }
        return new ForgetResult(counts) { Incomplete = incomplete };
    }

    /// <summary>Forgets YouTube viewers not seen in chat within <see cref="YouTubeRetentionDays"/> days.</summary>
    public ForgetResult ApplyYouTubeRetention(DateTimeOffset now)
    {
        var cutoff = now - TimeSpan.FromDays(YouTubeRetentionDays);
        var active = users.All()
            .Where(u => IsYouTube(u.Platform) && u.LastSeen >= cutoff)
            .Select(u => u.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = ForgetWhere(v => IsYouTube(v.Platform) && !active.Contains(v.Key));
        if (result.Total > 0)
            log.Info("Users", $"Forgot YouTube viewers not seen for {YouTubeRetentionDays} days ({result.Total} record(s))");
        return result;
    }

    /// <summary>One clean-up run; never throws.</summary>
    internal async Task RunRetentionAsync()
    {
        try
        {
            if (youTube is null) ApplyYouTubeRetention(_time.GetUtcNow());
            else await youTube.RunAsync(this, _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested) { }
        catch (Exception ex) { log.Error("Users", "YouTube data retention failed", ex); }
    }

    private static bool IsYouTube(string platform) => string.Equals(platform, YouTube, StringComparison.OrdinalIgnoreCase);

    public static bool Same(ViewerRef v, string platform, string userId, string userName) =>
        string.Equals(v.Platform, platform, StringComparison.OrdinalIgnoreCase)
        && (!string.IsNullOrEmpty(userId) && !string.IsNullOrEmpty(v.UserId)
            ? string.Equals(v.UserId, userId, IsYouTube(platform) && YouTubeChannelChecker.IsChannelId(v.UserId)
                && YouTubeChannelChecker.IsChannelId(userId) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
            : string.Equals(v.UserName, userName, StringComparison.OrdinalIgnoreCase));

    public void Dispose()
    {
        _stopping.Cancel();
        _timer?.Dispose();
    }
}
