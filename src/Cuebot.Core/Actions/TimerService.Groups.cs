using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Actions;

public sealed partial class TimerService
{
    internal const string GroupScopeArgument = "__timerGroupScope";
    internal sealed record GroupScope(string[] Platforms, Guid[] Path);

    private readonly Func<ActionEngine>? _groupEngine;
    private readonly Func<ChatHub>? _groupChat;
    private readonly CancellationToken _stop;
    private readonly object _groupGate = new();
    private readonly Dictionary<Guid, GroupRuntime> _groups = [];
    private readonly JsonFile<GroupProgressFile>? _groupProgress;

    public TimerGroupDefinition? FindGroup(string idOrName) =>
        TimerGroupDefinition.Find(_profile.Snapshot.TimerGroups, idOrName.Trim());

    public Task<bool> SetGroupEnabledAsync(string idOrName, Func<bool, bool> state) =>
        _profile.EditAsync(profile =>
        {
            if (TimerGroupDefinition.Find(profile.TimerGroups ?? [], idOrName.Trim()) is not { } group) return false;
            group.Enabled = state(group.Enabled);
            return true;
        });

    /// <summary>Starts one turn if the group is ready. Skips the clock wait, but leaves the other gates in force.</summary>
    public bool TryRunNextGroup(string idOrName) => TryRunNextGroup(idOrName, []);

    internal bool TryRunNextGroup(string idOrName, IReadOnlyList<Guid> path)
    {
        GroupTurn? turn;
        lock (_groupGate)
        {
            var profile = _profile.Snapshot;
            var group = TimerGroupDefinition.Find(profile.TimerGroups, idOrName.Trim());
            if (_stop.IsCancellationRequested || group is null || path.Contains(group.Id)) return false;
            turn = TakeGroupTurn(profile, group, _time.GetTimestamp(), path, scheduled: false);
        }
        if (turn is null) return false;
        _ = DispatchGroupTurn(turn);
        return true;
    }

    internal Task TickGroupsAsync()
    {
        var turns = new List<GroupTurn>();
        lock (_groupGate)
        {
            if (_stop.IsCancellationRequested) return Task.CompletedTask;
            var profile = _profile.Snapshot;
            if (profile.TimerGroups.Count == 0 && _groups.Count == 0 && (_groupProgress?.Value.Groups.Count ?? 0) == 0)
                return Task.CompletedTask;
            var ids = profile.TimerGroups.Select(g => g.Id).ToHashSet();
            var stale = _groups.Keys.Where(id => !ids.Contains(id) && !_groups[id].Running).ToArray();
            foreach (var id in stale) _groups.Remove(id);
            if (_groupProgress is { } file)
            {
                var removed = file.Value.Groups.Keys.Where(id => !ids.Contains(id)).ToArray();
                foreach (var id in removed) file.Value.Groups.Remove(id);
                if (removed.Length != 0) file.ScheduleSave();
            }

            var now = _time.GetTimestamp();
            foreach (var group in profile.TimerGroups)
                if (TakeGroupTurn(profile, group, now, [], scheduled: true) is { } turn) turns.Add(turn);
        }
        return turns.Count == 0 ? Task.CompletedTask : Task.WhenAll(turns.Select(DispatchGroupTurn));
    }

    private GroupTurn? TakeGroupTurn(ProfileSnapshot profile, TimerGroupDefinition group, long now,
        IReadOnlyList<Guid> path, bool scheduled)
    {
        var runtime = GroupRuntimeFor(group.Id);
        var interval = Math.Max(1, group.IntervalSeconds);
        if (profile.TimerGroupsPaused || !group.Enabled)
        {
            runtime.ArmedAt = null;
            return null;
        }
        if (runtime.Running) return null;

        if (runtime.ArmedAt is null || runtime.Interval != interval)
        {
            runtime.Interval = interval;
            runtime.ArmedAt = now;
        }
        if (scheduled && _time.GetElapsedTime(runtime.ArmedAt.Value, now) < TimeSpan.FromSeconds(interval)) return null;
        // Short of chat, a due group stays due until the lines arrive. Offline or empty, it waits one more interval.
        var live = _live.Allows(group.OnlyWhileLive, group.Platforms);
        if (live && runtime.Lines < group.MinChatLines) return null;
        if (scheduled) runtime.ArmedAt = now;
        if (!live) return null;

        var available = group.Members
            .Where(m => m.Enabled && (m.ActionId is { } id
                ? profile.FindAction(id)?.Enabled == true
                : !string.IsNullOrWhiteSpace(m.Message)))
            .ToList();
        if (available.Count == 0) return null;

        var member = PickMember(group, runtime.Progress, available);
        if (_groupProgress is { } file)
        {
            file.Value.Groups[group.Id] = runtime.Progress;
            file.ScheduleSave();
        }
        var lines = runtime.Lines;
        runtime.Lines = 0;
        runtime.Running = true;
        return new GroupTurn(group, member, runtime, lines, [.. path, group.Id]);
    }

