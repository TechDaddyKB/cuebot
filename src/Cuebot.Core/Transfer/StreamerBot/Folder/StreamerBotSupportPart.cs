using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Chat;
using Cuebot.Core.Spending;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// Cheers, subscriptions, gifts, Super Chats, Jewels and Kicks of the past into the top spenders, written as Cuebot writes the live
/// ones (see each platform's chat adapter for the labels).
/// </summary>
internal sealed class StreamerBotSupportPart(SpendingLedger ledger, UserRegistry users, YouTubeViewerKeeper youTube, TimeProvider? time = null) : IStreamerBotPart
{
    private const string Twitch = "Twitch", YouTube = "YouTube", Kick = "Kick";

    /// <summary>What <see cref="FeedSpend"/>s of anonymous gifts and cheers are called live.</summary>
    private const string Anonymous = "Anonymous";

    /// <summary>The accounts Twitch uses for them (AnAnonymousGifter, AnAnonymousCheerer).</summary>
    private static readonly HashSet<string> AnonymousIds = new(StringComparer.Ordinal) { "274598607", "407665396" };

    /// <summary>The subs of a gift bomb are saved within moments of it.</summary>
    private static readonly TimeSpan BombTime = TimeSpan.FromMinutes(10);

    /// <summary>Two records of one purchase with bits.</summary>
    private static readonly TimeSpan SameBits = TimeSpan.FromMinutes(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "support";
    public int Order => 60;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var history = new History(source, _time.GetUtcNow());
        if (history.Purchases.Count == 0 && history.Bad == 0) return null;
        var tooOld = ForgetInactive(history);
        var purchases = history.Purchases.Select(p => new PastPurchase(p.Key, p.Platform, p.User, p.Spend, p.Time)).ToList();
        var fresh = ledger.CountNewPast(purchases);
        var nameless = history.Purchases.Count(p => p.User.Length == 0) - tooOld;

        var notes = new List<string>();
        Note(purchases.Count - fresh, "purchase is already in Cuebot and is not counted again.", "purchases are already in Cuebot and are not counted again.");
        Note(tooOld, $"purchase is from a YouTube viewer who was not active for {Limit}. It counts in the totals, without a name.",
            $"purchases are from YouTube viewers who were not active for {Limit}. They count in the totals, without a name.");
        Note(nameless, "purchase has no name in Streamer.bot. It counts in the totals only.", "purchases have no name in Streamer.bot. They count in the totals only.");
        Note(history.Own, "power-up you used yourself stays out, because it cost nothing.", "power-ups you used yourself stay out, because they cost nothing.");
        Note(history.Bad, "record without a usable date or amount stays out.", "records without a usable date or amount stay out.");
        if (purchases.Exists(p => p.Platform == YouTube && p.User.Length > 0))
            notes.Add("Cuebot keeps the names of YouTube supporters only as long as it keeps those viewers, so bring the viewers over too.");
        if (purchases.Exists(p => p.Spend.Unit != SpendUnit.Money))
            notes.Add("Streamer.bot does not save what bits, Jewels, Kicks and subs cost, so they get the prices set under Top spenders.");
        if (purchases.Exists(p => p.Spend.Unit == SpendUnit.Money))
            notes.Add("Money in other currencies is converted with the newest exchange rates Cuebot has, not those of that day.");

        var counts = history.Purchases.GroupBy(p => p.What).Select(g => (g.Key, Count: g.Sum(p => p.Spend.Unit == SpendUnit.GiftSubscription ? (long)p.Spend.Quantity : 1)));
        return new StreamerBotPartPlan
        {
            Title = "Support history",
            Text = purchases.Count == 0 ? "Nothing in it can be used."
                : string.Join(", ", counts.Select(c => Number(c.Count) + " " + (c.Count == 1 ? c.Key[..^1] : c.Key))) + " for top spenders and viewer totals. This stream's list, goals and alerts do not change.",
            Notes = notes,
            Write = _ =>
            {
                var done = ledger.AddPast(purchases);
                var lines = new List<string> { $"Support history: {Number(done.Added)} {(done.Added == 1 ? "purchase" : "purchases")} added, {Number(purchases.Count - done.Added)} already there." };
                if (done.Unpriced > 0) lines.Add($"{Number(done.Unpriced)} of them get their value with the exchange rates of your next stream.");
                return Task.FromResult(new StreamerBotPartDone(lines, () =>
                {
                    done.Undo();
                    return Task.CompletedTask;
                }));
            },
        };

        void Note(int count, string one, string many)
        {
            if (count > 0) notes.Add(Number(count) + " " + (count == 1 ? one : many));
        }
    }

