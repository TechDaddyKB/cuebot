using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What becomes of one person of the source.</summary>
internal enum ViewerFate { Written, Waits, LeftOut }

/// <param name="Accounts">The ones that are written. The first one gets the numbers.</param>
/// <param name="Link">A YouTube account of somebody who is written; the link to it waits.</param>
/// <param name="Why">For <see cref="ViewerFate.LeftOut"/>.</param>
internal sealed record ViewerDecision(ViewerPerson Person, ViewerFate Fate, ViewerRef[] Accounts, ViewerWaitReason Reason = default, ViewerRef? Link = null, string Why = "");

/// <summary>A currency of the source and where it goes.</summary>
/// <param name="Id">Its <see cref="Points.ImportedPoints.Id"/>, or null when it does not come over.</param>
internal sealed record ViewerColumn(Guid? Id, string Name, string Why);

/// <summary>An import of viewers, ready to be written.</summary>
internal sealed class PreparedViewers
{
    public required ViewerPeople People { get; init; }

    /// <summary>In the order of <see cref="ViewerPeople.Currencies"/>.</summary>
    public required ViewerColumn[] Columns { get; init; }
    public required List<ViewerDecision> Decisions { get; init; }
    public bool Notes { get; init; }
    public int BalanceStamp { get; set; }
    public string Token { get; set; } = "";
    public ViewerImportPreview Preview { get; set; } = new();
}

public sealed partial class ImportedViewers
{
    private const string OwnStrikes = "You changed these strikes in Cuebot, so they stay as you set them.";
    private const string Erased = "You had them erased in Cuebot, or YouTube's rules did, so they stay away.";
    private static readonly TimeSpan AskAgain = TimeSpan.FromDays(7);
    private static readonly TimeSpan AskAgainNow = TimeSpan.FromHours(1);
    private static readonly TimeSpan Confirmed = TimeSpan.FromDays(ViewerData.YouTubeRetentionDays);

    // The plan holds the prepared import. Without it, many thousand viewers would stay in memory.
    private readonly ConcurrentDictionary<string, WeakReference<PreparedViewers>> _prepared = new(StringComparer.Ordinal);

    /// <summary>Works out what an import would do now. Changes nothing.</summary>
    internal PreparedViewers Prepare(ViewerPeople people, ViewerColumn[] columns, bool notes, long notNumbers, CancellationToken cancel)
    {
        var state = _state;
        var prepared = new PreparedViewers { People = people, Columns = columns, Notes = notes, Decisions = Decide(people, state, cancel) };
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(string.Join('|', [people.Print, notes ? "notes" : "", .. columns.Select(c => c.Id?.ToString("N") ?? "-")])));
        foreach (var d in prepared.Decisions)
            hash.AppendData(Encoding.UTF8.GetBytes($"{d.Person.Id:N}{d.Fate}{(d.Link is null ? "" : "+")}{string.Join(',', d.Accounts.Select(KeyOf))}"));
        var content = Convert.ToHexStringLower(hash.GetHashAndReset())[..32];

        var change = Compute(prepared, state, cancel);
        var number = 1;
        if (state.Token is { } token && token.StartsWith(content + ".", StringComparison.Ordinal))
            number = int.Parse(token.AsSpan(content.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture) + (change.IsEmpty ? 0 : 1);
        prepared.Token = content + "." + number.ToString(CultureInfo.InvariantCulture);
        prepared.Preview = Describe(prepared, change, notNumbers);
        foreach (var (key, old) in _prepared)
            if (!old.TryGetTarget(out _)) _prepared.TryRemove(key, out _);
        _prepared[prepared.Token] = new(prepared);
        return prepared;
    }

    private static string KeyOf(ViewerRef account) => ViewerMove.Key(account.Platform, account.UserId);

