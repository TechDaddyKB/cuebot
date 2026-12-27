using Cuebot.Core.Actions;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;

namespace Cuebot.Core.Commands;

/// <summary>Optional review gate. No registered gate means no review restriction.</summary>
public interface ICommandActionReadiness
{
    bool CanStart(ActionDefinition action);
}

/// <summary>Null means the named rank or system isn't available.</summary>
public interface ICommandRanks
{
    bool? Meets(string platform, string userId, string currency, string rank, RankComparison comparison);
}

public sealed record CommandParticipant(IReadOnlyDictionary<string, object?> Chat, CommandMatch Match)
{
    public Dictionary<string, object?> Inputs { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal string Platform => Chat.GetString("platform");
    internal string Id => Chat.GetString("userId");
    internal string User => Chat.GetString("userName") is { Length: > 0 } name ? name : Chat.GetString("user");
}

public sealed record CommandFailure(string Reason, int Index = -1, TimeSpan Remaining = default);

/// <summary>One receipt for the whole group. Refund once if dispatch fails, or on an explicit later refund.</summary>
public sealed class CommandAdmission
{
    private Action? _refund;
    public IReadOnlyList<CommandParticipant> Runs { get; }
    public CommandFailure? Failure { get; }
    public bool Allowed => Runs.Count > 0;
    public bool Waiting => !Allowed && Failure is null;

    internal CommandAdmission(CommandFailure? failure = null) => (Failure, Runs) = (failure, []);
    internal CommandAdmission(IReadOnlyList<CommandParticipant> runs, Action refund) => (Runs, _refund) = (runs, refund);
    public void Refund() => Interlocked.Exchange(ref _refund, null)?.Invoke();
}

/// <summary>One shared admission service for chat and calls from another action. No background timers or saved expiries.</summary>
public sealed partial class CommandRequirements(PointsService? points = null, TimeProvider? time = null,
    GroupStore? groups = null, UserRegistry? users = null, AccountLinks? links = null, ViewerStatusCache? status = null,
    ICommandRanks? ranks = null, ICommandActionReadiness? readiness = null, CooldownTracker? cooldowns = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    public CooldownTracker Cooldowns { get; } = cooldowns ?? new(time);
    private readonly Dictionary<Guid, Gathering> _waiting = [];

    private sealed class Gathering(CommandDefinition command)
    {
        public CommandDefinition Command { get; } = Json.Clone(command);
        public Dictionary<string, (DateTimeOffset At, CommandParticipant Viewer)> People { get; } = [];
    }

    private string Person(CommandParticipant viewer) => links?.GroupOf(viewer.Platform, viewer.Id) is { } group
        ? "linked:" + group.Id : viewer.Platform.ToLowerInvariant() + ":" + viewer.Id;

    /// <summary>Pass the actual target action(s) so the review gate can refuse them before any charge.</summary>
    public CommandAdmission CheckAndCharge(CommandDefinition command, IReadOnlyDictionary<string, object?> chat,
        CommandMatch match, params IReadOnlyList<ActionDefinition> targets)
    {
        if (!command.Enabled || command.ExtraRules?.Routing is { } route && !CommandCandidate.OwnerMatches(route, chat))
            return new(new("This command isn't available to you."));
        if (targets.Any(a => !a.Enabled || readiness?.CanStart(a) == false))
            return new(new("This action isn't ready to run."));
        Action? notify = null;
        var result = Cooldowns.Locked(() => points is null ? Admit(null) : points.WithCommandCharges(Admit));
        notify?.Invoke();
        return result;

        CommandAdmission Admit(PointsService.CommandCharges? charges)
        {
            var viewer = new CommandParticipant(chat, match);
            var timers = new List<CommandTimer>();
            if (Check(command, viewer, timers, charges) is { } error) return new(error);
            var participants = new List<CommandParticipant>();
            var threshold = command.ExtraRules?.Requirements?.FirstOrDefault(r => r.Kind == RequirementKind.Viewers);
            if (threshold is { Amount: > 1 })
            {
                var now = _time.GetUtcNow();
                if (!_waiting.TryGetValue(command.Id, out var gathering) || !Json.Same(gathering.Command, command))
                    _waiting[command.Id] = gathering = new(command);
                var pending = gathering.People;
                var key = Person(viewer);
                foreach (var (person, entry) in pending.ToArray())
                    if (person == key || Person(entry.Viewer) != person ||
                        threshold.Seconds > 0 && now - entry.At > TimeSpan.FromSeconds(threshold.Seconds))
                        pending.Remove(person);
                if (pending.Count + 1 < threshold.Amount)
                {
                    pending[key] = (now, viewer);
                    return new();
                }
                // Nothing has been charged yet. Earlier viewers may since have spent their points elsewhere.
                foreach (var (person, entry) in pending)
                {
                    var previous = new CommandParticipant(entry.Viewer.Chat, entry.Viewer.Match);
                    if (Check(command, previous, timers, charges) is { } failed)
                    {
                        pending.Remove(person);
                        return new(failed with { Reason = "An earlier viewer no longer qualifies. Please try again." });
                    }
                    if (threshold.RunForEachViewer) participants.Add(previous);
                }
                _waiting.Remove(command.Id);
            }
            participants.Add(viewer);
            Action? refund = null;
            if (charges is not null) (notify, refund) = charges.Commit();
            var clear = Cooldowns.StartChecked(timers);
            return new(participants, () =>
            {
                clear();
                refund?.Invoke();
            });
        }
    }

    internal void Prune(IReadOnlyList<CommandDefinition> commands)
    {
        Cooldowns.Locked(() =>
        {
            Cooldowns.Prune();
            foreach (var (id, gathering) in _waiting.ToArray())
            {
                var seconds = gathering.Command.ExtraRules!.Requirements!.First(r => r.Kind == RequirementKind.Viewers).Seconds;
                if (seconds > 0)
                    foreach (var (key, entry) in gathering.People.ToArray())
                        if (_time.GetUtcNow() - entry.At > TimeSpan.FromSeconds(seconds)) gathering.People.Remove(key);
                if (gathering.People.Count == 0 || !commands.Any(c => c.Id == id && c.Enabled)) _waiting.Remove(id);
            }
            return true;
        });
    }
}