    private TimerGroupMember PickMember(TimerGroupDefinition group, GroupProgress progress, List<TimerGroupMember> available)
    {
        if (progress.Shuffle != group.Shuffle)
        {
            progress.Shuffle = group.Shuffle;
            progress.Played.Clear();
        }

        TimerGroupMember member;
        if (group.Shuffle)
        {
            progress.Played.IntersectWith(group.Members.Select(m => m.Id));
            var unplayed = available.Where(m => !progress.Played.Contains(m.Id)).ToList();
            if (unplayed.Count == 0)
            {
                progress.Played.Clear();
                unplayed = available;
            }
            // A new round does not start with the item that ran last.
            if (progress.Played.Count == 0 && unplayed.Count > 1) unplayed = unplayed.Where(m => m.Id != progress.Last).ToList();
            lock (_gate) member = unplayed[_random.Next(unplayed.Count)];
            progress.Played.Add(member.Id);
        }
        else
        {
            var lastIndex = group.Members.FindIndex(m => m.Id == progress.Last);
            var order = lastIndex >= 0
                ? group.Members.Skip(lastIndex + 1).Concat(group.Members.Take(lastIndex + 1)).Select(m => m.Id)
                : progress.Following;
            var byId = available.ToLookup(m => m.Id);
            member = order.SelectMany(id => byId[id]).FirstOrDefault() ?? available[0];
        }
        progress.Last = member.Id;
        var index = group.Members.IndexOf(member);
        progress.Following = group.Members.Skip(index + 1).Concat(group.Members.Take(index)).Select(m => m.Id).ToList();
        return member;
    }

    // Run outside both locks and outside the scheduler, so one queued or slow action cannot delay other timers.
    private Task DispatchGroupTurn(GroupTurn turn) => Task.Run(async () =>
    {
        var ran = false;
        try
        {
            _stop.ThrowIfCancellationRequested();
            var profile = _profile.Snapshot;
            var group = profile.TimerGroups.FirstOrDefault(g => g.Id == turn.Group.Id);
            if (profile.TimerGroupsPaused || group is not { Enabled: true }
                || !group.Members.Any(m => m.Id == turn.Member.Id && m.Enabled)) return;
            var platforms = (turn.Member.Platforms is { Count: > 0 } own ? own : turn.Group.Platforms)?.ToArray() ?? [];
            if (turn.Member.ActionId is { } id)
            {
                // Recheck after dispatch in case an action was disabled or removed between selection and execution.
                if (profile.FindAction(id) is not { Enabled: true } action || _groupEngine is null) return;
                ran = await _groupEngine().RunAsync(action, new Dictionary<string, object?>
                {
                    ["timerGroupName"] = turn.Group.Name,
                    ["timerGroupId"] = turn.Group.Id.ToString(),
                    ["chatLines"] = turn.Lines,
                    ["platform"] = platforms.Length == 1 ? platforms[0] : ChatHub.AllPlatforms,
                    [GroupScopeArgument] = new GroupScope(platforms, turn.Path),
                }, _stop, source: "Timer group").ConfigureAwait(false);
            }
            else if (_groupChat is not null)
            {
                await _groupChat().SendToPlatformsAsync(platforms, turn.Member.Message!, _stop).ConfigureAwait(false);
                ran = true;
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) { _log?.Error("Timers", $"Timer group '{turn.Group.Name}' could not run its turn", ex); }
        finally
        {
            lock (_groupGate)
            {
                turn.Runtime.Running = false;
                turn.Runtime.ArmedAt = _time.GetTimestamp();
                if (!ran)
                    turn.Runtime.Lines = (int)Math.Min(int.MaxValue, (long)turn.Runtime.Lines + turn.Lines);
            }
        }
    });

    private void CountGroupChat(BotEvent e)
    {
        // Cuebot's own posts come back as chat. Counting them would let a group answer itself in an empty chat.
        if (e.Args.GetBool("isInternal") || e.Args.GetBool("isBotAccount")) return;
        lock (_groupGate)
            foreach (var group in _profile.Snapshot.TimerGroups)
            {
                var runtime = GroupRuntimeFor(group.Id);
                if (runtime.Lines < int.MaxValue) runtime.Lines++;
            }
    }

    private GroupRuntime GroupRuntimeFor(Guid id)
    {
        if (_groups.TryGetValue(id, out var runtime)) return runtime;
        var progress = _groupProgress?.Value.Groups.GetValueOrDefault(id) ?? new GroupProgress();
        return _groups[id] = new GroupRuntime(progress);
    }

    private sealed record GroupTurn(TimerGroupDefinition Group, TimerGroupMember Member, GroupRuntime Runtime, int Lines,
        Guid[] Path);

    private sealed class GroupRuntime(GroupProgress progress)
    {
        public GroupProgress Progress { get; } = progress;
        public long? ArmedAt;
        public int Interval;
        public int Lines;
        public bool Running;
    }

    private sealed class GroupProgressFile
    {
        public Dictionary<Guid, GroupProgress> Groups { get; set; } = [];
    }

    private sealed class GroupProgress
    {
        public bool Shuffle { get; set; }
        public Guid? Last { get; set; }
        public List<Guid> Following { get; set; } = [];
        public HashSet<Guid> Played { get; set; } = [];
    }
}
