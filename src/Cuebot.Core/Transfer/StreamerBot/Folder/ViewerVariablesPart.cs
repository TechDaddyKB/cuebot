using Cuebot.Core.Points;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// The variables of viewers ("user globals"). They are stored by account, with the name imported C# code asks for. Nobody earns
/// or triggers anything because of them.
/// </summary>
internal sealed class ViewerVariablesPart(SbViewers viewers, UserVariables variables, PointsService points) : IStreamerBotPart
{
    private const int Tries = 5;
    private static readonly string[] PointWords = ["point", "coin", "currency", "loyalty", "credit", "token"];

    public string Id => "viewer-variables";
    public int Order => 22;

    private sealed record Value(SbViewer Viewer, string Name, StoredVariable Stored);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var rows = source.Table(StreamerBotSource.GlobalsDb, "user_globals");
        if (rows.Count == 0) return null;
        var file = viewers.Read(source);
        int empty = 0, bad = 0;
        var all = new Dictionary<(SbViewer, string), Value>();
        foreach (var row in rows)
        {
            var name = row.Text("name").Trim();
            if (name.Length == 0 || file.Of(row.Text("platform"), row.Text("userId")) is not { } viewer || !SbValue.TryRead(row["value"], out var value))
            {
                bad++;
                continue;
            }
            if (value is null)
            {
                empty++;
                continue;
            }
            var written = SbTime.Of(row.Time("lastWrite")) is { } time && time < viewers.Now ? time : viewers.Now;
            var key = (viewer, name.ToUpperInvariant());
            if (all.TryGetValue(key, out var other))
            {
                bad++;
                if (other.Stored.LastWrite > written) continue;
            }
            all[key] = new Value(viewer, name, new StoredVariable(value, true, written));
        }
        var notes = new SbNotes();
        var values = Coming(all.Values, notes);
        notes.Say(empty, "1 viewer variable is empty and stays out.", "{0} viewer variables are empty and stay out.");
        notes.Say(bad, "1 viewer variable stays out: it has no usable name, value or account, or it is there twice.", "{0} viewer variables stay out: they have no usable name, value or account, or they are there twice.");
        AddPointsNotes(values, notes);
        var people = values.Select(v => v.Viewer).Distinct().Count();
        return new StreamerBotPartPlan
        {
            Title = "Viewer variables",
            Text = SbNotes.Text(values.Count, "1 saved variable of a viewer.", "{0} saved variables of " + SbNotes.Text(people, "1 viewer.", "{0} viewers.")),
            Clashes = Changes(values, replace: true).Clashes,
            Notes = notes,
            Write = write => Task.FromResult(Write([.. all.Values], write)),
        };
    }

    private List<Value> Coming(IReadOnlyCollection<Value> all, SbNotes notes)
    {
        var chosen = viewers.Choose(all.Select(v => v.Viewer), notes, ", with their variables");
        return [.. all.Where(v => chosen.Contains(v.Viewer))];
    }

    private StreamerBotPartDone Write(List<Value> all, StreamerBotWrite write)
    {
        var values = Coming(all, []);   // somebody may have been erased since the preview
        List<string> toDo = [];
        List<VariableExchange> done = [];
        var clashes = 0;
        var undoDates = () => { };
        var names = values.Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var undo = SbWriting.Carry(() =>
        {
            undoDates = viewers.Record(values.Select(v => v.Viewer).Distinct(), toDo);
            done = Exchange(names, () =>
            {
                (var changes, clashes) = Changes(values, write.Replace);
                return changes;
            });
        }, () =>
        {
            Exchange(names, () => [.. done.Zip(variables.Stored(done.Select(d => (d.Platform, d.UserId, d.Name))), (d, now) => d with { Before = now, After = d.Before })]);
            undoDates();
        });
        var lines = new SbNotes();
        lines.Say(done.Count, "1 viewer variable was saved.", "{0} viewer variables were saved.");
        if (!write.Replace) lines.Say(clashes, "1 viewer variable kept the value it had in Cuebot.", "{0} viewer variables kept the value they had in Cuebot.");
        return new StreamerBotPartDone(lines, undo, toDo);
    }

    /// <summary>Writes a change that fits what is there now, and saves it. It is made again when somebody's value changed meanwhile.</summary>
    private List<VariableExchange> Exchange(string[] names, Func<List<VariableExchange>> make)
    {
        // Points that are paid while this goes on would be lost, or make it start again and again.
        using var held = points.HoldEarning(names);
        for (var tries = 0; tries < Tries; tries++)
        {
            var change = make();
            if (!variables.Exchange(change)) continue;
            try
            {
                variables.FlushChecked();
            }
            catch (IOException)
            {
                variables.Exchange([.. change.Select(c => c with { Before = c.After, After = c.Before })]);
                throw;
            }
            return change;
        }
        throw new IOException("Viewer variables changed all the time. Try again when the chat is quiet.");
    }

    private (List<VariableExchange> Changes, int Clashes) Changes(List<Value> values, bool replace)
    {
        var changes = new List<VariableExchange>();
        var clashes = 0;
        foreach (var (value, now) in values.Zip(variables.Stored(values.Select(v => (v.Viewer.Platform, v.Viewer.Id, v.Name)))))
        {
            var differs = now is not null && !SbValue.Same(now.Value, value.Stored.Value);
            if (differs) clashes++;
            if (now is null || (differs ? replace : !now.Persisted))
                changes.Add(new(value.Viewer.Platform, value.Viewer.Id, value.Viewer.Name.Length > 0 ? value.Viewer.Name : value.Viewer.Id, value.Name, now, value.Stored));
        }
        return (changes, clashes);
    }

    /// <summary>Streamer.bot has no points of its own, so loyalty points there are a variable. Cuebot's points can use that variable.</summary>
    private void AddPointsNotes(List<Value> values, SbNotes notes)
    {
        var currencies = points.Currencies.Select(c => c.VariableName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in values.GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()))
        {
            if (currencies.Contains(name.Key))
                notes.Add($"Cuebot keeps its points in the variable \"{name.Key}\" too, so these values are the viewers' points in Cuebot.");
            // The box for the variable on the Points page takes no spaces.
            else if (name.Skip(1).Any() && !name.Key.Any(char.IsWhiteSpace) && PointWords.Any(w => name.Key.Contains(w, StringComparison.OrdinalIgnoreCase))
                && name.All(v => v.Stored.Value is long or decimal or double))
                notes.Add($"The variable \"{name.Key}\" looks like loyalty points. To use it as Cuebot points, open Points and type {name.Key} in the box \"Variable\".");
        }
    }
}