    private static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private string Limit => youTube.KeepInactive ? youTube.Months == 1 ? "1 month" : $"{youTube.Months} months" : $"{ViewerData.YouTubeRetentionDays} days";

    /// <summary>
    /// Takes the names of YouTube viewers away whom Cuebot would not keep, as <see cref="SpendingLedger"/> does when it forgets one.
    /// The same rule as the viewers of other imports have. Returns the number of purchases.
    /// </summary>
    private int ForgetInactive(History history)
    {
        var now = _time.GetUtcNow();
        var retention = now - TimeSpan.FromDays(ViewerData.YouTubeRetentionDays);
        var cutoff = youTube.KeepInactive ? now.AddMonths(-youTube.Months) : retention;
        var count = 0;
        foreach (var viewer in history.Purchases.Where(p => p.Platform == YouTube && p.User.Length > 0).GroupBy(p => p.UserId, StringComparer.Ordinal))
        {
            var last = viewer.Max(p => p.Time);
            if (history.People.LastActive("youtube", viewer.Key) is { } active && active > last && active <= now) last = active;
            if (last > cutoff || users.LastSeen(UserRecord.KeyOf(ViewerData.YouTube, viewer.Key, "")) > retention) continue;
            foreach (var purchase in viewer)
            {
                purchase.User = "";
                count++;
            }
        }
        return count;
    }

    private sealed class Purchase
    {
        public required string Key, Platform, UserId, User, What;
        public required FeedSpend Spend;
        public required DateTimeOffset Time;
    }

    /// <summary>One gifted sub or gift bomb, before it is known which belong together.</summary>
    private sealed record Gift(string Key, string Gifter, string Tier, int Count, int Bonus, DateTimeOffset Time);

    /// <summary>Reads the tables of the three platforms.</summary>
    private sealed class History
    {
        private readonly DateTimeOffset _latest;

        public StreamerBotPeople People { get; }
        public List<Purchase> Purchases { get; } = [];
        public int Bad { get; private set; }

        /// <summary>Power-ups the streamer used on their own channel.</summary>
        public int Own { get; private set; }

        public History(StreamerBotSource source, DateTimeOffset now)
        {
            _latest = now.AddDays(1);   // the clock may have been off a little
            People = new StreamerBotPeople(source);
            var twitchSubs = source.Table(StreamerBotSource.TwitchDb, "subscriptionHistory");
            var bombs = source.Table(StreamerBotSource.TwitchDb, "giftBombHistory");
            var kickSubs = source.Table(StreamerBotSource.KickDb, "subscriptionHistory");
            foreach (var row in twitchSubs.Concat(bombs).Reverse()) Learn("twitch", row);
            foreach (var row in kickSubs.Reverse()) Learn("kick", row);

            Bits(source);
            Subs(twitchSubs, Twitch, out var gifts);
            Gifts(gifts, bombs);
            Money(source, "superChat", "Super Chat", "Super Chats");
            Money(source, "superSticker", "Super Sticker", "Super Stickers");
            Units(source, StreamerBotSource.YouTubeDb, "jewelsGifted", YouTube, "redeemedAt", "amount", SpendUnit.Jewels, "Jewels", "Jewels gifts");
            Subs(kickSubs, Kick, out var kickGifts);
            foreach (var gift in kickGifts) Add(gift.Key, Kick, gift.Gifter, FeedSpend.Units(SpendUnit.GiftSubscription, 1, "Gift subs"), gift.Time, "gifted Kick subs");
            Units(source, StreamerBotSource.KickDb, "kicksHistory", Kick, "timestamp", "amount", SpendUnit.Kicks, "Kicks", "Kicks gifts");
        }

