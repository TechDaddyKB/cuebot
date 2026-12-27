namespace Cuebot.Core.Users.YouTube;

/// <summary>What YouTube answered to one channels.list call.</summary>
/// <param name="Found">Current names by channel id.</param>
/// <param name="Complete">A whole, valid answer: a channel that is not in it was really left out by YouTube.</param>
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
/// imports. A channel counts as gone only after two answers: it was missing from a complete answer, and then again from
/// a second one that did contain the streamer's own channel. So an empty body, a partial answer, an error or a change of
/// account never makes anyone "gone".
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
    public async Task<YouTubeCheckResult> CheckAsync(IEnumerable<string> channelIds, int maxUnits = int.MaxValue,
        Action<IReadOnlyDictionary<string, ViewerName>>? answered = null, CancellationToken ct = default)
    {
        var all = channelIds.Distinct(StringComparer.Ordinal).ToArray();
        var exists = new Dictionary<string, ViewerName>(StringComparer.Ordinal);
        var missing = new List<string>();
        var gone = new HashSet<string>(StringComparer.Ordinal);
        var units = 0;
        string? problem = null;
        var lookup = source();
        if (lookup is null) return new YouTubeCheckResult(exists, [], all, 0, NoYouTube);

        async Task<(bool Whole, YouTubeChannelAnswer Answer, string Account)?> Ask(string[] ids)
        {
            if (units >= maxUnits) return null;
            problem = lookup.WhyNot();
            if (problem is not null) return null;
            var account = lookup.AccountId;
            units++;
            var answer = await lookup.AskAsync(ids, ct).ConfigureAwait(false);
            problem = answer.Problem;
            var asked = ids.ToHashSet(StringComparer.Ordinal);
            // Channels nobody asked for: not an answer to this question, so nothing in it is used.
            if (answer.Found.Keys.Any(id => !asked.Contains(id))) answer = YouTubeChannelAnswer.Failed(problem = "YouTube's answer made no sense.");
            foreach (var (id, name) in answer.Found) exists[id] = name;
            answered?.Invoke(answer.Found);
            if (problem is not null) return null;
            return (answer.Complete && lookup.IsSignedIn && lookup.AccountId == account, answer, account);
        }

        foreach (var batch in all.Where(IsChannelId).Chunk(IdsPerCall))
        {
            if (await Ask(batch).ConfigureAwait(false) is not { } page) break;
            if (page.Whole) missing.AddRange(batch.Where(id => !page.Answer.Found.ContainsKey(id) && id != page.Account));
        }

        // The second question holds the streamer's own channel: an answer without it proves nothing.
        if (problem is null)
            foreach (var batch in missing.Chunk(IdsPerCall - 1))
            {
                var own = lookup.AccountId;
                if (own.Length == 0 || await Ask([.. batch, own]).ConfigureAwait(false) is not { } page) break;
                if (!page.Whole || page.Account != own || !page.Answer.Found.ContainsKey(own)) continue;
                gone.UnionWith(batch.Where(id => !page.Answer.Found.ContainsKey(id)));
            }

        var asked = all.ToHashSet(StringComparer.Ordinal);
        foreach (var extra in exists.Keys.Where(id => !asked.Contains(id)).ToArray()) exists.Remove(extra);
        return new YouTubeCheckResult(exists, gone.ToArray(), all.Where(id => !exists.ContainsKey(id) && !gone.Contains(id)).ToArray(), units, problem);
    }
}
