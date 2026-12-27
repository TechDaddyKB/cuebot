using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Counters become global variables with the same name.</summary>
internal sealed class CounterImport : IProfileImportPart
{
    public int Order => 10;

    public void Plan(ProfileImportBuilder builder)
    {
        var free = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var reserved = builder.Source.Counters.Select(c => SetTextStep.NameOf(c.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shared = builder.Source.Commands.SelectMany(c => c.AllSteps())
            .Where(s => s.Kind == "SpecialIdentifierActionModel" && s.Fields.Flag("MakeGloballyUsable"))
            .Select(s => SetTextStep.NameOf(s.Fields.Text("SpecialIdentifierName"))).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        reserved.UnionWith(shared);
        foreach (var counter in builder.Source.Counters)
        {
            var item = builder.Item(counter.Id);
            var name = SetTextStep.NameOf(counter.Name);
            if (Problem() is { } problem)
            {
                item.Skip(problem);
                builder.Counters.TryAdd(counter.Name, new ImportedCounter(null, problem));
                continue;
            }
            // A source row can keep its key while changing the destination variable. Ownership is per variable.
            var stem = name;
            if (Taken(name))
            {
                name = Alternate(stem, Taken);
                item.Note($"Cuebot already has a variable called {stem}. It keeps its value.");
            }
            var role = Role(name);
            static string Role(string key) => "global/" + key.ToUpperInvariant();
            bool Taken(string key) => builder.Globals.Contains(key) && !builder.IsKnown(counter.Id, Role(key));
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
        if (shared.Length == 0) return;
        // Running an imported command creates its temporary variable. It must keep that name on the next import.
        var previous = builder.Source.Commands.Where(c => builder.IsKnown(c.Id, CommandImport.ActionRole))
            .Select(c => builder.IdOf(c.Id, CommandImport.ActionRole)).ToHashSet();
        var owned = builder.Profile.Actions.Where(a => a.Review?.FromProfile == true && previous.Contains(a.Id))
            .SelectMany(a => TransferReferences.Walk(a.SubActions))
            .Where(s => s.Type == "core.setGlobal" && s.Parameters.GetValueOrDefault("persisted") == StepTexts.No)
            .ToLookup(s => s.Parameters.GetValueOrDefault("storeIn") ?? "", s => s.Parameters.GetValueOrDefault("name"), StringComparer.OrdinalIgnoreCase);
        foreach (var name in shared)
        {
            bool Taken(string key) => builder.Globals.Contains(key) &&
                (builder.Globals.IsPersisted(key) || !owned[name].Contains(key, StringComparer.OrdinalIgnoreCase));
            builder.SharedVariables[name] = free.Contains(name) || Taken(name) ? Alternate(name, Taken) : name;
        }

        string Alternate(string stem, Func<string, bool> taken)
        {
            for (var i = 2; ; i++)
            {
                var name = stem + Commands.ChatArgs.Invariant(i);
                if (!taken(name) && reserved.Add(name)) return name;
            }
        }
    }
}
