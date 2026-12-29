using System.Text.Json.Serialization;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Quotes;

/// <summary>One saved quote.</summary>
public sealed class Quote
{
    /// <summary>Number shown to viewers ("quote #12"). Unique within the list.</summary>
    public int Id { get; set; }

    public string Text { get; set; } = "";

    /// <summary>Who added (or said) the quote.</summary>
    public string User { get; set; } = "";

    public string UserId { get; set; } = "";
    public string Platform { get; set; } = "";

    /// <summary>Game / category being streamed when the quote was added.</summary>
    public string Game { get; set; } = "";

    [JsonIgnore]
    public DateTimeOffset CreatedAt { get; set; }

    [JsonInclude, JsonPropertyName("createdAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private DateTimeOffset? SavedDate
    {
        get => DateUnknown ? null : CreatedAt;
        set => CreatedAt = value ?? default;
    }

    /// <summary>
    /// The day this was said is not known (a quote moved from another bot). Its dates are then empty everywhere.
    /// JSON: "dateUnknown", written only when true.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DateUnknown { get; set; }
}

/// <summary>What <see cref="QuoteStore.AddNumbered"/> did with the quotes it was given.</summary>
/// <param name="Added">The numbers that were added.</param>
/// <param name="Clashes">Left out because their number was taken, by a saved quote or an earlier one of the same call.</param>
/// <param name="Unusable">Left out because they have no text, or their number is not between 1 and 2147483646.</param>
public sealed record NumberedQuotesResult(IReadOnlyList<int> Added, IReadOnlyList<Quote> Clashes, IReadOnlyList<Quote> Unusable);

/// <summary>quotes.json.</summary>
public sealed class QuotesFile
{
    public int Version { get; set; } = 1;
    public int NextId { get; set; } = 1;
    public List<Quote> Quotes { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NumberFromHighest { get; set; }

    /// <summary><see cref="NextId"/> before an import turned <see cref="NumberFromHighest"/> on, for its undo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? NextBeforeImport { get; set; }
}

public static class QuoteEvents
{
    public const string Added = "quotes.added";
    public const string Shown = "quotes.shown";
    public const string Removed = "quotes.removed";
    public const string Updated = "quotes.updated";
}

/// <summary>
/// The quote database (quotes.json). Publishes quotes.added / quotes.updated / quotes.removed, and quotes.shown when
/// <see cref="MarkShown"/> is called (by "Get quote"). Remembers the last game/category reported by any platform event
/// (arguments gameName, categoryName or game) so new quotes record what was being streamed. Thread-safe.
/// </summary>
public sealed class QuoteStore : Users.IViewerDataStore, IDisposable
{
    private static readonly string[] GameKeys = ["gameName", "categoryName", "game"];

    private readonly JsonFile<QuotesFile>? _file;
    private readonly QuotesFile _data;
    private readonly EventBus? _bus;
    private readonly TimeProvider _time;
    private readonly System.Random _random;
    private readonly IDisposable? _subscription;
    private readonly object _gate = new();
    private string _currentGame = "";

    public QuoteStore(AppPaths? paths, AppLog log, EventBus? bus = null, TimeProvider? time = null, System.Random? random = null)
    {
        _bus = bus;
        _time = time ?? TimeProvider.System;
        _random = random ?? new System.Random();
        if (paths is not null)
        {
            _file = new JsonFile<QuotesFile>(paths.File("quotes.json"), log);
            _data = _file.Value;
        }
        else
        {
            _data = new QuotesFile();
        }
        _data.Quotes.Sort((a, b) => a.Id.CompareTo(b.Id));
        var next = NextAfterHighest();
        _data.NextId = _data.NumberFromHighest ? next : Math.Max(_data.NextId, next);
        _subscription = bus?.Subscribe(OnEvent);
    }

    /// <summary>Raised after any change (add, edit, delete, import, re-index).</summary>
    public event Action? Changed;

    /// <summary>Last game/category seen on the bus; used when a quote is added without one.</summary>
    public string CurrentGame
    {
        get { lock (_gate) return _currentGame; }
        set { lock (_gate) _currentGame = value?.Trim() ?? ""; }
    }

    public int Count
    {
        get { lock (_gate) return _data.Quotes.Count; }
    }

    public IReadOnlyList<Quote> All()
    {
        lock (_gate) return Json.Clone(_data.Quotes);
    }

    public Quote? Get(int id)
    {
        lock (_gate) return _data.Quotes.FirstOrDefault(q => q.Id == id) is { } q ? Json.Clone(q) : null;
    }

    /// <summary>Quotes whose text, user or game contains <paramref name="query"/> (or whose id equals it), by id.</summary>
    public IReadOnlyList<Quote> Search(string? query)
    {
        var q = query?.Trim() ?? "";
        lock (_gate)
        {
            if (q.Length == 0) return Json.Clone(_data.Quotes);
            var id = ParseId(q);
            return Json.Clone(_data.Quotes.Where(x => x.Id == id || Matches(x, q)).ToList());
        }
    }

    /// <summary>A random quote, optionally only among those matching <paramref name="search"/>. Null when none.</summary>
    public Quote? RandomQuote(string? search = null)
    {
        var candidates = Search(search);
        if (candidates.Count == 0) return null;
        lock (_gate) return candidates[_random.Next(candidates.Count)];
    }

    /// <summary>Adds a quote; an empty <paramref name="game"/> uses <see cref="CurrentGame"/>.</summary>
    public Quote Add(string text, string user = "", string userId = "", string platform = "", string? game = null,
        DateTimeOffset? createdAt = null)
    {
        text = text.Trim();
        if (text.Length == 0) throw new ArgumentException("The quote text is empty");
        Quote copy;
        lock (_gate)
        {
            if (_data.NextId == int.MaxValue && _data.Quotes.Any(q => q.Id == int.MaxValue))
                throw new InvalidOperationException("There are no quote numbers left. Delete the highest quote or re-index the list.");
            var quote = new Quote
            {
                Id = TakeNextNumber(),
                Text = text,
                User = user.Trim().TrimStart('@'),
                UserId = userId.Trim(),
                Platform = platform.Trim(),
                Game = string.IsNullOrWhiteSpace(game) ? _currentGame : game.Trim(),
                CreatedAt = createdAt ?? _time.GetUtcNow(),
            };
            _data.Quotes.Add(quote);
            copy = Json.Clone(quote);
            Save();
        }
        Raise(QuoteEvents.Added, copy);
        return copy;
    }

    /// <summary>Edits a quote; null values keep the current field. Returns the updated quote, or null when missing.</summary>
    public Quote? Update(int id, string? text = null, string? user = null, string? game = null, string? platform = null,
        DateTimeOffset? createdAt = null)
    {
        Quote copy;
        lock (_gate)
        {
            var quote = _data.Quotes.FirstOrDefault(q => q.Id == id);
            if (quote is null) return null;
            if (text is not null)
            {
                if (text.Trim().Length == 0) throw new ArgumentException("The quote text is empty");
                quote.Text = text.Trim();
            }
            if (user is not null) quote.User = user.Trim().TrimStart('@');
            if (game is not null) quote.Game = game.Trim();
            if (platform is not null) quote.Platform = platform.Trim();
            if (createdAt is { } at)
            {
                quote.CreatedAt = at;
                quote.DateUnknown = false;
            }
            copy = Json.Clone(quote);
            Save();
        }
        Raise(QuoteEvents.Updated, copy);
        return copy;
    }

    /// <summary>Deletes a quote and returns it, or null when there is no such id.</summary>
    public Quote? Delete(int id)
    {
        Quote? removed;
        lock (_gate)
        {
            removed = _data.Quotes.FirstOrDefault(q => q.Id == id);
            if (removed is null) return null;
            _data.Quotes.Remove(removed);
            if (_data.NumberFromHighest) _data.NextId = NextAfterHighest();
            Save();
        }
        Raise(QuoteEvents.Removed, removed);
        return removed;
    }

    /// <summary>Renumbers the quotes 1..n in their current order. Returns how many ids changed.</summary>
    public int Reindex()
    {
        int changed = 0;
        lock (_gate)
        {
            for (var i = 0; i < _data.Quotes.Count; i++)
            {
                if (_data.Quotes[i].Id != i + 1) changed++;
                _data.Quotes[i].Id = i + 1;
            }
            _data.NextId = _data.Quotes.Count + 1;
            Save();
        }
        Changed?.Invoke();
        return changed;
    }

    /// <summary>
    /// Imports quotes. Appending gives every imported quote a new id after the existing ones; replacing clears the
    /// database first and keeps the imported ids where they are positive and unique. Returns how many were imported.
    /// </summary>
    public int Import(IEnumerable<Quote> quotes, bool replace)
    {
        var incoming = quotes.Where(q => !string.IsNullOrWhiteSpace(q.Text)).Select(Json.Clone).ToList();
        lock (_gate)
        {
            if (replace)
            {
                _data.Quotes.Clear();
                _data.NextId = 1;
                var used = new HashSet<int>();
                var keep = incoming.Where(q => q.Id > 0 && used.Add(q.Id)).ToHashSet();
                foreach (var q in incoming.Where(q => !keep.Contains(q))) q.Id = 0;
                var next = keep.Count == 0 ? 1 : keep.Max(q => q.Id) + 1;
                foreach (var q in incoming.Where(q => q.Id == 0)) q.Id = next++;
                _data.NextId = next;
            }
            else
            {
                if (_data.NumberFromHighest && incoming.Count > 0
                    && (incoming.Count - 1L + _data.NextId > int.MaxValue || _data.Quotes.Any(q => q.Id == int.MaxValue)))
                    throw new InvalidOperationException("There are no quote numbers left for this import. Delete the highest quote or re-index the list.");
                foreach (var q in incoming) q.Id = _data.NumberFromHighest ? TakeNextNumber() : _data.NextId++;
            }
            var now = _time.GetUtcNow();
            foreach (var q in incoming)
            {
                q.Text = q.Text.Trim();
                if (q.CreatedAt == default && !q.DateUnknown) q.CreatedAt = now;
                _data.Quotes.Add(q);
            }
            _data.Quotes.Sort((a, b) => a.Id.CompareTo(b.Id));
            Save();
        }
        Changed?.Invoke();
        return incoming.Count;
    }

    /// <summary>
    /// Adds quotes that already have their numbers, keeping gaps and whatever is missing: no date, game or user is
    /// filled in (a quote without a date is marked <see cref="Quote.DateUnknown"/>). One save and one
    /// <see cref="Changed"/>; no quote triggers fire. A taken number is never overwritten or changed: the quote comes
    /// back instead. Afterwards the next new quote gets the highest number plus one, as the other bot numbers them.
    /// </summary>
    public NumberedQuotesResult AddNumbered(IEnumerable<Quote> quotes)
    {
        var incoming = quotes.Select(Json.Clone).ToList();
        var added = new List<int>();
        var clashes = new List<Quote>();
        var unusable = new List<Quote>();
        lock (_gate)
        {
            var used = _data.Quotes.Select(q => q.Id).ToHashSet();
            foreach (var q in incoming)
            {
                if (q.Id <= 0 || q.Id == int.MaxValue || string.IsNullOrWhiteSpace(q.Text)) unusable.Add(q);
                else if (!used.Add(q.Id)) clashes.Add(q);
                else
                {
                    q.Text = q.Text.Trim();
                    q.User = q.User.Trim().TrimStart('@');
                    q.Game = q.Game.Trim();
                    q.DateUnknown = q.CreatedAt == default;
                    _data.Quotes.Add(q);
                    added.Add(q.Id);
                }
            }
            if (added.Count > 0)
            {
                _data.Quotes.Sort((a, b) => a.Id.CompareTo(b.Id));
                _data.NumberFromHighest = true;
                _data.NextId = NextAfterHighest();
                Save();
            }
        }
        if (added.Count > 0) Changed?.Invoke();
        return new NumberedQuotesResult(added, clashes, unusable);
    }

    internal (IReadOnlyDictionary<int, Quote> Quotes, bool FromHighest) State()
    {
        lock (_gate) return (_data.Quotes.DistinctBy(q => q.Id).ToDictionary(q => q.Id, Json.Clone), _data.NumberFromHighest);
    }

    /// <summary>
    /// Puts or removes quotes by number for an import or its undo, all or none, without quote triggers. Who said a quote is
    /// kept as it is now.
    /// </summary>
    /// <param name="fromHighest">Whether a new quote gets the highest number plus one; null leaves that alone.</param>
    /// <param name="check">Called with the quotes as they are, under the lock. It throws to stop.</param>
    internal void ChangeImported(IReadOnlyDictionary<int, Quote?> changes, bool? fromHighest, Action<IReadOnlyDictionary<int, Quote>, bool> check)
    {
        lock (_gate)
        {
            var now = _data.Quotes.DistinctBy(q => q.Id).ToDictionary(q => q.Id);
            check(now, _data.NumberFromHighest);
            foreach (var (number, quote) in changes)
            {
                if (quote is null || !now.TryGetValue(number, out var old)) continue;
                (quote.User, quote.UserId, quote.Platform) = (old.User, old.UserId, old.Platform);
            }
            _data.Quotes.RemoveAll(q => changes.ContainsKey(q.Id));
            _data.Quotes.AddRange(changes.Values.OfType<Quote>());
            _data.Quotes.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (fromHighest == true && !_data.NumberFromHighest) _data.NextBeforeImport = _data.NextId;
            var next = NextAfterHighest();
            if (fromHighest == false) (_data.NextId, _data.NextBeforeImport) = (Math.Max(next, _data.NextBeforeImport ?? 1), null);
            _data.NumberFromHighest = fromHighest ?? _data.NumberFromHighest;
            _data.NextId = _data.NumberFromHighest ? next : Math.Max(next, _data.NextId);
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Puts whole quotes in place by number, or takes them away (null), for an import or its undo. One save, no quote
    /// triggers. Returns what was there, and the number the next quote would have got.
    /// </summary>
    /// <param name="next">Only for the undo: the number it returned.</param>
    internal (IReadOnlyDictionary<int, Quote?> Before, int Next) Put(IReadOnlyDictionary<int, Quote?> changes, int? next = null)
    {
        Dictionary<int, Quote?> before;
        int nextBefore;
        lock (_gate)
        {
            nextBefore = _data.NextId;
            var now = _data.Quotes.DistinctBy(q => q.Id).ToDictionary(q => q.Id);
            before = changes.Keys.ToDictionary(n => n, now.GetValueOrDefault);
            _data.Quotes.RemoveAll(q => changes.ContainsKey(q.Id));
            _data.Quotes.AddRange(changes.Values.OfType<Quote>().Select(Json.Clone));
            _data.Quotes.Sort((a, b) => a.Id.CompareTo(b.Id));
            _data.NextId = _data.NumberFromHighest ? NextAfterHighest() : Math.Max(NextAfterHighest(), next ?? _data.NextId);
            Save();
        }
        Changed?.Invoke();
        return (before, nextBefore);
    }

    /// <summary>The quote with the highest number, or null when there are none.</summary>
    public Quote? Last()
    {
        lock (_gate) return _data.Quotes.Count == 0 ? null : Json.Clone(_data.Quotes.MaxBy(q => q.Id)!);
    }

    /// <summary>Publishes quotes.shown for a quote a sub-action or script displayed.</summary>
    public void MarkShown(Quote quote) => _bus?.Publish(new BotEvent(QuoteEvents.Shown, ToArgs(quote)));

    /// <summary>Arguments describing a quote: quoteId, quote, quoteUser, quoteUserId, quotePlatform, quoteGame, quoteDate, quoteTimestamp.</summary>
    public static Dictionary<string, object?> ToArgs(Quote quote) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["quoteId"] = quote.Id,
        ["quote"] = quote.Text,
        ["quoteUser"] = quote.User,
        ["quoteUserId"] = quote.UserId,
        ["quotePlatform"] = quote.Platform,
        ["quoteGame"] = quote.Game,
        ["quoteDate"] = quote.DateUnknown ? "" : quote.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd", ExtrasText.Inv),
        ["quoteTimestamp"] = quote.DateUnknown ? "" : quote.CreatedAt.ToString("o", ExtrasText.Inv),
        ["quoteTime"] = quote.DateUnknown ? "" : quote.CreatedAt.LocalDateTime,
    };

    /// <summary>Parses "12" or "#12"; 0 when not a positive number.</summary>
    public static int ParseId(string? text)
    {
        var t = ExtrasText.Clean(text).TrimStart('#');
        return int.TryParse(t, System.Globalization.NumberStyles.None, ExtrasText.Inv, out var id) && id > 0 ? id : 0;
    }

    public void Flush() => _file?.Flush();

    /// <summary>Writes pending changes to disk now; returns why that failed, or null.</summary>
    public Exception? TrySave() => _file?.TrySave();

    private static bool Matches(Quote q, string query) =>
        q.Text.Contains(query, StringComparison.OrdinalIgnoreCase)
        || q.User.Contains(query, StringComparison.OrdinalIgnoreCase)
        || q.Game.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void OnEvent(BotEvent e)
    {
        if (e.Type.StartsWith("quotes.", StringComparison.Ordinal) || e.Type == Chat.ChatHub.MessageEvent) return;
        foreach (var key in GameKeys)
        {
            var value = e.Args.GetString(key).Trim();
            if (value.Length == 0) continue;
            CurrentGame = value;
            return;
        }
    }

    string Users.IViewerDataStore.Name => "quotes";

    IEnumerable<Users.ViewerHolding> Users.IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return _data.Quotes.Where(q => IsOn(q, platform) && (q.UserId.Length > 0 || q.User.Length > 0))
                .Select(q => new Users.ViewerHolding(q.UserId, q.User, true, Written: q.CreatedAt == default ? null : q.CreatedAt)).ToArray();
    }

    void Users.IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, Users.ViewerName> names)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var q in _data.Quotes.Where(q => IsOn(q, platform)))
            {
                if (!names.TryGetValue(q.UserId, out var name)) continue;
                q.User = name.Replace(q.User);
                changed = true;
            }
            if (changed) Save();
        }
    }

    private static bool IsOn(Quote q, string platform) => string.Equals(q.Platform, platform, StringComparison.OrdinalIgnoreCase);

    /// <summary>Keeps the quotes (the stream's content) but removes who said or added them.</summary>
    int Users.IViewerDataStore.Forget(Func<Users.ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var quotes = _data.Quotes.Where(q => q.Platform.Length > 0 && match(new Users.ViewerRef(q.Platform, q.UserId, q.User))).ToList();
            foreach (var q in quotes)
            {
                q.User = "";
                q.UserId = "";
            }
            if (quotes.Count > 0) Save();
            return quotes.Count;
        }
    }

    private int NextAfterHighest() => _data.Quotes.Count == 0 ? 1
        : (int)Math.Min((long)_data.Quotes[^1].Id + 1, int.MaxValue);

    private int TakeNextNumber()
    {
        var id = _data.NextId;
        if (id < int.MaxValue) _data.NextId++;
        return id;
    }

    private void Save() => _file?.ScheduleSave();

    private void Raise(string type, Quote quote)
    {
        Changed?.Invoke();
        _bus?.Publish(new BotEvent(type, ToArgs(quote)));
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _file?.Dispose();
    }
}
