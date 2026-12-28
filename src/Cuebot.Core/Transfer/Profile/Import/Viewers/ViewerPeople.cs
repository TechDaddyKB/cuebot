using System.Runtime.CompilerServices;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What the source says about the rows of a person. The report and the import count by this.</summary>
internal enum ViewerKind { Matched, YouTube, Shared, NameOnly, OtherPlatform, Unclear, NoAccount }

/// <summary>One person of the source: all rows that share a platform account, added up.</summary>
internal sealed class ViewerPerson
{
    /// <summary>A stable id even if the rows of a shared account change order.</summary>
    public Guid Id { get; init; }
    public ViewerKind Kind { get; set; }

    /// <summary>Accounts Cuebot can match, one per platform: Twitch, Kick, YouTube. All of them when the case is unclear.</summary>
    public ViewerRef[] Accounts { get; set; } = [];

    /// <summary>How else they are known: a name without an id, or a platform Cuebot does not have.</summary>
    public ViewerRef[] Others { get; set; } = [];

    /// <summary>In the order of <see cref="ViewerPeople.Currencies"/>. Without the amounts that cannot move.</summary>
    public long[] Points { get; set; } = [];
    public long Minutes { get; set; }
    public string? Title { get; set; }
    public string? Note { get; set; }
    public bool Excluded { get; set; }
    public DateTimeOffset? LastActive { get; set; }
    public int Strikes { get; set; }
    public Guid? Welcome { get; set; }
    public int Rows { get; set; }

    /// <summary>How many of them are in the list of viewers that the other bot was still waiting for.</summary>
    public int PendingRows { get; set; }

    public override string ToString() => nameof(ViewerPerson);
}

/// <summary>Amounts that cannot move, whoever has them.</summary>
/// <param name="Currency">The index in <see cref="ViewerPeople.Currencies"/>, -1 for minutes, -2 for a currency that is gone, -3 for strikes.</param>
internal sealed record ViewerLoss(int Currency, string Why, long Count, decimal Sum);

/// <summary>
/// The viewers of a source as people. Rows belong to one person when they have the same id on a platform; a name never
/// counts, because anybody can take it. The rows are read once, and any number of rows, links in a circle and double ids
/// come out as whole people whose amounts add up to the source's own sums.
/// </summary>
internal sealed class ViewerPeople
{
    /// <summary>The most points of one person. Overlays and scripts cannot hold every larger number exactly.</summary>
    public const long MostPoints = 1_000_000_000_000_000;
    public const long MostMinutes = 1_000_000_000;

    public const string Negative = "Below zero, which Cuebot does not have.";
    public const string TooLarge = "Too large to be real.";
    public const string NoCurrency = "Points that no longer exist in the other bot.";
    public const string RepeatedStrikes = "The same viewer was saved more than once. Cuebot counts their strikes once and never adds them up.";
    public const string UnclearStrikes = "The same viewer was saved with different numbers of strikes, so none of them is used.";
    public const string NoStrikes = "Not a possible number of strikes.";

    private const int CancelEvery = 1000;
    private const int LongestId = 64;
    private const int LongestName = 100;
    private static readonly ConditionalWeakTable<SourceProfile, ViewerPeople> Known = [];

    private ViewerPeople(IReadOnlyList<SourceCurrency> currencies) => Currencies = currencies;

    /// <summary>The currencies of the source, one per id.</summary>
    public IReadOnlyList<SourceCurrency> Currencies { get; }
    public IReadOnlyList<ViewerPerson> People { get; private set; } = [];
    public IReadOnlyList<ViewerLoss> Losses { get; private set; } = [];
    public long Rows { get; private set; }
    public int LongNotes { get; private set; }
    public int Statistics { get; private set; }
    public int Commands { get; private set; }
    public bool HasCommandLists { get; private set; }
    public bool HasRoles { get; private set; }
    public bool HasAccountDates { get; private set; }
    public bool HasLastUpdate { get; private set; }
    public int Strikes { get; private set; }
    public int BadStrikes { get; private set; }

    /// <summary>The strikes of all rows: what counts for the people, and the losses of index -3.</summary>
    public decimal StrikeTotal { get; private set; }
    public HashSet<Guid> Welcomes { get; } = [];
    public int ConflictingWelcomes { get; private set; }
    public int Items { get; private set; }
    public int OtherAccounts { get; private set; }
    public decimal[] Totals { get; private set; } = [];
    public decimal Minutes { get; private set; }

    /// <summary>Stands for everything in here.</summary>
    public string Print { get; private set; } = "";

    /// <param name="progress">Told now and then how many rows were read.</param>
    public static ViewerPeople Of(SourceProfile source, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        if (Known.TryGetValue(source, out var known))
        {
            progress?.Report(source.Viewers.Count);
            return known;
        }
        var made = Read(source, progress, cancel);
        return Known.GetValue(source, _ => made);
    }

