using Cuebot.Core.Actions;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Core.Commands;

/// <summary>Optional review gate. No registered gate means no review restriction.</summary>
public interface ICommandActionReadiness
{
    bool CanStart(ActionDefinition action);
}

/// <summary>An action that waits for the streamer's approval costs nobody anything (<see cref="ActionReadiness"/>).</summary>
internal sealed class ReviewedActions(ProfileService profile) : ICommandActionReadiness
{
    public bool CanStart(ActionDefinition action) => ActionReadiness.Of(profile.Snapshot, action) is null;
}

/// <summary>Null means the named rank or system isn't available.</summary>
public interface ICommandRanks
{
    bool? Meets(string platform, string userId, string currency, string rank, RankComparison comparison);

    /// <summary>The viewer's rank as variables for the command's action and replies (%rankName%, %nextRankName%...).</summary>
    IReadOnlyDictionary<string, object?>? Variables(string platform, string userId, string currency) => null;
}

public sealed record CommandParticipant(IReadOnlyDictionary<string, object?> Chat, CommandMatch Match)
{
    public Dictionary<string, object?> Inputs { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>From the first rank rule. A typed word with the same name wins.</summary>
    internal IReadOnlyDictionary<string, object?>? Rank { get; set; }
    internal Action? KeepQueuePrice { get; set; }
    internal string Platform => Chat.GetString("platform");
    internal string Id => Chat.GetString("userId");
    internal string User => Chat.GetString("userName") is { Length: > 0 } name ? name : Chat.GetString("user");
}

public sealed record CommandFailure(string Reason, int Index = -1, TimeSpan Remaining = default)
{
    /// <summary>What the reply to this failure can use besides the command's own variables.</summary>
    internal IReadOnlyDictionary<string, object?>? Variables { get; init; }
}

/// <summary>
/// What was charged, with one receipt per run. Refund a run that never started, or on an explicit later refund.
/// Refunding twice does nothing.
/// </summary>
public sealed class CommandAdmission
{
    private readonly Dictionary<CommandParticipant, Action> _receipts = new(ReferenceEqualityComparer.Instance);
    private readonly Action? _clearShared;
    public IReadOnlyList<CommandParticipant> Runs { get; } = [];
    public CommandFailure? Failure { get; }
    public bool Allowed => Runs.Count > 0;

    /// <summary>Nothing is wrong or charged: this many more viewers have to join first.</summary>
    public int Needed { get; }
    public bool Waiting => Needed > 0;

    internal CommandAdmission(CommandFailure? failure, int needed = 0) => (Failure, Needed) = (failure, needed);

    internal CommandAdmission(IReadOnlyList<(CommandParticipant Run, Action Refund)> receipts, Action clearShared)
    {
        Runs = receipts.Select(r => r.Run).ToArray();
        foreach (var (run, refund) in receipts) _receipts[run] = refund;
        _clearShared = clearShared;
    }

    public void Refund()
    {
        foreach (var run in Runs) Refund(run);
    }

