namespace Cuebot.Core.Users.YouTube;

/// <summary>What YouTube answered to one channels.list call.</summary>
/// <param name="Found">Current names by channel id.</param>
/// <param name="Complete">Every requested channel was returned.</param>
/// <param name="Problem">Why there is no usable answer, in plain words; null when there is one.</param>
public sealed record YouTubeChannelAnswer(IReadOnlyDictionary<string, ViewerName> Found, bool Complete, string? Problem = null)
{
    public static YouTubeChannelAnswer Failed(string problem) => new(new Dictionary<string, ViewerName>(), false, problem);
}

/// <summary>Asks YouTube about channels (the YouTube module). One call costs one quota unit for up to 50 ids.</summary>
public interface IYouTubeChannelLookup
{
    /// <summary>The signed-in channel's id; empty when not signed in.</summary>
    string AccountId { get; }

    bool IsSignedIn { get; }

    /// <summary>Null when a call may be made now; otherwise why not, in plain words (not signed in, no quota left).</summary>
    string? WhyNot();

    /// <summary>When YouTube's daily quota starts again.</summary>
    DateTimeOffset QuotaResetsAt { get; }

    /// <summary>One call. Errors come back as <see cref="YouTubeChannelAnswer.Problem"/>; only cancelling throws.</summary>
    Task<YouTubeChannelAnswer> AskAsync(IReadOnlyList<string> channelIds, CancellationToken ct);
}

/// <summary>Which channels exist, which are gone, and which could not be checked (those must wait and be asked again).</summary>
public sealed record YouTubeCheckResult(IReadOnlyDictionary<string, ViewerName> Exists, IReadOnlyList<string> Gone, IReadOnlyList<string> NotChecked,
    int Units, string? Problem);

/// <summary>
/// "Lookup before write": asks YouTube about any number of channel ids, 50 per call. Used by the monthly refresh and by
/// imports. A channel may be hidden temporarily. channels.list only counts matching results, so an omission
/// goes in NotChecked even if the page is complete. Gone is reserved for an explicit deletion signal.
/// </summary>
public sealed class YouTubeChannelChecker(Func<IYouTubeChannelLookup?> source)
{
    public const int IdsPerCall = 50;
    public const string NoYouTube = "Cuebot has no connection to YouTube.";

    /// <summary>A YouTube channel id: "UC" and 22 more characters.</summary>
    public static bool IsChannelId(string text) =>
        text.Length == 24 && text.StartsWith("UC", StringComparison.Ordinal) && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <param name="maxUnits">The most quota units (calls) to spend; ids beyond that are not checked.</param>
    /// <param name="answered">Called after each call with the channels found in it, so progress can be kept.</param>
    public Task<YouTubeCheckResult> CheckAsync(IEnumerable<string> channelIds, int maxUnits = int.MaxValue,
        Action<IReadOnlyDictionary<string, ViewerName>>? answered = null, CancellationToken ct = default) =>
        CheckPagesAsync(channelIds, maxUnits, answered, null, ct);

    internal async Task<YouTubeCheckResult> CheckPagesAsync(IEnumerable<string> channelIds, int maxUnits,
        Action<IReadOnlyDictionary<string, ViewerName>>? answered, Func<bool>? reserve, CancellationToken ct)
    {
        var all = channelIds.Distinct(StringComparer.Ordinal).ToArray();
        var exists = new Dictionary<string, ViewerName>(StringComparer.Ordinal);
        var units = 0;
        string? problem = null;
        var lookup = source();
        if (lookup is null) return new YouTubeCheckResult(exists, [], all, 0, NoYouTube);

        var account = lookup.AccountId;
        var reset = lookup.QuotaResetsAt;
        foreach (var batch in all.Where(IsChannelId).Chunk(IdsPerCall))
        {
            if (units >= maxUnits || lookup.QuotaResetsAt != reset) break;
            problem = lookup.WhyNot();
            if (problem is not null) break;
            if (lookup.AccountId != account) break;
            ct.ThrowIfCancellationRequested();
            if (reserve is not null && !reserve())
            {
                problem = "Cuebot could not save today's YouTube usage. It will try again later.";
                break;
            }
            units++;
            var answer = await lookup.AskAsync(batch, ct).ConfigureAwait(false);
            if (!lookup.IsSignedIn || lookup.AccountId != account)
                answer = YouTubeChannelAnswer.Failed("The YouTube account changed during the check.");
            else if (answer.Found.Keys.Any(id => !batch.Contains(id, StringComparer.Ordinal)))
                answer = YouTubeChannelAnswer.Failed("YouTube returned an unexpected channel.");
            problem = answer.Problem;
            if (problem is not null) answer = YouTubeChannelAnswer.Failed(problem);
            foreach (var (id, name) in answer.Found) exists[id] = name;
            answered?.Invoke(answer.Found);
            if (problem is not null) break;
        }
        return new YouTubeCheckResult(exists, [], all.Where(id => !exists.ContainsKey(id)).ToArray(), units, problem);
    }
}