    private static ViewerPeople Read(SourceProfile source, IProgress<long>? progress, CancellationToken cancel)
    {
        var people = new ViewerPeople([.. source.Currencies.DistinctBy(c => c.OwnId)]);
        var index = people.Currencies.Select((c, i) => (c.OwnId, i)).ToDictionary(c => c.OwnId, c => c.i);
        var totals = new decimal[index.Count];
        var losses = new Dictionary<(int, string), (long Count, decimal Sum)>();
        var rows = new List<Row>(source.Viewers.Count + source.PendingViewers.Count);
        var parents = new List<int>(rows.Capacity);
        // Share the platform names and reuse the two scratch lists. Keeping a pair of lists and a
        // joined platform:id string per row costs more than the account itself on large backups.
        var owners = new Dictionary<(string Platform, string Id), int>(rows.Capacity);
        var accounts = new List<ViewerRef>();
        var others = new List<ViewerRef>();
        long done = 0;
        foreach (var viewer in source.Viewers.Concat(source.PendingViewers))
        {
            if (viewer.StreamsWatched != 0 || viewer.AmountDonated != 0 || viewer.SubsGifted != 0 ||
                viewer.SubsReceived != 0 || viewer.MessagesSent != 0 || viewer.TimesTagged != 0 || viewer.CommandsRun != 0 ||
                viewer.MonthsSubscribed != 0 || viewer.BitsCheered != 0) people.Statistics++;
            if (viewer.EntranceCommandId is not null || viewer.CustomCommandIds.Count > 0) people.Commands++;
            people.HasCommandLists |= viewer.CustomCommandIds.Count > 0;
            people.HasLastUpdate |= viewer.LastUpdated.HasValue;
            if (viewer.Inventories.Count > 0 || viewer.StreamPasses.Count > 0) people.Items++;
            var pending = viewer.Id.Section == SourceSection.PendingViewers;
            var idOfRow = pending || viewer.Id.Key.Contains('/')
                ? SourceProfileIds.Derive(source.Info.Id.ToString("D"), $"{viewer.Id.Section}/{viewer.Id.Key}") : viewer.OwnId;
            var row = new Row(idOfRow, pending, new long[index.Count]) { HasStrikeCount = viewer.HasStrikeCount, Strikes = viewer.ModerationStrikes, Welcome = viewer.EntranceCommandId };
            accounts.Clear();
            others.Clear();
            foreach (var account in viewer.Accounts)
            {
                people.HasRoles |= account.SubscriberTier > 0 || account.Roles.Any(r => r.Number != 100);
                people.HasAccountDates |= account.AccountDate.HasValue || account.FollowDate.HasValue || account.SubscribeDate.HasValue;
                Add(accounts, others, account);
            }
            row.Accounts = [.. accounts];
            row.Others = [.. others];
            foreach (var (id, amount) in viewer.Currencies)
            {
                if (index.TryGetValue(id, out var at))
                {
                    totals[at] += amount;
                    if (amount < 0) Lose(at, Negative, amount);
                    else row.Points[at] = amount;
                }
                else if (amount != 0) Lose(-2, NoCurrency, amount);
            }
            people.Minutes += viewer.MinutesWatched;
            if (viewer.MinutesWatched < 0) Lose(-1, Negative, viewer.MinutesWatched);
            else row.Minutes = viewer.MinutesWatched;
            (row.Title, row.Note, row.Excluded, row.LastActive) = (viewer.CustomTitle, viewer.Notes, viewer.IsSpecialtyExcluded, viewer.LastActivity);

            var own = rows.Count;
            rows.Add(row);
            parents.Add(own);
            foreach (var account in row.Accounts)
                if (!owners.TryAdd((account.Platform, account.UserId), own)) Join(own, owners[(account.Platform, account.UserId)]);
            if (++done % CancelEvery != 0) continue;
            cancel.ThrowIfCancellationRequested();
            progress?.Report(done);
        }
        progress?.Report(done);

        var all = new Dictionary<int, List<Row>>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var root = Root(i);
            if (!all.TryGetValue(root, out var group)) all[root] = group = new(1);
            group.Add(rows[i]);
        }
        var made = new List<ViewerPerson>(all.Count);
        foreach (var group in all.OrderBy(g => g.Key).Select(g => g.Value))
        {
            if (made.Count % CancelEvery == 0) cancel.ThrowIfCancellationRequested();
            var person = Person(group, Lose);
            if (person.Title?.Length > ViewerNotes.LongestTitle || person.Note?.Length > ViewerNotes.LongestNote)
            {
                people.LongNotes++;
                person.Title = Fit(person.Title, ViewerNotes.LongestTitle);
                person.Note = Fit(person.Note, ViewerNotes.LongestNote);
            }
            // A strike count is a snapshot. Never add duplicate snapshots or pick one of two different counts.
            var hasCount = false;
            foreach (var row in group)
            {
                if (row.HasStrikeCount)
                {
                    if (!IsStrikes(row.Strikes) || hasCount && person.Strikes != row.Strikes) person.Strikes = -1;
                    else person.Strikes = (int)row.Strikes;
                    hasCount = true;
                }
                if (row.Welcome is { } welcome)
                    person.Welcome = person.Welcome is null || person.Welcome == welcome ? welcome : Guid.Empty;
            }
            if (person.Strikes > 0) people.Strikes++;
            if (person.Strikes < 0) people.BadStrikes++;
            LoseStrikes(group, person.Strikes);
            if (person.Welcome == Guid.Empty) people.ConflictingWelcomes++;
            else if (person.Welcome is { } id)
            {
                people.Welcomes.Add(id);
                person.Welcome = WelcomeKey(source, id);
            }
            made.Add(person);
        }
        people.People = made;
        people.OtherAccounts = made.Where(p => p.Accounts.Length > 0 && p.Kind != ViewerKind.Unclear).Sum(p => p.Others.Length);
        people.Rows = rows.Count;
        people.Totals = totals;
        people.Losses = [.. losses.Select(l => new ViewerLoss(l.Key.Item1, l.Key.Item2, l.Value.Count, l.Value.Sum)).OrderBy(l => l.Currency).ThenBy(l => l.Why, StringComparer.Ordinal)];
        people.Print = PrintOf(made);
        return people;

