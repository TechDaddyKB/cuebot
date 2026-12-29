using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Counters become global variables with the same name.</summary>
internal sealed class CounterImport : IProfileImportPart
{
    public int Order => 10;

    /// <summary>A folder of its own where streaming programs can read, outside Cuebot's data. Empty when there is none.</summary>
    internal static string DefaultFolder()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        if (documents.Length == 0) documents = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return documents.Length == 0 ? "" : Path.Combine(documents, "Cuebot counters");
    }

    internal static string? NumberProblem(double? amount, out object? number)
    {
        number = amount is { } saved ? CounterValues.FromNumber(saved) : null;
        if (amount is { } value && Math.Abs(value) > 1e15) return "Its number is too large.";
        return number is null ? "Its number could not be read." : null;
    }

    public void Plan(ProfileImportBuilder builder)
    {
        var free = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var reserved = builder.Source.Counters.Select(c => SetTextStep.NameOf(c.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shared = builder.Source.Commands.SelectMany(c => c.AllSteps())
            .Where(s => s.Kind == "SpecialIdentifierActionModel" && s.Fields.Flag("MakeGloballyUsable"))
            .Select(s => SetTextStep.NameOf(s.Fields.Text("SpecialIdentifierName"))).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        reserved.UnionWith(shared);
        var folder = builder.Options.CounterFolder ?? DefaultFolder();
        var fractions = builder.Source.Commands.SelectMany(c => c.AllSteps())
            .Where(s => s.Kind == "CounterActionModel" && CounterStep.Fraction(s))
            .Select(s => s.Fields.Text("CounterName") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var counter in builder.Source.Counters)
        {
            var item = builder.Item(counter.Id);
            var name = SetTextStep.NameOf(counter.Name);
            var numberProblem = NumberProblem(counter.Amount, out var number);
            var decimals = number is decimal || fractions.Contains(counter.Name);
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
            // A saved path and its approval can outlive a value. They still belong to the original counter.
            bool Taken(string key) => (builder.Globals.Contains(key) || !builder.Globals.GetCounterOptions(key).IsDefault)
                && !builder.IsKnown(counter.Id, Role(key));
            string? FileFor(string key)
            {
                if (folder.Length == 0 || folder.StartsWith("//", StringComparison.Ordinal) || folder.StartsWith(@"\\", StringComparison.Ordinal)) return null;
                var path = Path.Combine(folder, key + ".txt");
                if (builder.Globals.TextFileProblem(path, key) is not null) return null;
                if (File.Exists(path) && builder.Globals.GetCounterOptions(key).TextFile != path) return null;
                return path;
            }

            var extras = new CounterOptions(counter.ResetOnStart, counter.SaveToFile ? FileFor(name) : null, decimals);
            builder.Counters[counter.Name] = new ImportedCounter(name, null, decimals);
            if (name != counter.Name) item.Note($"In Cuebot it is called \"{name}\".");
            if (counter.SaveToFile)
                item.Note(extras.TextFile is null ? "Cuebot found no safe place for its text file. Choose one on the Variables page."
                    : ProfileDestinationCatalog.Default.FormatReason(ProfileDestinationCatalog.Default.LookupField("CounterModel", "SaveToFile")));
            item.Put(GlobalStore.Id, role, new ImportedGlobal(counter.ResetOnStart ? 0L : number, true)
            {
                ResetOnStart = extras.ResetOnStart, TextFile = extras.TextFile, Decimals = extras.Decimals,
            }, key: name);

            string? Problem()
            {
                if (!VariableNames.IsValid(name)) return "It has no name Cuebot could use.";
                if (!free.Add(name)) return "Another counter has the same name in Cuebot.";
                return numberProblem;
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