        private void Learn(string platform, SbRow row)
        {
            People.Learn(platform, row.Text("userId"), row.Text("userName"));
            People.Learn(platform, row.Text("gifterUserId"), row.Text("gifterUserName"));
        }

        private DateTimeOffset? When(SbRow row, string field) => row.Time(field) is { Year: >= 2005 } at && at <= _latest ? at : null;

        private void Add(string key, string platform, string userId, FeedSpend? spend, DateTimeOffset? time, string what)
        {
            if (spend is null || time is not { } at)
            {
                Bad++;
                return;
            }
            var user = platform == Twitch && AnonymousIds.Contains(userId) ? Anonymous : People.Name(platform.ToLowerInvariant(), userId);
            Purchases.Add(new Purchase { Key = key, Platform = platform, UserId = userId, User = user, What = what, Spend = spend, Time = at });
        }

        /// <summary>Only a hash is kept: a record's id could say something about a viewer.</summary>
        private static string KeyOf(string database, string table, SbRow row, string time)
        {
            var id = row.Text("_id");
            if (id.Length == 0) id = string.Join('|', row.Text("userId"), row.Text("gifterUserId"), row.Time(time)?.UtcTicks, row.Text("amount"), row.Text("numberOfGifts"));
            return "sb:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{database}/{table}/{id}")).AsSpan(0, 12));
        }

        private void Units(StreamerBotSource source, string database, string table, string platform, string time, string amount, SpendUnit unit, string label, string what)
        {
            foreach (var row in source.Table(database, table))
                Add(KeyOf(database, table, row, time), platform, row.Text("userId"), FeedSpend.Units(unit, row.Number(amount), label), When(row, time), what);
        }

        private void Bits(StreamerBotSource source)
        {
            Units(source, StreamerBotSource.TwitchDb, "bits", Twitch, "timestamp", "amount", SpendUnit.Bits, "Cheer", "cheers");
            var cheers = Purchases.ToLookup(p => (p.UserId, p.Spend.Quantity));
            foreach (var table in (string[])["customPowerUpRedemptions", "powerUpsRedemptionCollection"])
                foreach (var row in source.Table(StreamerBotSource.TwitchDb, table))
                {
                    var (user, cost, at) = (row.Text("userId"), row.Number("cost"), When(row, "redeemedAt"));
                    if (cost == 0) continue;   // no price was saved; the notes on power-ups say so
                    // Twitch charges the streamer nothing, though it names the price.
                    if (People.IsStreamer("twitch", user)) Own++;
                    // Twitch also reports the bits of a power-up as used bits.
                    else if (at is null || !cheers[(user, cost)].Any(c => (c.Time - at.Value).Duration() <= SameBits))
                        Add(KeyOf(StreamerBotSource.TwitchDb, table, row, "redeemedAt"), Twitch, user, FeedSpend.Units(SpendUnit.Bits, cost, "Power-up"), at, "power-ups");
                }
        }

        private void Money(StreamerBotSource source, string table, string label, string what)
        {
            foreach (var row in source.Table(StreamerBotSource.YouTubeDb, table))
            {
                var amount = row["amount"] switch { decimal m => (double)m, double d => d, long l => l, _ => 0 };
                var currency = row.Text("currencyCode").Trim();
                Add(KeyOf(StreamerBotSource.YouTubeDb, table, row, "redeemedAt"), YouTube, row.Text("userId"),
                    currency.Length == 3 && currency.All(char.IsAsciiLetter) ? FeedSpend.Money(amount, currency, label) : null, When(row, "redeemedAt"), what);
            }
        }

        // "isGift" is false in every record Streamer.bot 1.0.7 writes; a gifted sub is one with a gifter.
        private void Subs(IReadOnlyList<SbRow> rows, string platform, out List<Gift> gifts)
        {
            gifts = [];
            var database = platform == Twitch ? StreamerBotSource.TwitchDb : StreamerBotSource.KickDb;
            foreach (var row in rows)
            {
                var (key, tier, at) = (KeyOf(database, "subscriptionHistory", row, "subscribedAt"), platform == Twitch ? Tier(row) : "", When(row, "subscribedAt"));
                var gifter = row.Text("gifterUserId");
                if (gifter.Length == 0 && !row.Flag("isGift"))
                    Add(key, platform, row.Text("userId"), FeedSpend.Units(SpendUnit.Subscription, 1, "Subscription", tier), at, platform == Twitch ? "subscriptions" : "Kick subscriptions");
                else if (at is { } time) gifts.Add(new Gift(key, gifter, tier, 1, 0, time));
                else Bad++;
            }
        }

        private static string Tier(SbRow row) => row.Text("tier") switch { "2000" or "2" => "2", "3000" or "3" => "3", _ => "1" };

        /// <summary>
        /// Streamer.bot saves a gift bomb and also each sub of it. A bomb is one purchase, as Cuebot counts it live, and takes its subs
        /// out of the single gifts; subs Streamer.bot missed still count, and free bonus subs do not.
        /// </summary>
        private void Gifts(List<Gift> subs, IReadOnlyList<SbRow> bombRows)
        {
            var bombs = new List<Gift>();
            foreach (var row in bombRows)
            {
                var key = KeyOf(StreamerBotSource.TwitchDb, "giftBombHistory", row, "timestamp");
                if (row.Number("numberOfGifts") is > 0 and <= 100_000 and var count && When(row, "timestamp") is { } at)
                    bombs.Add(new Gift(key, row.Text("userId"), Tier(row), (int)count, (int)Math.Clamp(row.Number("numberOfBonus"), 0, 100_000), at));
                else Bad++;
            }
            var single = subs.GroupBy(s => (s.Gifter, s.Tier)).ToDictionary(g => g.Key, g => g.OrderBy(s => s.Time).ToList());
            foreach (var group in bombs.GroupBy(b => (b.Gifter, b.Tier)))
            {
                if (!single.TryGetValue(group.Key, out var mine)) continue;
                var open = group.OrderBy(b => b.Time).Select(b => (b.Time, Left: b.Count + b.Bonus)).ToArray();
                // The second round is for records whose clock differs by hours: rather one gift too few than one counted twice.
                foreach (var window in (TimeSpan[])[BombTime, TimeSpan.FromDays(1)])
                    for (var i = 0; i < open.Length; i++)
                    {
                        if (open[i].Left == 0) continue;
                        var taken = Near(mine, open[i].Time, window).OrderBy(s => (s.Time - open[i].Time).Duration()).Take(open[i].Left).ToHashSet();
                        if (taken.Count == 0) continue;
                        mine.RemoveAll(taken.Contains);
                        open[i].Left -= taken.Count;
                    }
            }
            foreach (var gift in bombs.Concat(single.Values.SelectMany(s => s)))
                Add(gift.Key, Twitch, gift.Gifter, FeedSpend.Units(SpendUnit.GiftSubscription, gift.Count, "Gift subs", gift.Tier), gift.Time, "gifted subs");
        }

        private static IEnumerable<Gift> Near(List<Gift> sorted, DateTimeOffset time, TimeSpan window)
        {
            int low = 0, high = sorted.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (sorted[middle].Time < time - window) low = middle + 1;
                else high = middle;
            }
            return sorted.Skip(low).TakeWhile(s => s.Time <= time + window);
        }
    }
}