        int Root(int at)
        {
            while (parents[at] != at) at = parents[at] = parents[parents[at]];
            return at;
        }

        // The earlier row stays the root, so people keep the order of the source.
        void Join(int a, int b)
        {
            (a, b) = (Root(a), Root(b));
            parents[Math.Max(a, b)] = Math.Min(a, b);
        }

        void LoseStrikes(List<Row> group, int counted)
        {
            foreach (var row in group)
            {
                if (row.Strikes == 0) continue;
                people.StrikeTotal += row.Strikes;
                if (counted < 0) Lose(-3, IsStrikes(row.Strikes) ? UnclearStrikes : NoStrikes, row.Strikes);
                else if (counted > 0) counted = 0;   // this row stands for the viewer
                else Lose(-3, RepeatedStrikes, row.Strikes);
            }
        }

        void Lose(int currency, string why, decimal amount)
        {
            var now = losses.GetValueOrDefault((currency, why));
            losses[(currency, why)] = (now.Count + 1, now.Sum + amount);
        }
    }

    private static bool IsStrikes(long count) => count is >= 0 and <= 1_000_000;

    internal static Guid WelcomeKey(SourceProfile source, Guid command) =>
        SourceProfileIds.Derive(source.Info.Id.ToString("D"), $"welcome/{command:D}");

    private sealed class Row(Guid id, bool pending, long[] points)
    {
        public bool HasStrikeCount { get; init; }
        public long Strikes { get; init; }
        public Guid? Welcome { get; init; }
        public Guid Id => id;
        public bool Pending => pending;
        public long[] Points => points;
        public ViewerRef[] Accounts { get; set; } = [];
        public ViewerRef[] Others { get; set; } = [];
        public long Minutes { get; set; }
        public string? Title { get; set; }
        public string? Note { get; set; }
        public bool Excluded { get; set; }
        public DateTimeOffset? LastActive { get; set; }
    }

    private static readonly Dictionary<long, string> Platforms = ViewerAccounts.Platforms.ToDictionary(p => p.Key, p => p.Value.ToLowerInvariant());

    private static void Add(List<ViewerRef> accounts, List<ViewerRef> others, SourceAccount account)
    {
        var name = Name(account.DisplayName) is { Length: > 0 } display ? display : Name(account.Username);
        if (Platforms.TryGetValue(account.Platform.Number, out var platform))
        {
            var id = account.PlatformId?.Trim() ?? "";
            if (IsId(platform, id)) accounts.Add(new ViewerRef(platform, id, name));
            else others.Add(new ViewerRef(platform, "", name));
        }
        else others.Add(new ViewerRef(Name(account.Platform.Name) is { Length: > 0 } other ? other : "Unknown", Name(account.PlatformId), name));
    }

    private static string? Fit(string? text, int limit) => text is null || text.Length <= limit ? text
        : text[..(char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)];

    private static string Name(string? text) => Fit(MoveTexts.Line(text ?? ""), LongestName)!;

    /// <summary>An id the platform can have given. Anything else would only look like a match.</summary>
    internal static bool IsId(string platform, string id) => platform == ViewerData.YouTube
        ? YouTubeChannelChecker.IsChannelId(id) : platform is "twitch" or "kick" && id.Length is > 0 and <= LongestId && id[0] != '0' && id.All(char.IsAsciiDigit);

    private static ViewerPerson Person(List<Row> rows, Action<int, string, decimal> lose)
    {
        var accounts = rows.Count == 1 && rows[0].Accounts.Length <= 1 ? rows[0].Accounts : rows.SelectMany(r => r.Accounts).DistinctBy(a => (a.Platform, a.UserId))
            .OrderBy(a => a.Platform switch { "twitch" => 0, "kick" => 1, _ => 2 }).ToArray();
        var others = rows.Count == 1 ? rows[0].Others : rows.SelectMany(r => r.Others).Distinct().ToArray();
        var person = new ViewerPerson
        {
            Id = rows.Min(r => r.Id), Accounts = accounts, Others = others, Rows = rows.Count, PendingRows = rows.Count(r => r.Pending),
            Excluded = rows.Exists(r => r.Excluded), LastActive = rows.Max(r => r.LastActive),
            Title = Texts(r => r.Title), Note = Texts(r => r.Note), Points = rows.Count == 1 ? rows[0].Points : new long[rows[0].Points.Length],
        };
        person.Kind = accounts.Length == 0
            ? others.Length == 0 ? ViewerKind.NoAccount : others.Any(o => ViewerAccounts.Platforms.Values.Contains(o.Platform, StringComparer.OrdinalIgnoreCase)) ? ViewerKind.NameOnly : ViewerKind.OtherPlatform
            : accounts.DistinctBy(a => a.Platform).Count() < accounts.Length ? ViewerKind.Unclear
            : rows.Count > 1 ? ViewerKind.Shared
            : accounts[0].Platform == ViewerData.YouTube ? ViewerKind.YouTube : ViewerKind.Matched;
        for (var i = 0; i < person.Points.Length; i++) person.Points[i] = Sum(i, r => r.Points[i], MostPoints);
        person.Minutes = Sum(-1, r => r.Minutes, MostMinutes);
        return person;

        // Two rows can be a million each and fine, or fill a long together: decimal holds any sum of them.
        long Sum(int currency, Func<Row, long> of, long most)
        {
            var sum = rows.Sum(r => (decimal)of(r));
            if (sum <= most) return (long)sum;
            lose(currency, TooLarge, sum);
            return 0;
        }

        string? Texts(Func<Row, string?> of) => rows.Count == 1 ? of(rows[0])
            : string.Join("\n", rows.Select(of).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal)) is { Length: > 0 } all ? all : null;
    }

    private static string PrintOf(List<ViewerPerson> people)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var line = new System.Text.StringBuilder();
        foreach (var p in people)
        {
            line.Clear().Append(p.Id.ToString("N")).Append((int)p.Kind);
            foreach (var a in p.Accounts.Concat(p.Others)) line.Append('|').Append(a.Platform).Append(':').Append(a.UserId).Append(':').Append(a.UserName);
            foreach (var amount in p.Points) line.Append('|').Append(amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (p.Strikes != 0) line.Append("|s").Append(p.Strikes.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (p.Welcome is { } id) line.Append("|w").Append(id.ToString("N"));
            line.Append('|').Append(p.LastActive?.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            line.Append('|').Append(p.Minutes.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('|').Append(p.Excluded).Append('|').Append(p.Title).Append('|').Append(p.Note).Append('\n');
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(line.ToString()));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
    }

    /// <summary>The line of the report that rows of this kind are counted in.</summary>
    public static (string Name, MoveOutcome Outcome, string Text) Line(ViewerKind kind) => kind switch
    {
        ViewerKind.Matched => ("Known by their account ID", MoveOutcome.Ready, "Cuebot matches viewers by their account ID."),
        ViewerKind.YouTube => ("Known only on YouTube", MoveOutcome.Differs, "Cuebot checks active accounts with YouTube. Old accounts can stay out."),
        ViewerKind.Shared => ("Same account saved more than once", MoveOutcome.Differs, "Cuebot groups entries with the same account ID before it counts points and watch time."),
        ViewerKind.NameOnly => ("Known only by name", MoveOutcome.Differs, "Cuebot never matches by name, because anybody can take a name."),
        ViewerKind.OtherPlatform => ("Only on platforms Cuebot does not support", MoveOutcome.StaysOff, "Cuebot cannot meet them in chat."),
        ViewerKind.Unclear => ("More than one account on the same platform", MoveOutcome.NeedsALook, "Cuebot cannot tell which account should get the points."),
        _ => ("No account saved", MoveOutcome.NeedsALook, "The backup does not say who they are, so Cuebot cannot match them to anyone."),
    };
}
