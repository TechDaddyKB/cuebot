using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer;

/// <summary>Works out what actions need and whether it is there. Reads only; each distinct thing is checked once.</summary>
internal sealed class DependencyAnalyzer(IEnumerable<IImportDependencySource> sources, Registry? registry)
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    private readonly Dictionary<DependencyKind, IImportDependencySource> _sources =
        sources.SelectMany(s => s.Kinds.Select(k => (Kind: k, Source: s))).GroupBy(x => x.Kind).ToDictionary(g => g.Key, g => g.First().Source);

    /// <summary>What the included actions of a plan need.</summary>
    public IReadOnlyList<ImportDependency> Analyze(ImportPlan plan, TransferTarget target)
    {
        var actions = plan.Bundle.Actions;
        var uses = plan.Uses ??= actions.Select(a => (IReadOnlyList<DependencyUse>)DependencyBindings.Collect(a, registry).ToList()).ToList();
        // Preview adds one item per action, in order.
        var included = plan.Of(TransferKind.Action).Zip(actions, uses).Where(x => Comes(x.First)).ToList();

        var known = new Known(target);
        foreach (var item in plan.Items.Where(i => Comes(i) || (i.HasConflict && i.Include)))
        {
            // A skipped item's references go to the one it clashed with.
            if (item.Kind == TransferKind.Global) known.Globals.Add(item.Name);
            else known.Add(DependencyBindings.KindOf(item.Kind), item.SourceId, item.Name);
        }
        return Analyze(included.Select(x => (x.Second, x.Third)).ToList(), known, target, plan.Mappings);
    }

    /// <summary>What actions of the profile need.</summary>
    public IReadOnlyList<ImportDependency> Analyze(IReadOnlyList<ActionDefinition> actions, TransferTarget target) =>
        Analyze(actions.Select(a => (a, (IReadOnlyList<DependencyUse>)DependencyBindings.Collect(a, registry).ToList())).ToList(),
            new Known(target), target, new Dictionary<DependencyKey, string>());

    /// <summary>What each action needs itself, or through an action of the list it runs. Actions that need nothing are left out.</summary>
    public static IReadOnlyList<ImportUnresolvedItem> PerAction(IReadOnlyList<ActionDefinition> actions, IReadOnlyList<ImportDependency> dependencies)
    {
        var own = dependencies.Where(d => d.IsUnresolved).SelectMany(d => d.UsedBy.Select(u => (u.ItemId, Dependency: d)))
            .ToLookup(x => x.ItemId, x => x.Dependency);
        if (own.Count == 0) return [];
        var byName = actions.GroupBy(a => a.Name.Trim(), Names).ToDictionary(g => g.Key, g => g.First(), Names);
        var byId = actions.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First());
        var runs = actions.Distinct().ToDictionary(a => a, a => TransferReferences.Walk(a.SubActions)
            .Where(s => s.Type.Equals("core.runAction", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Parameters.GetValueOrDefault("action", "").Trim())
            .Select(name => byName.GetValueOrDefault(name) ?? (Guid.TryParse(name, out var id) ? byId.GetValueOrDefault(id) : null))
            .OfType<ActionDefinition>().ToList(), (IEqualityComparer<ActionDefinition>)ReferenceEqualityComparer.Instance);

        var result = new List<ImportUnresolvedItem>();
        var done = new HashSet<Guid>();
        foreach (var action in actions)
        {
            var seen = new HashSet<Guid> { action.Id };
            var queue = new Queue<ActionDefinition>([action]);
            var needs = new List<ImportDependency>();
            while (queue.TryDequeue(out var current))
            {
                needs.AddRange(own[current.Id]);
                foreach (var next in runs[current]) if (seen.Add(next.Id)) queue.Enqueue(next);
            }
            if (needs.Count > 0 && done.Add(action.Id)) result.Add(new ImportUnresolvedItem(action.Id, action.Name, needs.Distinct(ReferenceEqualityComparer.Instance).Cast<ImportDependency>().ToList()));
        }
        return result;
    }

    private static bool Comes(ImportItem item) => item.Include && !(item.HasConflict && item.Mode == ImportMode.Skip);

    private List<ImportDependency> Analyze(IReadOnlyList<(ActionDefinition Action, IReadOnlyList<DependencyUse> Uses)> actions, Known known,
        TransferTarget target, IReadOnlyDictionary<DependencyKey, string> mappings)
    {
        var made = actions.SelectMany(a => DependencyBindings.Makes(a.Action)).ToHashSet();
        var hasCode = actions.Any(a => a.Uses.Any(u => u.Key.Kind == DependencyKind.Script && u.Key.Value.StartsWith("code.", StringComparison.OrdinalIgnoreCase)));

        var groups = new Dictionary<DependencyKey, List<(ActionDefinition Action, DependencyUse Use)>>();
        var order = new List<DependencyKey>();
        foreach (var (action, uses) in actions)
            foreach (var use in uses)
            {
                if (!groups.TryGetValue(use.Key, out var list))
                {
                    groups[use.Key] = list = [];
                    order.Add(use.Key);
                }
                list.Add((action, use));
            }

        var result = new List<ImportDependency>(order.Count);
        foreach (var key in order)
        {
            var uses = groups[key];
            var mapped = mappings.GetValueOrDefault(key);
            var connection = key.Connection.Length > 0 && mappings.TryGetValue(new DependencyKey(DependencyKind.ObsConnection, key.Connection), out var other)
                ? other : key.Connection;
            var answer = Check(new DependencyQuery(key.Kind, mapped ?? key.Value, connection, key.Canvas, uses.All(u => u.Use.Trigger)), known, target);
            if (mapped is not null && key is { Kind: DependencyKind.Account, Connection: "" })
                answer = answer with { State = DependencyState.Present };   // another sender, not another account
            var canMap = key.Kind is not (DependencyKind.Global or DependencyKind.Overlay or DependencyKind.Connection or DependencyKind.Step or DependencyKind.Script)
                && uses.All(u => u.Use.Rewrite is not null);
            if (answer.State == DependencyState.Missing)
            {
                if (key.Kind == DependencyKind.Global && hasCode)
                    answer = DependencyAnswer.Unknown("Code in the import may set it.");
                else if (Made(made, key, connection))
                    answer = key.Kind == DependencyKind.Global ? new(DependencyState.Present, []) : answer with { State = DependencyState.Unknown, Note = "A step of the import makes it." };
            }
            result.Add(new ImportDependency(key, answer.State, uses.GroupBy(u => u.Action.Id)
                .Select(g => new DependencyUser(g.Key, g.First().Action.Name, g.Count())).ToList())
            {
                Note = answer.Note, CanMap = canMap, Choices = canMap ? answer.Choices : [], MappedTo = mapped,
            });
        }
        return result;
    }

    /// <summary>A step makes it under that name. A source is an input, a scene or a group.</summary>
    private static bool Made(HashSet<DependencyKey> made, DependencyKey key, string connection)
    {
        if (key.Kind == DependencyKind.Global) return made.Contains(key);
        if (key.Kind == DependencyKind.ObsSource)
            return made.Contains(new DependencyKey(DependencyKind.ObsScene, key.Value, connection)) || made.Contains(new DependencyKey(DependencyKind.ObsInput, key.Value, connection));
        return made.Contains(new DependencyKey(key.Kind, key.Value, connection));
    }

    private DependencyAnswer Check(DependencyQuery query, Known known, TransferTarget target)
    {
        switch (query.Kind)
        {
            case DependencyKind.Queue: return known.Find(query, [QueueService.DefaultQueue, .. target.Queues.Select(q => q.Name)]);
            case DependencyKind.Action: return known.Find(query, target.Actions.Select(a => a.Name));
            case DependencyKind.Command: return known.Find(query, target.Commands.Select(c => c.Name));
            case DependencyKind.Timer: return known.Find(query, target.Timers.Select(t => t.Name));
            case DependencyKind.TimerGroup: return known.Find(query, target.TimerGroups.Select(g => g.Name));
            case DependencyKind.ChatGame: return known.Find(query, target.ChatGames.Select(g => g.Name));
            case DependencyKind.Global:
                return known.Globals.Contains(query.Value) ? new(DependencyState.Present, []) : new(DependencyState.Missing, [], "Nothing in the import sets it.");
            case DependencyKind.Step: return new(DependencyState.Missing, [], "This Cuebot cannot run it.");
            case DependencyKind.Script: return DependencyAnswer.Unknown("Cuebot does not look inside or change it. Read what it uses yourself.");
        }
        if (!_sources.TryGetValue(query.Kind, out var source)) return DependencyAnswer.Unknown("");
        try
        {
            return source.Check(query);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return DependencyAnswer.Unknown(ex.Message);
        }
    }

    /// <summary>Names and ids that resolve: what the profile has, and what the import brings.</summary>
    private sealed class Known
    {
        private readonly HashSet<(DependencyKind, string)> _names = [];
        private readonly HashSet<(DependencyKind, Guid)> _ids = [];
        private readonly Dictionary<DependencyKind, IReadOnlyList<string>> _choices = [];

        public Known(TransferTarget target)
        {
            foreach (var a in target.Actions) Add(DependencyKind.Action, a.Id, a.Name);
            foreach (var q in target.Queues) Add(DependencyKind.Queue, q.Id, q.Name);
            foreach (var c in target.Commands) Add(DependencyKind.Command, c.Id, c.Name);
            foreach (var t in target.Timers) Add(DependencyKind.Timer, t.Id, t.Name);
            foreach (var g in target.TimerGroups) Add(DependencyKind.TimerGroup, g.Id, g.Name);
            foreach (var g in target.ChatGames) Add(DependencyKind.ChatGame, g.Id, g.Name);
            Globals = target.GlobalNames.ToHashSet(Names);
            Add(DependencyKind.Queue, null, QueueService.DefaultQueue);
        }

        public HashSet<string> Globals { get; }

        public void Add(DependencyKind kind, Guid? id, string name)
        {
            _names.Add((kind, name.Trim().ToUpperInvariant()));
            if (id is { } g) _ids.Add((kind, g));
        }

        public DependencyAnswer Find(DependencyQuery query, IEnumerable<string> choices) => new(
            _names.Contains((query.Kind, query.Value.Trim().ToUpperInvariant())) || (Guid.TryParse(query.Value, out var id) && _ids.Contains((query.Kind, id)))
                ? DependencyState.Present : DependencyState.Missing,
            _choices.TryGetValue(query.Kind, out var list) ? list : _choices[query.Kind] = choices.Distinct(Names).Order(Names).ToList());
    }
}
