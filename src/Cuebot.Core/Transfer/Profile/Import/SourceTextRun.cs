using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Read-only services for an imported action. Created only on a marked run.</summary>
public sealed record SourceTextServices(UserRegistry? Users = null, PointsService? Points = null, QuoteStore? Quotes = null,
    ChatHub? Chat = null, AccountLinks? Links = null, IEnumerable<ISourceTextProvider>? Providers = null,
    WatchTimeService? Watch = null, ViewerNotes? Notes = null, ViewerQueue? Queue = null)
{
    /// <summary>How long one question to a platform, or one large local list, may take.</summary>
    internal TimeSpan ReadLimit { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Whether an account (platform, ID, name) is in the group of viewers the other bot left out.</summary>
    internal Func<string, string, string, bool>? LeftOut { get; init; }
}

/// <summary>Channel information a platform can supply without running an action or changing its arguments.</summary>
public interface ISourceTextProvider
{
    string Platform { get; }
    Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct);
}

public enum SourceTextQuery { Accounts, Channel, Stream, Followers, Subscribers, User, Follow, Subscription, Ads }

/// <summary>Shared by concurrent lanes, never by nested actions. Large lists and platform reads are shared across fields.</summary>
internal sealed class SourceTextRun(SourceTextServices services)
{
    internal SourceTextServices Services => services;
    private const int MaxReads = 16;
    /// <summary>A long loop asks again after this time, and a platform that did not answer gets another chance.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private sealed record Question(DateTimeOffset At, Lazy<Task> Answer);
    private readonly ConcurrentDictionary<(string Platform, SourceTextQuery Query, string User), Question> _reads = new();
    private readonly ConcurrentDictionary<(string Platform, string User, string Key), string> _data = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _silent = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Platform, string Login), Lazy<UserRecord?>> _users = new();
    private readonly ConcurrentDictionary<string, (long Version, Snapshot<IReadOnlyList<PointsEntry>> List)> _boards = new(StringComparer.Ordinal);
    private Snapshot<Quote>? _lastQuote;
    private Snapshot<IReadOnlyList<UserRecord>>? _present;
    private Snapshot<IReadOnlyList<WatchTimeRow>>? _watched;

    internal Snapshot<Quote> LastQuote => _lastQuote ??= new(() => services.Quotes?.All().MaxBy(q => q.Id), services.ReadLimit);
    internal Snapshot<IReadOnlyList<UserRecord>> Present => _present ??= new(() => services.Users?.PresentUsers() ?? [], services.ReadLimit);
    /// <summary>Who watched longest; null values while Cuebot has never counted.</summary>
    internal Snapshot<IReadOnlyList<WatchTimeRow>> Watched => _watched ??= new(() => Watch?.Leaderboard(100), services.ReadLimit);
    /// <summary>Null while watch time is off and there is none saved: then a number would be a guess.</summary>
    internal WatchTimeService? Watch => services.Watch is { HasData: true } watch ? watch : null;
    private readonly Lazy<TextCodeNames> _names = new(() =>
    {
        var names = new TextCodeNames();
        foreach (var currency in services.Points?.Currencies ?? [])
        {
            names.AddCurrency(currency.VariableName, currency.Ranks is { Count: > 0 });
            names.AddCurrency(currency.Name, currency.Ranks is { Count: > 0 });
            names.AddCurrency(currency.Imported?.Code ?? "", currency.Ranks is { Count: > 0 });
        }
        return names;
    });

    // The stores themselves are synchronous. Bound the wait for a large snapshot during step preparation.
    // A detached context can still read local data directly, without starting any provider or network work.
    internal sealed class Snapshot<T> where T : class
    {
        private readonly Lazy<T?> _value;
        private readonly Lazy<Task> _read;

        public Snapshot(Func<T?> load, TimeSpan limit)
        {
            _value = new(load);
            _read = new(async () =>
            {
                try { await Task.Run(() => _value.Value).WaitAsync(limit).ConfigureAwait(false); }
                catch (TimeoutException) { TimedOut = true; }
            });
        }

        private bool TimedOut { get; set; }
        public Task PrepareAsync(CancellationToken ct) => _read.Value.WaitAsync(ct);
        public T? Value => TimedOut ? null : _value.Value;
    }

    internal UserRecord? Find(string platform, string login) => _users.GetOrAdd((platform, login),
        key => new(() => services.Users?.FindByName(key.Platform, key.Login))).Value;
    internal Snapshot<IReadOnlyList<PointsEntry>> Board(string currency) => _boards.GetOrAdd(currency,
        key => (services.Points?.Version ?? 0, new(() => services.Points?.Leaderboard(null, 0, key) ?? [], services.ReadLimit))).List;

    internal TextCodeNames Names => _names.Value;

    public string Resolve(ActionRunContext context, string text) =>
        string.IsNullOrEmpty(text) || text.AsSpan().IndexOfAny("$%~\\") < 0 ? text : new SourceTextField(this, context).Render(text);

    public async Task PrepareAsync(ActionRunContext context, ISubActionHandler handler, SubActionDefinition step, CancellationToken ct)
    {
        Forget(context.Globals.Text.Clock.GetUtcNow());
        var field = new SourceTextField(this, context);
        foreach (var d in handler.Parameters)
        {
            // A setting of several lines that is not filled in here is filled in line by line, by the step itself.
            if (d.Kind == ParameterKind.Code || !d.ResolveVariables && d.Kind != ParameterKind.Multiline) continue;
            var raw = step.Parameters.GetValueOrDefault(d.Key, d.DefaultValue);
            if (raw.Length > SourceTextField.MaxLength) continue;
            var remaining = 1024;
            foreach (Match match in SourceTextPieces.Token().Matches(raw))
            {
                if (--remaining < 0) break;
                ct.ThrowIfCancellationRequested();
                if (match.Value[0] != '$') continue;
                var code = TextCodes.Read(match.Value[1..], Names);
                if (code.Status is TextCodeStatus.Answered or TextCodeStatus.Differs && code.Replacement is null && !TextCodes.Events.Contains(code.Name))
                    await field.PrepareAsync(code.Name, ct).ConfigureAwait(false);
            }
        }
    }

    internal string? Read(string platform, string user, string key) => _data.GetValueOrDefault((platform, user, key));

    /// <summary>Before each step: what an earlier step or a minute of waiting may have changed is looked up again.</summary>
    private void Forget(DateTimeOffset now)
    {
        _lastQuote = null;
        _present = null;
        _watched = null;
        _users.Clear();
        foreach (var (currency, board) in _boards)
            if (board.Version != services.Points?.Version) _boards.TryRemove(currency, out _);
        foreach (var (platform, since) in _silent)
            if (Old(since)) _silent.TryRemove(platform, out _);
        // Answers about one person or channel share a place, so they go together.
        foreach (var (platform, _, user) in _reads.Where(r => Old(r.Value.At)).Select(r => r.Key).ToArray())
        {
            foreach (var key in _reads.Keys.Where(k => k.Platform == platform && k.User == user)) _reads.TryRemove(key, out _);
            foreach (var key in _data.Keys.Where(k => k.Platform == platform && k.User == user)) _data.TryRemove(key, out _);
        }
        bool Old(DateTimeOffset at) => (now - at).Duration() > Fresh;
    }

    internal async Task FetchAsync(ActionRunContext context, string platform, SourceTextQuery query, string user, CancellationToken ct)
    {
        var provider = services.Providers?.FirstOrDefault(p => p.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase));
        if (provider is null || _silent.ContainsKey(platform)) return;
        var key = (platform, query, user);
        if (_reads.Count >= MaxReads && !_reads.ContainsKey(key)) return;
        // The question outlives the step that asked it: another step at the same time may be waiting for it too.
        await _reads.GetOrAdd(key, _ => new(context.Globals.Text.Clock.GetUtcNow(), new(LoadAsync))).Answer.Value.WaitAsync(ct).ConfigureAwait(false);

        async Task LoadAsync()
        {
            using var timeout = new CancellationTokenSource(services.ReadLimit);
            string? problem = null;
            try
            {
                var data = await provider.ReadAsync(query, user, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
                if (data.Count == 0) problem = "nothing known (signed out?)";
                foreach (var (name, value) in data)
                    if (value is not null)
                    {
                        _data[(platform, user, name)] = VariableResolver.Format(value);
                        if (query == SourceTextQuery.User && data.TryGetValue("userId", out var id) && id is string { Length: > 0 })
                            _data[(platform, "id:" + id, name)] = VariableResolver.Format(value);
                    }
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                _silent[platform] = context.Globals.Text.Clock.GetUtcNow(); // one wait is enough, not one for every code
                problem = "no answer in time";
            }
            catch (Exception ex)
            {
                problem = ex.GetType().Name; // the message can hold a viewer's name
            }
            // Offline, signed out or not allowed: the codes stay visible, and the log says why once.
            if (problem is not null) context.Globals.Text.ReportError($"Old text codes: {platform} did not give '{query}': {problem}. The codes stay in the text.");
        }
    }
}
