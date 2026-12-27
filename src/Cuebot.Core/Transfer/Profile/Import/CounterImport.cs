using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Counters become global variables with the same name.</summary>
internal sealed class CounterImport : IProfileImportPart
{
    public int Order => 10;

    public void Plan(ProfileImportBuilder builder)
    {
        var free = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var counter in builder.Source.Counters)
        {
            var item = builder.Item(counter.Id);
            var name = string.Concat(counter.Name.Where(c => !char.IsWhiteSpace(c) && c is not ('~' or '%' or '$')));
            if (Problem() is { } problem)
            {
                item.Skip(problem);
                builder.Counters.TryAdd(counter.Name, new ImportedCounter(null, problem));
                continue;
            }
            // A source row can keep its key while changing the destination variable. Ownership is per variable.
            var role = "global/" + name.ToUpperInvariant();
            if (!builder.IsKnown(counter.Id, role) && builder.Globals.Contains(name))
            {
                var clash = $"Cuebot already has a variable called \"{name}\". It was not touched.";
                item.Clash(clash);
                builder.Counters.TryAdd(counter.Name, new ImportedCounter(null, clash));
                continue;
            }
            builder.Counters[counter.Name] = new ImportedCounter(name, null);
            if (name != counter.Name) item.Note($"In Cuebot it is called \"{name}\".");
            if (counter.ResetOnStart) item.Note("The other bot set it back to 0 at every start. Cuebot keeps the number, so it starts at 0 once.");
            if (counter.SaveToFile) item.Note("The other bot wrote it to a text file. Cuebot does not do that yet.");
            item.Put(GlobalStore.Id, role, new ImportedGlobal(counter.ResetOnStart ? 0L : (long)counter.Amount!.Value, true), key: name);

            string? Problem()
            {
                if (!VariableNames.IsValid(name)) return "It has no name Cuebot could use.";
                if (!free.Add(name)) return "Another counter has the same name in Cuebot.";
                if (counter.Amount is not { } amount || !double.IsFinite(amount)) return "Its number could not be read.";
                if (amount != Math.Truncate(amount)) return "It has decimals. Such counters come with a later part of the move.";
                return Math.Abs(amount) > 1e15 ? "Its number is too large." : null;
            }
        }
    }
}