    private List<ViewerDecision> Decide(ViewerPeople people, ViewerImportState state, CancellationToken cancel)
    {
        var decisions = new List<ViewerDecision>(people.People.Count);
        var facts = new YouTubeFacts(this, state);
        foreach (var person in people.People)
        {
            if (decisions.Count % 1000 == 0) cancel.ThrowIfCancellationRequested();
            decisions.Add(Decide(person, state, facts));
        }
        return decisions;
    }

    private static ViewerDecision Decide(ViewerPerson person, ViewerImportState state, YouTubeFacts facts)
    {
        ViewerDecision Out(string why) => new(person, ViewerFate.LeftOut, [], Why: why);

        if (state.Erased.Count > 0 && state.Erased.Contains(SourceMark(state, person.Id))) return Out(Erased);
        if (state.LeftOut?.Contains(person.Id) == true) return Out("You left them out.");
        var all = person.Accounts;
        ViewerDecision Wait(ViewerWaitReason why) => new(person, ViewerFate.Waits, all, why);
        if (state.Erased.Count > 0 && all.Length > 0)
        {
            if (Array.Exists(all, a => state.Erased.Contains(Mark(state, a, wholePerson: true)))) return Out(Erased);
            all = Array.FindAll(all, a => !state.Erased.Contains(Mark(state, a, wholePerson: false)));
            if (all.Length == 0) return Out(Erased);
        }
        if (state.Known.TryGetValue(person.Id, out var known))
        {
            if (IsErased(state, known)) return Out(Erased);
            if (known.Platform == ViewerData.YouTube && facts.Of(known.UserId, person.LastActive) is { } reason)
                return reason == ViewerWaitReason.NoAccount ? Out(facts.TooOld) : Wait(ViewerWaitReason.NameOnly);
            return new(person, ViewerFate.Written, [known]);
        }
        switch (person.Kind)
        {
            case ViewerKind.NameOnly: return Wait(ViewerWaitReason.NameOnly);
            case ViewerKind.OtherPlatform: return Wait(ViewerWaitReason.OtherPlatform);
            case ViewerKind.NoAccount: return Wait(ViewerWaitReason.NoAccount);
            case ViewerKind.Unclear:
                // Ambiguous rows can include more than one channel. None may outlive the retention limit.
                all = Array.FindAll(all, a => a.Platform != ViewerData.YouTube || facts.Of(a.UserId, person.LastActive) != ViewerWaitReason.NoAccount);
                if (all.Length == 0) return Out(facts.TooOld);
                if (all.DistinctBy(a => a.Platform).Count() < all.Length) return Wait(ViewerWaitReason.Unclear);
                break;
        }
        var youTube = Array.Find(all, a => a.Platform == ViewerData.YouTube);
        if (youTube is null) return new(person, ViewerFate.Written, all);
        var fate = facts.Of(youTube.UserId, person.LastActive);
        if (fate is null) return new(person, ViewerFate.Written, all);
        if (all.Length > 1) return new(person, ViewerFate.Written, Array.FindAll(all, a => a != youTube), Link: fate == ViewerWaitReason.NoAccount ? null : youTube);
        return fate == ViewerWaitReason.NoAccount ? Out(facts.TooOld) : Wait(fate.Value);
    }

    /// <summary>What is known about YouTube channels while one plan is made.</summary>
    private sealed class YouTubeFacts(ImportedViewers owner, ViewerImportState state)
    {
        private readonly DateTimeOffset _now = owner._time.GetUtcNow();
        private readonly bool _long = owner._to.YouTube.KeepInactive;
        private readonly int _months = owner._to.YouTube.Months;
        private readonly HashSet<string> _missing = [.. state.Waiting.Where(w => w.Asked is not null).SelectMany(w => w.Accounts).Where(a => a.Platform == ViewerData.YouTube).Select(a => a.UserId), .. owner._missing.Keys];

        public string TooOld => _long
            ? FormattableString.Invariant($"YouTube viewers who were not active for {_months} month{(_months == 1 ? "" : "s")}. Cuebot does not keep them longer.")
            : "YouTube viewers who were not active for 30 days. Cuebot does not keep them longer.";

