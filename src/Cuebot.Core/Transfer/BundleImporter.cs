using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer;

/// <summary>The profile an import goes into (read-only copies).</summary>
public sealed record TransferTarget(
    IReadOnlyList<ActionDefinition> Actions,
    IReadOnlyList<QueueDefinition> Queues,
    IReadOnlyList<CommandDefinition> Commands,
    IReadOnlyList<TimerDefinition> Timers,
    IReadOnlyCollection<string> GlobalNames)
{
    public IReadOnlyList<ChatGames.ChatGame> ChatGames { get; init; } = [];
    public IReadOnlyList<TimerGroupDefinition> TimerGroups { get; init; } = [];

    public static TransferTarget Empty { get; } = new([], [], [], [], []);

    public static TransferTarget From(ProfileSnapshot profile, IReadOnlyList<CommandDefinition> commands, IEnumerable<string> globals) =>
        new(profile.Actions, profile.Queues, commands, profile.Timers, globals.ToArray()) { TimerGroups = profile.TimerGroups, ChatGames = profile.ChatGames };
}

/// <summary>
/// Turns a bundle into a reviewable <see cref="ImportPlan"/> and a plan into <see cref="ImportChanges"/>. Pure: it
/// never touches the live profile and never runs anything.
/// </summary>
public static class BundleImporter
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public static ImportPlan Preview(TransferBundle bundle, TransferTarget target, PayloadKind source = PayloadKind.Cuebot,
        ImportReport? report = null)
    {
        var plan = new ImportPlan { Source = source, Bundle = bundle, Report = report ?? new ImportReport() };

        foreach (var queue in bundle.Queues)
            plan.Items.Add(Item(TransferKind.Queue, queue.Id, queue.Name, "", target.Queues.Select(q => (q.Id, q.Name))));

        var review = ImportReview.Reasons(bundle.Actions, source);
        foreach (var action in bundle.Actions)
        {
            var steps = TransferReferences.Walk(action.SubActions).ToList();
            var reason = review.GetValueOrDefault(action, "");
            var item = Item(TransferKind.Action, action.Id, action.Name, action.Group, target.Actions.Select(a => (a.Id, a.Name)),
                containsCode: steps.Any(s => s.Type.StartsWith("code.", StringComparison.OrdinalIgnoreCase)),
                placeholders: steps.Count(IsPlaceholder), startsOff: action.Review is { FromProfile: true } || action.Triggers.Count > 0 || reason.Length > 0, reviewReason: reason);
            foreach (var trigger in action.Triggers)
                item.Details.Add($"Trigger: {trigger.Type}{Describe(trigger.Settings)}{(trigger.Enabled ? "" : " (disabled)")}");
            foreach (var step in steps)
                item.Details.Add($"Step: {(IsPlaceholder(step) ? "placeholder " + step.Parameters.GetValueOrDefault(PlaceholderTypeKey) : step.Type)}{(step.Enabled ? "" : " (disabled)")}");
            if (item.ContainsCode) item.Warnings.Add("Contains script code. Read it before you enable or run this action.");
            else if (item.NeedsReview) item.Warnings.Add($"{item.ReviewReason} Read it before you enable or run this action.");
            if (item.PlaceholderCount > 0) item.Warnings.Add($"{item.PlaceholderCount} step(s) could not be converted and were kept as disabled placeholders.");
            foreach (var (kind, value) in TransferReferences.Find(action).Distinct())
                if (!Resolves(kind, value, bundle, target))
                    item.Warnings.Add($"Uses {kind.ToString().ToLowerInvariant()} '{value}', which is neither in the import nor in your profile.");
            plan.Items.Add(item);
        }

        foreach (var command in bundle.Commands)
        {
            var item = Item(TransferKind.Command, command.Id, command.Name, command.Group, target.Commands.Select(c => (c.Id, c.Name)), startsOff: true);
            item.Details.Add("Commands: " + string.Join(", ", command.Commands));
            plan.Items.Add(item);
        }

        foreach (var timer in bundle.Timers)
        {
            var item = Item(TransferKind.Timer, timer.Id, timer.Name, "", target.Timers.Select(t => (t.Id, t.Name)), startsOff: true);
            item.Details.Add(timer.Cron is { Length: > 0 } cron ? "Cron: " + cron : $"Every {timer.IntervalSeconds} s");
            plan.Items.Add(item);
        }

        foreach (var group in bundle.TimerGroups ?? [])
        {
            var item = Item(TransferKind.TimerGroup, group.Id, group.Name, "", target.TimerGroups.Select(g => (g.Id, g.Name)), startsOff: true);
            item.Details.Add($"Every {group.IntervalSeconds} s · {group.Members.Count} item(s)");
            foreach (var id in group.Members.Select(m => m.ActionId).OfType<Guid>().Distinct())
                if (!Resolves(TransferKind.Action, id.ToString(), bundle, target))
                    item.Warnings.Add($"Uses action '{id}', which is neither in the import nor in your profile.");
            plan.Items.Add(item);
        }

        foreach (var game in bundle.ChatGames ?? [])
        {
            var item = Item(TransferKind.ChatGame, game.Id, game.Name, "", target.ChatGames.Select(g => (g.Id, g.Name)), startsOff: true);
            item.Details.Add($"{game.Kind} · {game.Command} · {game.Currency}");
            item.Warnings.Add("Starts off. Check the currency, command and replies on Chat games before switching it on.");
            foreach (var id in game.Replies().Select(r => r.ActionId).OfType<Guid>().Distinct())
                if (!Resolves(TransferKind.Action, id.ToString(), bundle, target)) item.Warnings.Add($"Missing result action '{id}'.");
            plan.Items.Add(item);
        }

        foreach (var global in bundle.Globals)
        {
            var exists = target.GlobalNames.Contains(global.Name, Names);
            var item = new ImportItem
            {
                Kind = TransferKind.Global, Name = global.Name,
                Conflict = exists ? ConflictKind.SameName : ConflictKind.None, ConflictTargetName = exists ? global.Name : "",
                Mode = ImportMode.Skip,
            };
            item.Details.Add($"Value: {global.Value.ToString()}{(global.Persisted ? "" : " (temporary)")}");
            plan.Items.Add(item);
        }
        return plan;
    }

    /// <summary>Works out ids, names and rewritten references for the included items of <paramref name="plan"/>.</summary>
    public static ImportChanges Resolve(ImportPlan plan, TransferTarget target)
    {
        var changes = new ImportChanges();
        var bundle = plan.Bundle;
        // (kind, old id or old name) → new value; ids and names are both keys so either form of reference is remapped.
        var map = new Dictionary<(TransferKind, string), string>(new KeyComparer());
        var taken = new Dictionary<TransferKind, HashSet<string>>
        {
            [TransferKind.Action] = target.Actions.Select(a => a.Name).ToHashSet(Names),
            [TransferKind.Queue] = target.Queues.Select(q => q.Name).ToHashSet(Names),
            [TransferKind.Command] = target.Commands.Select(c => c.Name).ToHashSet(Names),
            [TransferKind.Timer] = target.Timers.Select(t => t.Name).ToHashSet(Names),
            [TransferKind.ChatGame] = target.ChatGames.Select(g => g.Name).ToHashSet(Names),
            [TransferKind.TimerGroup] = target.TimerGroups.Select(g => g.Name).ToHashSet(Names),
        };

        (Guid Id, string Name)? Decide(ImportItem item, Guid sourceId, string name)
        {
            if (!item.Include || (item.HasConflict && item.Mode == ImportMode.Skip))
            {
                changes.Skipped++;
                // References to a skipped item fall back to the existing one it clashed with.
                if (item.ConflictTargetId is { } existing)
                {
                    map[(item.Kind, sourceId.ToString())] = existing.ToString();
                    map[(item.Kind, name)] = item.ConflictTargetName;
                    changes.Ids[sourceId] = existing;
                }
                return null;
            }
            Guid id;
            var finalName = name;
            if (!item.HasConflict)
            {
                id = sourceId;
                changes.Added++;
            }
            else if (item.Mode == ImportMode.Overwrite)
            {
                id = item.ConflictTargetId ?? sourceId;
                changes.Overwritten++;
            }
            else
            {
                id = Guid.NewGuid();
                finalName = UniqueName(name, taken[item.Kind]);
                if (!Names.Equals(finalName, name)) changes.Renamed.Add($"{name} → {finalName}");
                changes.Added++;
            }
            taken[item.Kind].Add(finalName);
            map[(item.Kind, sourceId.ToString())] = id.ToString();
            map[(item.Kind, name)] = finalName;
            changes.Ids[sourceId] = id;
            return (id, finalName);
        }

        // An item that could start something by itself comes in off unless the user chose otherwise.
        bool IsOn(ImportItem item, Guid id, string name, bool enabled)
        {
            var on = enabled && (item.Enable || !item.StartsOff);
            if (!on && item.StartsOff)
                changes.SwitchedOff.Add(new ImportedOffItem(item.Kind, id, name, enabled, item.ReviewReason, item.Details));
            return on;
        }

        ImportItem ItemFor(TransferKind kind, Guid id) => plan.Items.First(i => i.Kind == kind && i.SourceId == id);

        foreach (var queue in bundle.Queues)
            if (Decide(ItemFor(TransferKind.Queue, queue.Id), queue.Id, queue.Name) is { } d)
            {
                var copy = Json.Clone(queue);
                (copy.Id, copy.Name) = d;
                changes.Queues.Add(copy);
            }

        foreach (var command in bundle.Commands)
            if (Decide(ItemFor(TransferKind.Command, command.Id), command.Id, command.Name) is { } d)
            {
                var copy = Json.Clone(command);
                (copy.Id, copy.Name) = d;
                copy.Enabled = IsOn(ItemFor(TransferKind.Command, command.Id), copy.Id, copy.Name, copy.Enabled);
                changes.Commands.Add(copy);
            }

        foreach (var timer in bundle.Timers)
            if (Decide(ItemFor(TransferKind.Timer, timer.Id), timer.Id, timer.Name) is { } d)
            {
                var copy = Json.Clone(timer);
                (copy.Id, copy.Name) = d;
                copy.Enabled = IsOn(ItemFor(TransferKind.Timer, timer.Id), copy.Id, copy.Name, copy.Enabled);
                changes.Timers.Add(copy);
            }

        foreach (var group in bundle.TimerGroups ?? [])
        {
            var item = ItemFor(TransferKind.TimerGroup, group.Id);
            if (Decide(item, group.Id, group.Name) is not { } d) continue;
            var copy = Json.Clone(group);
            (copy.Id, copy.Name) = d;
            copy.Enabled = IsOn(item, copy.Id, copy.Name, copy.Enabled);
            changes.TimerGroups.Add(copy);
        }

        foreach (var game in bundle.ChatGames ?? [])
        {
            var item = ItemFor(TransferKind.ChatGame, game.Id);
            if (Decide(item, game.Id, game.Name) is not { } d) continue;
            var copy = Json.Clone(game);
            (copy.Id, copy.Name) = d;
            copy.Enabled = copy.AllowSteal = false;
            changes.ChatGames.Add(copy);
        }

        // Names of every action first, so references between imported actions resolve whatever the order.
        var pending = new List<(ActionDefinition Action, List<DependencyUse> Uses)>();
        foreach (var action in bundle.Actions)
        {
            var item = ItemFor(TransferKind.Action, action.Id);
            if (Decide(item, action.Id, action.Name) is not { } d) continue;
            var copy = Json.Clone(action);
            copy.Name = d.Name;
            copy.Review = ActionReview.Unapproved(copy.Review);   // a file cannot approve itself
            if (copy.Review is null && TransferReferences.Walk(copy.SubActions).Any(step => ImportReview.ChangesModeration(step.Type)))
                copy.Review = new ActionReview();
            foreach (var step in TransferReferences.Walk(copy.SubActions).Where(s => s.AfterMiss is not null))
            {
                if (!CarryOnSteps.Types.Contains(step.Type) || !Enum.IsDefined(step.AfterMiss!.Value)) step.AfterMiss = null;
                else if (plan.Source != PayloadKind.StreamerBot) copy.Review ??= new ActionReview();   // from there it is Cuebot's own importer that sets it
            }
            if (item.HasConflict && item.Mode == ImportMode.AddAsNew) TransferReferences.RenewIds(copy, d.Id);
            else copy.Id = d.Id;
            copy.Enabled = IsOn(item, copy.Id, copy.Name, copy.Enabled);
            pending.Add((copy, DependencyBindings.Collect(copy, null).Where(u => u.Rewrite is not null).ToList()));
        }
        foreach (var (copy, uses) in pending)
        {
            TransferReferences.Rewrite(copy, (kind, value) => map.GetValueOrDefault((kind, value)));
            // The keys are from before the rewrite: what the import itself says.
            foreach (var use in uses)
            {
                if (plan.Mappings.TryGetValue(use.Key, out var mapped)) use.Rewrite!(mapped);
                else if (DependencyBindings.TransferKindOf(use.Key.Kind) is { } kind && map.GetValueOrDefault((kind, use.Key.Value)) is { } renamed) use.Rewrite!(renamed);
            }
            changes.Actions.Add(copy);
        }

        foreach (var reply in changes.ChatGames.SelectMany(g => g.Replies()))
            if (reply.ActionId is { } id && Guid.TryParse(map.GetValueOrDefault((TransferKind.Action, id.ToString())), out var mapped))
                reply.ActionId = mapped;

        foreach (var member in changes.TimerGroups.SelectMany(group => group.Members))
            if (member.ActionId is { } id && Guid.TryParse(map.GetValueOrDefault((TransferKind.Action, id.ToString())), out var mapped))
                member.ActionId = mapped;

        foreach (var global in bundle.Globals)
        {
            var item = plan.Items.First(i => i.Kind == TransferKind.Global && Names.Equals(i.Name, global.Name));
            if (!item.Include || (item.HasConflict && item.Mode != ImportMode.Overwrite))
            {
                changes.Skipped++;
                continue;
            }
            if (item.HasConflict) changes.Overwritten++;
            else changes.Added++;
            changes.Globals.Add(global);
        }
        return changes;
    }

    /// <summary>"Name", or "Name (2)", "Name (3)", … whichever is free.</summary>
    public static string UniqueName(string name, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(name)) return name;
        for (var n = 2; ; n++)
        {
            var candidate = $"{name} ({n})";
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    /// <summary>Parameter key holding the original Streamer.bot type on a placeholder step.</summary>
    public const string PlaceholderTypeKey = "sourceType";

    /// <summary>Parameter key marking a placeholder step (value: the importer that made it).</summary>
    public const string PlaceholderMarkerKey = "importPlaceholder";

    public static bool IsPlaceholder(SubActionDefinition step) => step.Parameters.ContainsKey(PlaceholderMarkerKey);

    private static ImportItem Item(TransferKind kind, Guid id, string name, string group, IEnumerable<(Guid Id, string Name)> existing,
        bool containsCode = false, int placeholders = 0, bool startsOff = false, string reviewReason = "")
    {
        var list = existing.ToList();
        var byId = list.FirstOrDefault(e => e.Id == id);
        var byName = list.FirstOrDefault(e => Names.Equals(e.Name, name));
        var (conflict, target) = byId.Name is not null ? (ConflictKind.SameId, byId)
            : byName.Name is not null ? (ConflictKind.SameName, byName)
            : (ConflictKind.None, default);
        return new ImportItem
        {
            Kind = kind, SourceId = id, Name = name, Group = group, Conflict = conflict,
            // A queue is shared by name: a copy would let the imported actions run next to yours instead of waiting for them.
            Mode = kind == TransferKind.Queue && conflict != ConflictKind.None ? ImportMode.Skip : ImportMode.AddAsNew,
            ConflictTargetId = conflict == ConflictKind.None ? null : target.Id, ConflictTargetName = target.Name ?? "",
            ContainsCode = containsCode, PlaceholderCount = placeholders, StartsOff = startsOff, ReviewReason = reviewReason,
        };
    }

    private static bool Resolves(TransferKind kind, string value, TransferBundle bundle, TransferTarget target)
    {
        bool Match(Guid id, string name) =>
            Names.Equals(name, value) || (Guid.TryParse(value, out var g) && g == id);
        return kind switch
        {
            TransferKind.Action => bundle.Actions.Any(a => Match(a.Id, a.Name)) || target.Actions.Any(a => Match(a.Id, a.Name)),
            TransferKind.Queue => Names.Equals(value, "Default")
                                  || bundle.Queues.Any(q => Match(q.Id, q.Name)) || target.Queues.Any(q => Match(q.Id, q.Name)),
            TransferKind.Command => bundle.Commands.Any(c => Match(c.Id, c.Name)) || target.Commands.Any(c => Match(c.Id, c.Name)),
            TransferKind.Timer => bundle.Timers.Any(t => Match(t.Id, t.Name)) || target.Timers.Any(t => Match(t.Id, t.Name)),
            TransferKind.ChatGame => (bundle.ChatGames ?? []).Any(g => Match(g.Id, g.Name)) || target.ChatGames.Any(g => Match(g.Id, g.Name)),
            TransferKind.TimerGroup => (bundle.TimerGroups?.Any(g => Match(g.Id, g.Name)) ?? false) || target.TimerGroups.Any(g => Match(g.Id, g.Name)),
            _ => true,
        };
    }

    private static string Describe(Dictionary<string, string> settings)
    {
        var shown = settings.Where(kv => kv.Value.Length > 0).Select(kv => $"{kv.Key}={kv.Value}").ToList();
        return shown.Count == 0 ? "" : " (" + string.Join(", ", shown) + ")";
    }

    private sealed class KeyComparer : IEqualityComparer<(TransferKind, string)>
    {
        public bool Equals((TransferKind, string) x, (TransferKind, string) y) => x.Item1 == y.Item1 && Names.Equals(x.Item2, y.Item2);
        public int GetHashCode((TransferKind, string) obj) => HashCode.Combine(obj.Item1, Names.GetHashCode(obj.Item2));
    }
}
