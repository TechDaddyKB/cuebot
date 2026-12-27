using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Read-only services for an imported action. Created only on a marked run.</summary>
public sealed record SourceTextServices(UserRegistry? Users = null, PointsService? Points = null, QuoteStore? Quotes = null,
    ChatHub? Chat = null, AccountLinks? Links = null, IEnumerable<ISourceTextProvider>? Providers = null);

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
    private readonly ConcurrentDictionary<(string Platform, SourceTextQuery Query, string User), Lazy<Task>> _reads = new();
    private readonly ConcurrentDictionary<(string Platform, string User, string Key), string> _data = new();
    internal readonly Snapshot<string> LastQuote = new(() => services.Quotes?.All().MaxBy(q => q.Id)?.Text);
    private readonly ConcurrentDictionary<(string Platform, string Login), Lazy<UserRecord?>> _users = new();
    private readonly ConcurrentDictionary<string, Snapshot<IReadOnlyList<PointsEntry>>> _boards = new(StringComparer.Ordinal);
    internal readonly Snapshot<IReadOnlyList<UserRecord>> Present = new(() => services.Users?.PresentUsers() ?? []);
    private readonly Lazy<TextCodeNames> _names = new(() =>
    {
        var names = new TextCodeNames();
        foreach (var currency in services.Points?.Currencies ?? [])
        {
            names.AddCurrency(currency.VariableName);
            names.AddCurrency(currency.Name);
        }
        return names;
    });

    // The stores themselves are synchronous. Bound the wait for a large snapshot during step preparation.
    // A detached context can still read local data directly, without starting any provider or network work.
    internal sealed class Snapshot<T> where T : class
    {
        private readonly Lazy<T?> _value;
        private readonly Lazy<Task> _read;

        public Snapshot(Func<T?> load)
        {
            _value = new(load);
            _read = new(async () =>
            {
                try { await Task.Run(() => _value.Value).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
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
        key => new(() => services.Points?.Leaderboard(null, 0, key) ?? []));

    internal TextCodeNames Names => _names.Value;

    public string Resolve(ActionRunContext context, string text) =>
        string.IsNullOrEmpty(text) || text.AsSpan().IndexOfAny("$%~\\") < 0 ? text : new SourceTextField(this, context).Render(text);

    public async Task PrepareAsync(ActionRunContext context, ISubActionHandler handler, SubActionDefinition step, CancellationToken ct)
    {
        var field = new SourceTextField(this, context);
        foreach (var d in handler.Parameters)
        {
            if (d.Kind == ParameterKind.Code || !d.ResolveVariables && !(handler.TypeId == "core.runAction" && d.Key == "arguments")) continue;
            var raw = step.Parameters.GetValueOrDefault(d.Key, d.DefaultValue);
            if (raw.Length > SourceTextField.MaxLength) continue;
            var remaining = 1024;
            foreach (Match match in SourceTextField.Token().Matches(raw))
            {
                if (--remaining < 0) break;
                ct.ThrowIfCancellationRequested();
                if (match.Value[0] != '$') continue;
                var code = TextCodes.Read(match.Value[1..], Names);
                if (code.Status == TextCodeStatus.Differs && code.Replacement is null)
                    await field.PrepareAsync(code.Name, ct).ConfigureAwait(false);
            }
        }
    }

    internal string? Read(string platform, string user, string key) => _data.GetValueOrDefault((platform, user, key));

    internal Task FetchAsync(string platform, SourceTextQuery query, string user, CancellationToken ct)
    {
        var provider = services.Providers?.FirstOrDefault(p => p.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase));
        if (provider is null) return Task.CompletedTask;
        var key = (platform, query, user);
        if (_reads.Count >= 16 && !_reads.ContainsKey(key)) return Task.CompletedTask;
        return _reads.GetOrAdd(key, _ => new Lazy<Task>(LoadAsync)).Value;

        async Task LoadAsync()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                var data = await provider.ReadAsync(query, user, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
                foreach (var (name, value) in data)
                    if (value is not null)
                    {
                        _data[(platform, user, name)] = VariableResolver.Format(value);
                        if (query == SourceTextQuery.User && data.TryGetValue("userId", out var id) && id is string { Length: > 0 })
                            _data[(platform, "id:" + id, name)] = VariableResolver.Format(value);
                    }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Offline, timed out or lacking permission: keep the code visible. Do not log a viewer's data.
            }
        }
    }
}