    /// <summary>Gives back what this run cost. Waits that others share end only when every run is refunded.</summary>
    public void Refund(CommandParticipant run)
    {
        Action? refund;
        bool last;
        lock (_receipts)
        {
            if (!_receipts.Remove(run, out refund)) return;
            last = _receipts.Count == 0;
        }
        if (last) _clearShared!();
        refund();
    }
}

/// <summary>One shared admission service for chat and calls from another action. No background timers or saved expiries.</summary>
public sealed partial class CommandRequirements(PointsService? points = null, TimeProvider? time = null,
    GroupStore? groups = null, UserRegistry? users = null, AccountLinks? links = null, ViewerStatusCache? status = null,
    ICommandRanks? ranks = null, ICommandActionReadiness? readiness = null, CooldownTracker? cooldowns = null,
    WatchTimeService? watch = null, ProfileService? profile = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    public CooldownTracker Cooldowns { get; } = cooldowns ?? new(time);
    private readonly Dictionary<Guid, Gathering> _waiting = [];

    private sealed class Gathering(CommandDefinition command)
    {
        public CommandDefinition Command { get; } = Json.Clone(command);
        public Dictionary<string, (DateTimeOffset At, CommandParticipant Viewer)> People { get; } = [];
    }

    private string Person(CommandParticipant viewer) => Person(viewer.Platform, viewer.Id);

    internal string Person(string platform, string id) => links?.GroupOf(platform, id) is { } group
        ? "linked:" + group.Id : platform.ToLowerInvariant() + ":" + id;

    /// <summary>Pass the actual target action(s) so the review gate can refuse them before any charge.</summary>
    public CommandAdmission CheckAndCharge(CommandDefinition command, IReadOnlyDictionary<string, object?> chat,
        CommandMatch match, params IReadOnlyList<ActionDefinition> targets)
    {
        if (!command.Enabled || command.ExtraRules?.Routing is { } route && !CommandCandidate.OwnerMatches(route, chat))
            return new(new("This command isn't available to you."));
        if (targets.Any(a => !a.Enabled || readiness?.CanStart(a) == false))
            return new(new("This action isn't ready to run."));
        var queue = command.ExtraRules?.Requirements?.Any(r => r?.Kind == RequirementKind.Cost) == true
            && ViewerQueues.JoinQueueStep.CanRun(targets, profile?.Snapshot);
        var notify = new List<Action>();
        var result = Cooldowns.Locked(() => points is null ? Admit() : points.WithCommandCharges(Admit));
        foreach (var publish in notify) publish();
        return result;

        CommandAdmission Admit()
        {
            var viewer = new Bill(new(chat, match), points);
            if (Check(command, viewer) is { } error) return new(error);
            var bills = new List<Bill>();
            var each = true;
            var threshold = command.ExtraRules?.Requirements?.FirstOrDefault(r => r.Kind == RequirementKind.Viewers);
            if (threshold is { Amount: > 1 })
            {
                var now = _time.GetUtcNow();
                if (!_waiting.TryGetValue(command.Id, out var gathering) || !Json.Same(gathering.Command, command))
                    _waiting[command.Id] = gathering = new(command);
                var pending = gathering.People;
                var key = Person(viewer.Viewer);
                foreach (var (person, entry) in pending.ToArray())
                    if (person == key || Person(entry.Viewer) != person ||
                        threshold.Seconds > 0 && now - entry.At > TimeSpan.FromSeconds(threshold.Seconds))
                        pending.Remove(person);
                // Nothing has been charged yet. Earlier viewers may since have spent their points elsewhere: they lose their place.
                if (pending.Count + 1 >= threshold.Amount)
                {
                    foreach (var (person, entry) in pending.ToArray())
                    {
                        var previous = new Bill(new(entry.Viewer.Chat, entry.Viewer.Match), points);
                        if (Check(command, previous, joined: true) is null) bills.Add(previous);
                        else pending.Remove(person);
                    }
                }
                if (pending.Count + 1 < threshold.Amount)
                {
                    pending[key] = (now, viewer.Viewer);
                    return new(null, (int)Math.Min(int.MaxValue, threshold.Amount - pending.Count));
                }
                _waiting.Remove(command.Id);
                each = threshold.RunForEachViewer;
            }
            bills.Add(viewer);
            var shared = Cooldowns.StartChecked(bills.SelectMany(b => b.Timers).Where(t => t.Person is null));
            var receipts = bills.Select(b => (b.Viewer, Refund: Pay(b))).ToArray();
            if (!each)
                foreach (var other in bills.Where(b => b != viewer)) viewer.Viewer.KeepQueuePrice += other.Viewer.KeepQueuePrice;
            return new(each ? receipts : [(viewer.Viewer, () => { foreach (var r in receipts) r.Refund(); })], shared);
        }

        Action Pay(Bill bill)
        {
            var clear = Cooldowns.StartChecked(bill.Timers.Where(t => t.Person is not null));
            if (bill.Charges?.Commit(queue) is not { } paid) return clear;
            bill.Viewer.KeepQueuePrice = paid.Keep;
            notify.Add(paid.Notify);
            return () =>
            {
                clear();
                paid.Refund();
            };
        }
    }

    /// <summary>What one viewer has to pay and wait for, worked out before anything is taken.</summary>
    private sealed class Bill(CommandParticipant viewer, PointsService? points)
    {
        public CommandParticipant Viewer { get; } = viewer;
        public List<CommandTimer> Timers { get; } = [];
        public PointsService.CommandCharges? Charges { get; } = points is null ? null : new(points);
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
