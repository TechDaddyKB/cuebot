using Cuebot.Core.Actions;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>The saved global variables. The ones that were not saved are gone when Streamer.bot closes, and not in the folder.</summary>
internal sealed class GlobalVariablesPart(GlobalVariables globals) : IStreamerBotPart
{
    public string Id => "globals";
    public int Order => 10;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var rows = source.Table(StreamerBotSource.GlobalsDb, "globals");
        if (rows.Count == 0) return null;
        int empty = 0, bad = 0;
        var values = new Dictionary<string, StoredVariable>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var name = row.Text("_id").Trim();
            if (name.Length == 0 || !SbValue.TryRead(row["value"], out var value))
            {
                bad++;
                continue;
            }
            if (value is null)
            {
                empty++;
                continue;
            }
            var written = SbTime.Of(row.Time("lastWrite")) ?? globals.Text.Clock.GetUtcNow();
            if (values.TryGetValue(name, out var other))
            {
                bad++;   // Cuebot does not tell "Deaths" from "deaths": the newest one counts
                if (other.LastWrite > written) continue;
            }
            values[name] = new StoredVariable(value, true, written);
        }
        var notes = new SbNotes();
        notes.Say(empty, "1 global variable is empty and stays out.", "{0} global variables are empty and stay out.");
        notes.Say(bad, "1 global variable stays out: Cuebot cannot save its name or value, or it is there twice.", "{0} global variables stay out: Cuebot cannot save their name or value, or they are there twice.");
        notes.Say(source.Tables(StreamerBotSource.GlobalsDb).Count(t => t is not ("globals" or "user_globals")), "globals.db has 1 more table that Cuebot does not know. It stays out.", "globals.db has {0} more tables that Cuebot does not know. They stay out.");
        return new StreamerBotPartPlan
        {
            Title = "Global variables",
            Text = SbNotes.Text(values.Count, "1 saved global variable.", "{0} saved global variables."),
            Clashes = Changes(values, replace: true).Clashes,
            Notes = notes,
            Write = write =>
            {
                var (changes, clashes) = Changes(values, write.Replace);
                var before = changes.Select(c => c.Name).Zip(globals.Stored(changes.Select(c => c.Name))).ToList();
                var undo = SbWriting.Carry(() => Put(changes), () => Put(before));
                var lines = new SbNotes();
                lines.Say(changes.Count, "1 global variable was saved.", "{0} global variables were saved.");
                if (!write.Replace) lines.Say(clashes, "1 global variable kept the value it had in Cuebot.", "{0} global variables kept the value they had in Cuebot.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo));
            },
        };
    }

    private (List<(string Name, StoredVariable? Value)> Changes, int Clashes) Changes(Dictionary<string, StoredVariable> values, bool replace)
    {
        var changes = new List<(string, StoredVariable?)>();
        var clashes = 0;
        foreach (var ((name, value), now) in values.Zip(globals.Stored(values.Keys)))
        {
            var differs = now is not null && !SbValue.Same(now.Value, value.Value);
            if (differs) clashes++;
            // The same value, but gone after a restart: now it stays.
            if (now is null || (differs ? replace : !now.Persisted)) changes.Add((name, value));
        }
        return (changes, clashes);
    }

    private void Put(IReadOnlyList<(string, StoredVariable?)> values)
    {
        globals.Put(values);
        SbWriting.Check(globals.TrySave());
    }
}
