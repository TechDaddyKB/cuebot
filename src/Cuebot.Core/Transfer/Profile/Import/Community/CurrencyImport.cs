using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Currencies and rank systems. Each becomes a currency of its own: one the streamer made in Cuebot, and a user variable
/// that holds something else, are never mixed with it. It also tells the commands what a currency is called now.
/// </summary>
internal sealed class CurrencyImport(PointsService points, UserVariables variables, ImportedViewers viewers) : IProfileImportPart, IImportLinks
{
    public const string Role = "currency";

    // A plan is made in one go on one thread, and two can be made at the same time.
    private readonly ThreadLocal<Dictionary<Guid, ImportedCurrency>?> _planned = new();

    public int Order => 5;

    public void Plan(ProfileImportBuilder builder)
    {
        var now = points.Currencies;
        var own = now.Where(c => c.Imported is not null).GroupBy(c => c.Imported!.Id).ToDictionary(g => g.Key, g => g.First());
        var taken = now.SelectMany(c => new[] { c.Name, c.VariableName, c.SingularName }).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resets = new List<string>();
        var off = new List<string>();
        // Who the other bot kept out of points is in this group (ImportedViewers).
        var movingViewers = !builder.Options.Leave.Contains(ViewerImport.All) && viewers.Switched is null;
        List<string>? leaveOut = movingViewers && ViewerPeople.Of(builder.Source, cancel: builder.Cancel).People.Any(p => p.Excluded) ? [viewers.GroupName()] : null;
        foreach (var source in builder.Source.Currencies)
        {
            using var reads = builder.Reads.Follow(source.Id);
            var item = builder.Item(source.Id);
            if (!builder.IsFirst(source.Id, Role))
            {
                item.Skip("Another currency has the same ID.");
                continue;
            }
            var (rules, notes) = CurrencyRules.Of(source);
            foreach (var note in notes) item.Note(note);
            var id = builder.IdOf(source.Id, Role);
            var wanted = MoveTexts.Line(source.Name) is { Length: > 0 } line ? line : "(no name)";
            var known = own.GetValueOrDefault(id);
            rules.Imported = new ImportedPoints(id, string.Concat(source.Identifier.Where(char.IsLetterOrDigit)).ToLowerInvariant());
            rules.IgnoredGroups = movingViewers ? leaveOut : known?.IgnoredGroups;
            if (known is not null)
            {
                rules.Name = ProfileImportBuilder.IsVersionOf(known.Name, wanted) ? known.Name : wanted;
                rules.VariableName = known.VariableName;
            }
            else
            {
                (rules.Name, rules.VariableName) = Free(wanted, taken);
                taken.Add(rules.Name);
                taken.Add(rules.VariableName);
            }
            if (rules.Name != wanted) item.Note($"Cuebot has something called \"{wanted}\" already, so this one is called \"{rules.Name}\". They are not mixed.");
            item.Put(CurrencyStore.Id, Role, rules, id.ToString("D"), wasOn: true);

            var problem = builder.Options.Leave.Contains(source.Id) ? "You left out its currency."
                : known is null && builder.IsKnown(source.Id, Role) && !builder.Options.TakeBackupVersion.Contains(source.Id) ? "You deleted its currency in Cuebot." : null;
            // Commands use the name the streamer gave it since.
            builder.Currencies.TryAdd(source.OwnId, new(known?.Name ?? rules.Name, problem is null ? rules.VariableName : null, problem, known ?? rules));
            if (problem is not null) continue;
            if (rules.Reset is not null && known?.Reset?.Confirmed != true) resets.Add(rules.Name);
            if (known?.Enabled != true && (rules.PresentAmount > 0 || rules.GroupExtras is not null || rules.FollowBonus + rules.SubscriptionBonus + rules.RaidBonus > 0)) off.Add(rules.Name);
        }
        if (off.Count > 0) builder.Tasks.Add(new(MoveTaskKind.Review, "When you stop using the other bot, turn on earning for your points, on the Points page. Until then only the other bot pays your viewers.", off));
        if (resets.Count > 0) builder.Tasks.Add(new(MoveTaskKind.Review, "Turn on the automatic reset of your points, on the Points page, if you still want it. Until then nothing is reset.", resets));
        _planned.Value = builder.Currencies;
    }

