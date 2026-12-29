using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.ChatGames;

public sealed record RoundStatus(Guid Id, string Game, int Players, decimal Held, DateTimeOffset EndsAt);

/// <summary>One open round per game, one entry per linked person. All callbacks run after the points file commits.</summary>
public sealed partial class RoundCoordinator : IDisposable, IPeriodicService, IViewerDataStore
{
    private sealed record Player(GameBet Bet, ChatPermission Role, CommandAdmission? Admission);
    private sealed class Round(ChatGame game, PointsCurrency currency, DateTimeOffset deadline, ViewerRef? target)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public ChatGame Game { get; } = game;
        public PointsCurrency Currency { get; } = currency;
        public DateTimeOffset Deadline { get; set; } = deadline;
        public ViewerRef? Target { get; set; } = target;
        public List<Player> Players { get; } = [];
        public bool Aborting { get; set; }
    }

    private readonly object _gate = new();
    private readonly ProfileService _profile;
    private readonly PointsService _points;
    private readonly EventBus _bus;
    private readonly AppLog _log;
    private readonly CommandRequirements _commands;
    private readonly TimeProvider _clock;
    private readonly GameRules _rules;
    private readonly IDisposable _subscription;
    private readonly Dictionary<Guid, Round> _rounds = [];
    private readonly Dictionary<string, (ViewerRef Viewer, DateTimeOffset At)> _speakers = [];
    private readonly Dictionary<(string, string), DateTimeOffset> _messages = [];
    private readonly Dictionary<string, DateTimeOffset> _nextHint = [];
    private bool _stopped;
    public event Action? Changed;
    internal Func<string, string, Task>? Send { get; init; }
    internal Func<ActionEngine>? Engine { get; init; }
    internal Func<IEnumerable<string>>? Reserved { get; init; }
    internal AccountStandings? Standings { get; init; }
    internal UserVariables? Variables { get; init; }

    public RoundCoordinator(ProfileService profile, PointsService points, EventBus bus, AppLog log, CommandRequirements commands,
        TimeProvider? time = null, GameRules? rules = null)
    {
        (_profile, _points, _bus, _log, _commands) = (profile, points, bus, log, commands);
        _clock = time ?? TimeProvider.System;
        _rules = rules ?? new();
        _subscription = bus.Subscribe(Receive);
        _points.CollectRefundableCurrencies += Held;
        _profile.Changed += Refresh;
    }

    private void Held(HashSet<string> names)
    {
        lock (_gate) foreach (var round in _rounds.Values) names.Add(round.Currency.VariableName);
    }

    public RoundStatus? Status(Guid game)
    {
        lock (_gate) return _rounds.TryGetValue(game, out var round)
            ? new(round.Id, round.Game.Name, round.Players.Count, round.Players.Sum(p => (decimal)p.Bet.Amount), round.Deadline) : null;
    }

    public string? Conflict(ChatGame game)
    {
        if (_profile.Snapshot.ChatGames.Any(g => g.Id != game.Id && (Same(g.Name, game.Name) || g.Enabled && Same(g.Command, game.Command))) ||
            Reserved?.Invoke().Contains(game.Command, StringComparer.OrdinalIgnoreCase) == true)
            return $"The game name or {game.Command} is already in use. Choose another.";
        return null;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static string Key(ViewerRef v) => ViewerMove.Key(v.Platform, v.UserId);
    private bool Eligible(PointsCurrency currency, ViewerRef v) =>
        Standings?.IsKnownBot(v.UserName) != true && Standings?.IsBanned(v.Platform, v.UserId, v.UserName) != true && _points.GameAllowed(currency, v);

    private void Receive(BotEvent e)
    {
        if (e.Type != ChatHub.MessageEvent || e.ChatSource is not { CanDelete: true } message ||
            !_profile.Snapshot.ChatGames.Any(g => g.Enabled)) return;
        var a = e.Args;
        if (a.GetValueOrDefault(ChatHub.PlatformArgsKey) is IReadOnlyDictionary<string, object?> source &&
            (source.GetBool("isTest") || source.GetBool("isReplay") || source.GetBool("isEmulated"))) return;
        if (a.GetBool("isInternal") || a.GetBool("isSharedChat") || a.GetBool("isBot") || a.GetBool("isBotAccount") ||
            a.GetBool("isBroadcaster") || a.GetBool("isTest") || a.GetString("messageKind") is not ("" or "Message") ||
            string.IsNullOrWhiteSpace(message.UserId) || string.IsNullOrWhiteSpace(message.Id) || string.IsNullOrWhiteSpace(message.User) ||
            string.IsNullOrWhiteSpace(message.Platform)) return;
        var now = _clock.GetUtcNow();
        if (message.Time > now.AddSeconds(5) || message.Time < now.AddSeconds(-30)) return;
        var actor = new ViewerRef(message.Platform.ToLowerInvariant(), message.UserId, message.User);
        var text = a.CommandText();
        var word = text.Trim().Split((char[]?)null, 2)[0];
        var game = _profile.Snapshot.ChatGames.FirstOrDefault(g => g.Enabled && Same(g.Command, word) &&
            (string.IsNullOrEmpty(g.Platform) || Same(g.Platform, actor.Platform)));
        lock (_gate)
        {
            if (_stopped || !_messages.TryAdd((actor.Platform, message.Id), now)) return;
            _speakers[Key(actor)] = (actor, message.Time);
        }
        if (game is null || game.Problem() is not null || Conflict(game) is not null) return;
        var match = CommandMatcher.Match(text, game.Command, CommandMode.Basic, CommandLocation.Start, false);
        if (match is null) return;
        try
        {
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(actor.Platform + ":" + message.Id)));
            Change(after => Join(game, actor, a, match, key, after));
        }
        catch (Exception ex) when (ex is InvalidOperationException or OverflowException)
        {
            lock (_gate)
            {
                if (_nextHint.GetValueOrDefault(actor.Platform) > now) return;
                _nextHint[actor.Platform] = now.AddSeconds(5);
            }
            _ = Say(actor.Platform, ex is OverflowException ? "Check the linked points balance." : ex.Message);
        }
    }

    private void Change(Action<List<Action>> action)
    {
        var after = new List<Action>();
        try
        {
            lock (_gate)
            {
                if (_stopped) return;
                _commands.Cooldowns.Locked(() => _points.WithGameLock(() => { action(after); return true; }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Chat games", "Could not save the bets. Check the profile folder and free disk space.", ex);
            throw new InvalidOperationException("Could not save the bets. Check disk space before playing again.", ex);
        }
        finally
        {
            foreach (var publish in after)
                try { publish(); }
                catch (Exception ex) { _log.Error("Chat games", "A result could not be delivered.", ex); }
            if (after.Count > 0) Changed?.Invoke();
        }
    }

    private void Join(ChatGame game, ViewerRef actor, IReadOnlyDictionary<string, object?> args, CommandMatch match, string key, List<Action> after)
    {
        if (!_profile.Snapshot.ChatGames.Contains(game) || _points.AlreadyPlayed(key)) return;
        var now = _clock.GetUtcNow();
        var c = _points.GetCurrency(game.Currency);
        if (c is null || !Same(c.VariableName, game.Currency)) throw new InvalidOperationException("Choose a points currency for this game.");
        if (!Eligible(c, actor)) return;
        var existing = _rounds.GetValueOrDefault(game.Id);
        if (existing is not null && (existing.Deadline <= now || !Valid(existing)))
        {
            Finish(existing, after);
            return;
        }
        var role = ChatArgs.RoleOf(args);
        if (existing is null && role < game.StarterRole) return;
        var accepting = existing is not null && game.Kind == ChatGameKind.Duel;
        if (existing is not null && (existing.Players.Count >= game.PlayerLimit && !accepting ||
            existing.Players.Any(p => p.Bet.Accounts.Contains(Key(actor))))) return;
        if (accepting && (Key(existing!.Target!) != Key(actor) || match.Words.Count > 0)) return;
        var words = match.Words.ToList();
        var named = game.Versus && words.Count > 0 && words[0].StartsWith('@') ? words[0][1..] : "";
        if (named.Length > 0) words.RemoveAt(0);
        if (words.Count > 1) throw new InvalidOperationException("Use one bet. Put @name before it to pick a player.");
        var stake = accepting ? existing!.Players[0].Bet.Amount :
            game.Stake(words.FirstOrDefault() ?? "", _points.Get(actor.Platform, actor.UserId, c.VariableName));
        var target = game.Versus && !accepting ? Opponent(game, actor, named, c, stake, now) : existing?.Target;
        var round = existing ?? new Round(game, c, now.AddSeconds(game.Seconds), target);
        var bet = _points.PlanBet(round.Id, c, actor, stake);
        var other = game.Kind == ChatGameKind.Steal ? _points.PlanBet(round.Id, c, target!, stake) : null;
        var admission = Admit(game, actor, existing is null);
        CommandAdmission? protection = null;
        var waits = game.Kind == ChatGameKind.Heist || game.Kind == ChatGameKind.Duel && !accepting;
        try
        {
            if (other is not null)
                protection = Admit(game, target!, false);
            // A game that ends right now is saved once, together with its result.
            after.Add(_points.TakeBets(c, other is null ? [bet] : [bet, other], key, save: waits));
        }
        catch
        {
            admission.Refund();
            protection?.Refund();
            throw;
        }
        _rounds[game.Id] = round;
        round.Players.Add(new(bet, role, admission));
        if (other is not null) round.Players.Add(new(other, ChatPermission.Everyone, protection));
        if (waits)
        {
            var first = existing is null;
            Emit(after, round, round.Players[^1], first ? "opened" : "joined", first ? game.Started : game.Joined, chat: first);
        }
        else Finish(round, after);
    }

    private CommandAdmission Admit(ChatGame game, ViewerRef viewer, bool opening)
    {
        var command = new CommandDefinition
        {
            Id = game.Id, Name = game.Name, ExtraRules = new() { Requirements =
            [
                new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Person, Seconds = game.PersonWait },
                new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Command, Seconds = opening ? game.GameWait : 0 },
            ] },
        };
        if (!opening) command.ExtraRules.Requirements.RemoveAt(1);
        var identity = new Dictionary<string, object?>
        {
            ["platform"] = viewer.Platform, ["userId"] = viewer.UserId,
        };
        var result = _commands.CheckAndCharge(command, identity, new(game.Command, "", []));
        if (!result.Allowed) throw new InvalidOperationException(result.Failure?.Reason ?? "Please wait before playing again.");
        return result;
    }

    private ViewerRef Opponent(ChatGame game, ViewerRef actor, string name, PointsCurrency currency, long stake, DateTimeOffset now)
    {
        if (game.Selection == Opponents.Named && name.Length == 0) throw new InvalidOperationException("Put @name before the bet.");
        if (game.Selection == Opponents.Random && name.Length != 0) throw new InvalidOperationException("This game picks the other player.");
        var possible = _speakers.Values.Where(s => s.At >= now.AddMinutes(-5) && s.At <= now.AddSeconds(5) &&
            s.Viewer.Platform == actor.Platform && (name.Length == 0 || Same(name, s.Viewer.UserName.TrimStart('@'))))
            .Select(s => s.Viewer).ToList();
        if (name.Length > 0 && possible.Count != 1) throw new InvalidOperationException("Pick one person who chatted here in the last five minutes.");
        possible.RemoveAll(v => !Eligible(currency, v) || _points.SameWallet(v.Platform, v.UserId, actor.Platform, actor.UserId) ||
            _points.Get(v.Platform, v.UserId, currency.VariableName) < stake);
        if (possible.Count == 0) throw new InvalidOperationException("No recent player can match that bet.");
        return possible[_rules.Next(possible.Count)];
    }

    private bool Valid(Round r) => !r.Aborting && _points.GetCurrency(r.Currency.VariableName) is { } c &&
        r.Players.All(p => _points.Intact(p.Bet) && Eligible(c, p.Bet.Player)) &&
        _profile.Snapshot.ChatGames.Any(g => g.Id == r.Game.Id && (ReferenceEquals(g, r.Game) || Json.Same(g, r.Game)));

    public bool Close(Guid game, Guid round, bool cancel = false)
    {
        var done = false;
        Change(after =>
        {
            if (!_rounds.TryGetValue(game, out var r) || r.Id != round) return;
            Finish(r, after, cancel);
            done = true;
        });
        return done;
    }

    private void Refresh()
    {
        lock (_gate)
            if (!_profile.Snapshot.ChatGames.Any(g => g.Enabled)) _speakers.Clear();
        Tick(_clock.GetUtcNow());
    }

    public void Tick(DateTimeOffset now)
    {
        lock (_gate)
        {
            foreach (var key in _speakers.Where(s => s.Value.At < now.AddMinutes(-5)).Select(s => s.Key).ToList()) _speakers.Remove(key);
            foreach (var key in _messages.Where(s => s.Value < now.AddMinutes(-1)).Select(s => s.Key).ToList()) _messages.Remove(key);
            if (_rounds.Count == 0) return;
        }
        try
        {
            Change(after =>
            {
                foreach (var r in _rounds.Values.ToList())
                {
                    // The clock was set back: nobody's bet waits longer than one round for it.
                    if (r.Deadline > now.AddSeconds(r.Game.Seconds)) r.Deadline = now.AddSeconds(r.Game.Seconds);
                    if (r.Deadline <= now || !Valid(r)) Finish(r, after);
                }
            });
        }
        catch (InvalidOperationException ex) { _log.Warn("Chat games", ex.Message); }
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _points.CollectRefundableCurrencies -= Held;
        _profile.Changed -= Refresh;
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true;
            foreach (var r in _rounds.Values)
            {
                try { _points.WithGameLock(() => _points.ReturnBets(r.Id, r.Currency)); }
                catch (Exception ex) { _log.Error("Chat games", "The open bets will be returned at next start.", ex); }
            }
            _rounds.Clear();
            _speakers.Clear();
            _messages.Clear();
        }
    }
}
