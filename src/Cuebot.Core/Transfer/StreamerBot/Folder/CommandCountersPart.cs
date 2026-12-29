using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// How often commands were used, in all and per viewer. Streamer.bot keeps its command counters in commands.db (its 0.2.4
/// changelog), and that has one record for each use. A counter without "persist" starts at 0 whenever Streamer.bot starts, so
/// what the records of such a command add up to is not its counter.
/// </summary>
internal sealed class CommandCountersPart(SbViewers viewers, CommandStore commands) : IStreamerBotPart
{
    public string Id => "command-counters";
    public int Order => 30;

    /// <param name="Total">Null when Streamer.bot does not keep this counter.</param>
    /// <param name="Users">The same per viewer.</param>
    private sealed record Uses(Guid Command, string Name, long? Total, Dictionary<SbViewer, long>? Users);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var rows = source.Table(StreamerBotSource.CommandsDb, "commandUsage");
        if (rows.Count == 0) return null;
        var file = viewers.Read(source);
        var used = rows.ToLookup(r => Guid.TryParse(r.Text("commandId"), out var id) ? id : Guid.Empty);
        var known = new HashSet<Guid>();
        var all = new List<Uses>();
        var restart = 0;
        foreach (var command in SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Commands), "commands")))
        {
            if (!Guid.TryParse(SbJson.Str(command, "id"), out var id) || id == Guid.Empty || !known.Add(id) || !used.Contains(id)) continue;
            var total = SbJson.Bool(command, "persistCounter") == true;
            var perUser = SbJson.Bool(command, "persistUserCounter") == true;
            if (!total && !perUser)
            {
                restart++;
                continue;
            }
            Dictionary<SbViewer, long>? users = null;
            if (perUser)
                users = used[id].Select(r => file.Of(r.Text("platform"), r.Text("userId"))).OfType<SbViewer>().CountBy(v => v).ToDictionary(c => c.Key, c => (long)c.Value);
            all.Add(new(id, SbJson.Str(command, "name") ?? "", total ? used[id].LongCount() : null, users));
        }
        var notes = new SbNotes();
        viewers.Choose(all.SelectMany(a => a.Users?.Keys.AsEnumerable() ?? []), notes, ", with their own counters");
        notes.Say(restart, "1 command does not keep its counter in Streamer.bot: it starts at 0 with every start. So it starts at 0 in Cuebot too.",
            "{0} commands do not keep their counters in Streamer.bot: they start at 0 with every start. So they start at 0 in Cuebot too.");
        notes.Say(used.Where(u => !known.Contains(u.Key)).Sum(u => u.Count()), "1 use of a command that is gone in Streamer.bot stays out.", "{0} uses of commands that are gone in Streamer.bot stay out.");
        notes.Say(source.Tables(StreamerBotSource.CommandsDb).Count(t => t != "commandUsage"), "commands.db has 1 more table that Cuebot does not know. It stays out.", "commands.db has {0} more tables that Cuebot does not know. They stay out.");
        var counters = Comes(all).ToDictionary(c => c.Uses, c => c.Counts);
        return new StreamerBotPartPlan
        {
            Title = "Command counters",
            Text = all.Count == 0 ? "No counters to bring over." : SbNotes.Text(all.Count, "The counters of 1 command", "The counters of {0} commands") + ": how often it was used, in all and per viewer, where Streamer.bot keeps that.",
            Clashes = all.Count(a => Existing(a) is { } id && Differs(id, counters[a])),
            Notes = notes,
            Write = write => Task.FromResult(Write(all, write)),
        };
    }

    /// <summary>The import has not decided yet which command it becomes, but a second import finds it by its id or name.</summary>
    private Guid? Existing(Uses uses) => (commands.Snapshot.FirstOrDefault(c => c.Id == uses.Command)
        ?? commands.Snapshot.FirstOrDefault(c => c.Name.Equals(uses.Name, StringComparison.OrdinalIgnoreCase)))?.Id;

    private IEnumerable<(Uses Uses, CommandCounts Counts)> Comes(List<Uses> all)
    {
        var chosen = viewers.Choose(all.SelectMany(a => a.Users?.Keys.AsEnumerable() ?? []), []);
        foreach (var uses in all)
            yield return (uses, new(uses.Total, (uses.Users ?? []).Where(u => chosen.Contains(u.Key)).ToDictionary(u => CommandStore.UserKey(u.Key.Platform, u.Key.Id, ""), u => u.Value)));
    }

    private bool Differs(Guid id, CommandCounts counts) => commands.GetCounter(id) is var now and not 0 && counts.Total is { } total && now != total
        || counts.Users.Any(u => commands.GetUserCounter(id, u.Key) is var uses and not 0 && uses != u.Value);

    private StreamerBotPartDone Write(List<Uses> all, StreamerBotWrite write)
    {
        var counts = new Dictionary<Guid, CommandCounts>();
        int kept = 0, notKept = 0, missing = 0;
        foreach (var (uses, comes) in Comes(all))
        {
            if (!write.Ids.TryGetValue(uses.Command, out var id) || commands.Get(id) is not { } command)
            {
                missing++;
                continue;
            }
            // Two commands of Streamer.bot can be one in Cuebot; the first one counts.
            if (counts.ContainsKey(id)) continue;
            // What Cuebot's command does not keep would be gone after a restart.
            var count = new CommandCounts(command.PersistCounter ? comes.Total : null, command.PersistUserCounter ? comes.Users : new Dictionary<string, long>());
            if (count.Total is null && count.Users.Count == 0)
            {
                notKept++;
                continue;
            }
            if (!write.Replace)
            {
                if (Differs(id, count)) kept++;
                // A counter only goes up, so the higher number is the one that knows more.
                count = new(count.Total is { } total ? Math.Max(total, commands.GetCounter(id)) : null, count.Users.ToDictionary(u => u.Key, u => Math.Max(u.Value, commands.GetUserCounter(id, u.Key))));
            }
            counts[id] = count;
        }
        IReadOnlyDictionary<Guid, CommandCounts> before = new Dictionary<Guid, CommandCounts>();
        var undo = SbWriting.Carry(() =>
        {
            before = commands.PutCounters(counts);
            SbWriting.Check(commands.TrySave());
        }, () =>
        {
            commands.PutCounters(before);
            SbWriting.Check(commands.TrySave());
        });
        var lines = new SbNotes();
        lines.Say(counts.Count, "The counters of 1 command came over.", "The counters of {0} commands came over.");
        lines.Say(kept, "1 command had other counters in Cuebot. The higher numbers stay.", "{0} commands had other counters in Cuebot. The higher numbers stay.");
        lines.Say(notKept, "1 command does not keep its counters in Cuebot, so they stay out.", "{0} commands do not keep their counters in Cuebot, so they stay out.");
        lines.Say(missing, "The counters of 1 command stay out, because the command did not come over.", "The counters of {0} commands stay out, because the commands did not come over.");
        return new StreamerBotPartDone(lines, undo);
    }
}