    /// <summary>A name no currency has, and a variable that nobody uses for anything.</summary>
    private (string Name, string Variable) Free(string wanted, HashSet<string> taken)
    {
        for (var number = 1; ; number++)
        {
            var name = number == 1 ? wanted : FormattableString.Invariant($"{wanted} ({number})");
            var variable = PointsService.VariableNameFor(name);
            if (taken.Contains(name)) continue;
            for (var more = 1; ; more++)
            {
                var free = more == 1 ? variable : FormattableString.Invariant($"{variable}_{more}");
                if (!taken.Contains(free) && variables.ValuesOf(free).Count == 0) return (name, free);
            }
        }
    }

    // A missing one never becomes the default currency: the command would charge the wrong points.
    string? IImportLinks.Currency(SourceCurrency currency) => Find(currency)?.Name;

    (string Currency, string Rank)? IImportLinks.Rank(SourceCurrency system, string rank) =>
        Find(system) is { } found && found.Rules.Ranks?.FirstOrDefault(r => r.Name.Equals(rank.Trim(), StringComparison.OrdinalIgnoreCase)) is { } known ? (found.Name, known.Name) : null;

    private ImportedCurrency? Find(SourceCurrency currency) => _planned.Value?.GetValueOrDefault(currency.OwnId) is { Variable: not null } found ? found : null;
}

/// <summary>Currencies that came from another bot. Values set for single viewers are left out: import data holds no viewers.</summary>
internal sealed class CurrencyStore(PointsService points) : IImportStore
{
    public const string Id = "currency";
    public string Kind => Id;
    public string Title => "points";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) => Read(points.Currencies, keys);

    private static Dictionary<string, string> Read(IEnumerable<PointsCurrency> currencies, IReadOnlyCollection<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var currency in currencies)
            if (currency.Imported?.Id.ToString("D") is { } key && keys.Contains(key)) found.TryAdd(key, Text(currency));
        return found;
    }

    private static string Text(PointsCurrency currency)
    {
        var copy = Storage.Json.Clone(currency);
        (copy.UserMultipliers, copy.IgnoredUsers) = ([], []);
        return ImportJson.Write(copy);
    }

    /// <summary>Turning on earning or the reset is using it, not changing it.</summary>
    public string Print(string json)
    {
        var currency = ImportJson.Read<PointsCurrency>(json);
        currency.Enabled = true;
        if (currency.Reset is { } reset) (reset.Confirmed, reset.First, reset.Last) = (false, null, null);   // turning it on sets the day
        return ImportJson.Hash(ImportJson.Write(currency));
    }

    public string Update(string now, string imported, bool mayBeOn)
    {
        var (currency, current) = (ImportJson.Read<PointsCurrency>(imported), ImportJson.Read<PointsCurrency>(now));
        currency.Enabled = current.Enabled;
        // The streamer said yes to this schedule. Another one is asked again.
        if (currency.Reset is { } reset && current.Reset is { } old && reset.Every == old.Every) currency.Reset = old;
        return ImportJson.Write(currency);
    }

    public string Restore(string now, string before)
    {
        var (currency, current) = (ImportJson.Read<PointsCurrency>(before), ImportJson.Read<PointsCurrency>(now));
        currency.Enabled &= current.Enabled;
        return ImportJson.Write(currency);
    }

    public string Name(string key, string json) => ImportJson.Read<PointsCurrency>(json).Name;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var keys = writes.Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        points.ChangeImported(writes.ToDictionary(w => Guid.Parse(w.Key), w => w.After is null ? null : ImportJson.Read<PointsCurrency>(w.After)),
            now => ImportJson.ThrowIfStale(writes, Read(now, keys)));
        return Task.CompletedTask;
    }

    public Exception? TrySave() => points.TrySave();
}