        /// <summary>Null when the viewer can be written, <see cref="ViewerWaitReason.NoAccount"/> when they stayed away too long.</summary>
        public ViewerWaitReason? Of(string channel, DateTimeOffset? lastActive)
        {
            if (owner._to.Users.LastSeen(UserRecord.KeyOf(ViewerData.YouTube, channel, "")) is { } seen && seen > _now - Confirmed) return null;
            if (lastActive is { } active && active <= _now && (_long ? active.AddMonths(_months) : active + Confirmed) <= _now) return ViewerWaitReason.NoAccount;
            // Existing accounts still go through the regular monthly checks.
            if (state.Accounts.GetValueOrDefault(ViewerMove.Key(ViewerData.YouTube, channel))?.Wrote is not null) return null;
            if (owner._to.YouTube.LastChecked(channel) is { } asked && asked > _now - Confirmed) return null;
            return _missing.Contains(channel) ? ViewerWaitReason.NotFound : ViewerWaitReason.NotChecked;
        }
    }

    /// <summary>One sentence for the streamer.</summary>
    public static string WhyWaiting(ViewerWaitReason reason) => reason switch
    {
        ViewerWaitReason.NotChecked => "They wait until YouTube confirms that the channel exists, or until they chat.",
        ViewerWaitReason.NotFound => "YouTube does not know the channel now. Cuebot asks again later.",
        ViewerWaitReason.NameOnly => "Only a name is known, and anybody can take a name. They wait until you say who it is.",
        ViewerWaitReason.OtherPlatform => "They are only on a platform Cuebot does not have.",
        ViewerWaitReason.Unclear => "They have several accounts on one platform. They wait until you say which one is right.",
        _ => "The other bot saved no account for them. They wait until you say who it is.",
    };

