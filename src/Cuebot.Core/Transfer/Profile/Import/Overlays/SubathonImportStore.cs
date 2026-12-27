using Cuebot.Core.Subathon;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>A subathon timer or a goal as import data: one of the two, without how far it is.</summary>
/// <param name="InUse">The timer was started or there is history to keep. Undo leaves it alone.</param>
internal sealed record ImportedSubathon(SubathonTimer? Timer, GoalLadder? Goal, bool InUse = false);

/// <summary>Subathon timers and goals, by id. An import only writes their settings: the time left and the points stay as they are.</summary>
/// <param name="service">Asked for when an import needs it: the stores are made at the start, and must not wake other services.</param>
internal sealed class SubathonImportStore(Func<SubathonService> service) : IImportStore
{
    public const string Id = "subathon";
    public string Kind => Id;
    public string Title => "timers and goals";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var history = service().HistoryOwners();
        foreach (var timer in service().Timers().Where(t => keys.Contains(t.Id))) found[timer.Id] = ImportJson.Write(Settings(new(timer, null, timer.State != TimerState.Stopped || history.Contains(timer.Id))));
        foreach (var goal in service().Goals().Where(g => keys.Contains(g.Id))) found[goal.Id] = ImportJson.Write(Settings(new(null, goal, history.Contains(goal.Id))));
        return found;
    }

    public string Print(string json) => ImportJson.Hash(ImportJson.Write(Settings(ImportJson.Read<ImportedSubathon>(json))));

    public string Name(string key, string json) => ImportJson.Read<ImportedSubathon>(json) is var item ? item.Timer?.Name ?? item.Goal?.Name ?? "" : "";

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var items = writes.Where(w => w.After is not null).Select(w => ImportJson.Read<ImportedSubathon>(w.After!)).ToList();
        ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
        service().Import((timers, goals) =>
        {
            foreach (var item in items)
            {
                if (item.Timer is { } timer) Put(timers, timer, t => t.Id == timer.Id, now => Keep(timer, now));
                if (item.Goal is { } goal) Put(goals, goal, g => g.Id == goal.Id, now => (goal.Points, goal.ReachedThrough, goal.Run) = (now.Points, now.ReachedThrough, now.Run));
            }
        });
        foreach (var write in writes.Where(w => w.After is null))
            if (!service().RemoveTimer(write.Key)) service().RemoveGoal(write.Key);
        return Task.CompletedTask;
    }

    public Exception? TrySave() => service().TrySave();

    private static void Put<T>(List<T> list, T item, Predicate<T> same, Action<T> keep)
    {
        var at = list.FindIndex(same);
        if (at < 0)
        {
            list.Add(item);
            return;
        }
        keep(list[at]);
        list[at] = item;
    }

    private static void Keep(SubathonTimer timer, SubathonTimer now)
    {
        (timer.State, timer.EndsAt, timer.SavedAt, timer.ElapsedSeconds, timer.AddedSeconds, timer.Run) = (now.State, now.EndsAt, now.SavedAt, now.ElapsedSeconds, now.AddedSeconds, now.Run);
        if (now.State != TimerState.Stopped) timer.RemainingSeconds = now.RemainingSeconds;
    }

    private static ImportedSubathon Settings(ImportedSubathon item)
    {
        if (item.Timer is { } t) (t.State, t.EndsAt, t.SavedAt, t.ElapsedSeconds, t.AddedSeconds, t.Run, t.RemainingSeconds) = (TimerState.Stopped, null, null, 0, 0, 1, t.InitialSeconds);
        if (item.Goal is { } g) (g.Points, g.ReachedThrough, g.Run) = (0, null, 1);
        return item;
    }
}