    private ViewerImportPreview Describe(PreparedViewers prepared, Change change, long notNumbers)
    {
        var (people, decisions) = (prepared.People, prepared.Decisions);
        var columns = prepared.Columns;
        // Two more for the minutes and the strikes.
        var (minutes, strikes) = (columns.Length, columns.Length + 1);
        var written = new decimal[columns.Length + 2];
        var waiting = new decimal[columns.Length + 2];
        var included = new long[columns.Length + 2];
        var lost = new Dictionary<(int, string), (long Count, decimal Sum)>();
        long comes = 0, merged = 0;
        var waits = new SortedDictionary<ViewerWaitReason, long>();
        var outs = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var d in decisions)
        {
            if (d.Fate == ViewerFate.Written) (comes, merged) = (comes + 1, merged + d.Person.Rows - 1);
            else if (d.Fate == ViewerFate.Waits) waits[d.Reason] = waits.GetValueOrDefault(d.Reason) + d.Person.Rows;
            else outs[d.Why] = outs.GetValueOrDefault(d.Why) + d.Person.Rows;
            for (var i = 0; i <= columns.Length; i++)
            {
                var amount = i < columns.Length ? d.Person.Points[i] : d.Person.Minutes;
                if (amount == 0) continue;
                if (i < columns.Length && columns[i].Id is null) Lose(i, columns[i].Why, 1, amount);
                else if (d.Fate == ViewerFate.Written) written[i] += amount;
                else if (d.Fate == ViewerFate.Waits) waiting[i] += amount;
                else Lose(i, d.Why, 1, amount);
                if (d.Fate != ViewerFate.LeftOut && (i == minutes || columns[i].Id is not null)) included[i]++;
            }
            if (d.Person.Strikes <= 0) continue;
            if (d.Fate == ViewerFate.Waits)
            {
                waiting[strikes] += d.Person.Strikes;
                included[strikes]++;
            }
            else if (d.Fate == ViewerFate.LeftOut) Lose(strikes, d.Why, 1, d.Person.Strikes);
            else if (change.RepeatedStrikes.Contains(d.Person.Id)) Lose(strikes, ViewerPeople.RepeatedStrikes, 1, d.Person.Strikes);
            else if (change.StrikesKeptFor.Contains(KeyOf(d.Accounts[0]))) Lose(strikes, OwnStrikes, 1, d.Person.Strikes);
            else
            {
                written[strikes] += d.Person.Strikes;
                included[strikes]++;
            }
        }
        foreach (var loss in people.Losses.Where(l => l.Currency != -2)) Lose(loss.Currency switch { -1 => minutes, -3 => strikes, var at => at }, loss.Why, loss.Count, loss.Sum);
        var gone = people.Losses.Where(l => l.Currency == -2).Select(l => new ViewerImportSum("Points that no longer exist", l.Sum, 0, 0, [new(l.Why, l.Count, l.Sum)]));
        return new ViewerImportPreview
        {
            StrikesWritten = change.Record.Strikes?.Count ?? 0, StrikesKept = change.StrikesKept,
            StrikesWaiting = change.After.Waiting.Count(w => w.Strikes > 0),
            Entries = people.Rows, Written = comes, Merged = merged,
            Waiting = [.. waits.Select(w => new ViewerImportCount(WhyWaiting(w.Key), w.Value))], LeftOut = [.. outs.Select(o => new ViewerImportCount(o.Key, o.Value))],
            Points = [.. columns.Select((c, i) => Sum(i, c.Name, people.Totals[i])), .. gone], Minutes = Sum(minutes, "Watch time in minutes", people.Minutes),
            Strikes = Sum(strikes, "Strikes", people.StrikeTotal),
            YouTubeToCheck = ToCheck(prepared.Decisions).Count(), NotNumbers = notNumbers, ChangedInCuebot = change.Dropped,
            Links = change.LinksMade, LinksKept = change.LinksKept, LinksWaiting = decisions.Count(d => d.Link is not null),
            NotesLeftOut = !prepared.Notes && decisions.Any(d => d.Person.Note is not null || d.Person.Title is not null),
            Notes = change.NotesMade, NotesKept = change.NotesKept, Excluded = decisions.Count(d => d.Fate == ViewerFate.Written && d.Person.Excluded),
        };

        void Lose(int at, string why, long count, decimal sum) =>
            lost[(at, why)] = lost.GetValueOrDefault((at, why)) is var old ? (old.Count + count, old.Sum + sum) : default;

        ViewerImportSum Sum(int at, string name, decimal source) => new(name, source, written[at], waiting[at],
            [.. lost.Where(l => l.Key.Item1 == at).Select(l => new ViewerImportLeftOut(l.Key.Item2, l.Value.Count, l.Value.Sum)).OrderBy(l => l.Why, StringComparer.Ordinal)]) { IncludedCount = included[at] };
    }

    private static IEnumerable<(string Channel, DateTimeOffset? LastActive)> ToCheck(IEnumerable<ViewerDecision> decisions) =>
        decisions.Where(d => d.Link is not null || d.Fate == ViewerFate.Waits && d.Reason is ViewerWaitReason.NotChecked or ViewerWaitReason.NotFound)
            .Select(d => ((d.Link ?? d.Accounts.First(a => a.Platform == ViewerData.YouTube)).UserId, d.Person.LastActive));

    private static string Mark(ViewerImportState state, ViewerRef account, bool wholePerson) =>
        ProtectedMark(state, $"{(wholePerson ? 'p' : 'a')}:{KeyOf(account)}");

    private static string SourceMark(ViewerImportState state, Guid id) => ProtectedMark(state, $"source:{id:N}");

    private static string ProtectedMark(ViewerImportState state, string value)
    {
        // Without the local key we cannot safely decide whom to bring back.
        var key = state.ErasureKey ?? throw new IOException("Cannot check forgotten viewers. Open the original profile on this computer.");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value)).AsSpan(0, 16));
    }
}
