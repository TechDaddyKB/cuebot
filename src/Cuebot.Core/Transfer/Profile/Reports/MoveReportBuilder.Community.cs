using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Points, ranks, quotes, counters, viewers, overlays and the smaller lists.</summary>
public sealed partial class MoveReportBuilder
{
    private static readonly HashSet<string> SupportedPlatforms = new(StringComparer.Ordinal) { "Twitch", "YouTube", "Kick" };

    private void Community()
    {
        var sums = _profile.Report.Sums.Where(s => s.Section == SourceSection.Currencies).ToDictionary(s => s.Id);
        foreach (var currency in _profile.Currencies)
        {
            sums.TryGetValue(currency.OwnId, out var sum);
            var detail = sum is null ? "" : sum.Total is { } total ? $"{N(total)} in total across {Many(sum.ViewerRows + sum.PendingRows, "viewer")}" : "The total is too large to add up exactly";
            if (currency.IsRankSystem) detail = Many(currency.Ranks.Count, "rank") + (detail.Length > 0 ? " · " + detail : "");
            var draft = Add(new Draft
            {
                Section = SourceSection.Currencies, Group = currency.IsRankSystem ? MoveGroup.Ranks : MoveGroup.Currencies,
                Name = Named(currency.Name), Kind = currency.IsRankSystem ? "Rank system" : "Points", Detail = detail,
            }, currency.Id);
            CountKind(_catalog.Lookup(DestinationArea.RecordType, "Record:CurrencyModel"));
            // The import adds the same notes.
            foreach (var note in CurrencyRules.Of(currency).Notes) draft.Add(MoveOutcome.Differs, "", note);
            Ask(draft, currency.Fields, "");
            Details(draft, currency.Fields, "");
        }

        foreach (var counter in _profile.Counters)
        {
            var problem = CounterImport.NumberProblem(counter.Amount, out var number);
            var draft = Item(counter, MoveGroup.Counters, counter.Name, "Counter", "CounterModel",
                problem is null ? "Stands at " + Actions.VariableResolver.Format(number) : "");
            if (problem is not null) draft.Add(MoveOutcome.NeedsALook, "", problem + " Look it up in the other bot.");
            if (counter.SaveToFile) Judge(draft, _catalog.LookupField("CounterModel", "SaveToFile"), "Text file");
        }
        var used = Groups;
        foreach (var group in _profile.CommandGroups)
        {
            var draft = Item(group, MoveGroup.CommandGroups, group.Name, "Command group", "CommandGroupSettingsModel");
            if (!used.IsUsed(group)) draft.Add(MoveOutcome.StaysOff, "", GroupUse.EmptyGroup);
            else if (used.HasUnusedTime(group)) draft.Add(MoveOutcome.Differs, "", GroupUse.UnusedTime);
        }
        foreach (var cooldown in _profile.CooldownGroups)
        {
            var draft = Add(new Draft { Section = SourceSection.CooldownGroups, Group = MoveGroup.CommandGroups, Name = Named(cooldown.Name), Kind = "Shared cooldown", Detail = Many(cooldown.Seconds, "second") }, cooldown.Id);
            if (used.LeftOut(cooldown) is { } why)
            {
                CountKind(_catalog.LookupRequirement("CooldownRequirementModel"));
                draft.Add(MoveOutcome.StaysOff, "", why);
            }
            else Judge(draft, _catalog.LookupRequirement("CooldownRequirementModel"));
        }
        foreach (var inventory in _profile.Inventories) Item(inventory, MoveGroup.Extras, inventory.Name, "Inventory", "InventoryModel", Many(inventory.Items.Count, "item"));
        foreach (var pass in _profile.StreamPasses) Item(pass, MoveGroup.Extras, pass.Name, "Stream pass", "StreamPassModel");
        foreach (var product in _profile.StoreProducts) Item(product, MoveGroup.Extras, product.Name, "Shop item", "RedemptionStoreProductModel");
        Counted(SourceSection.StorePurchases, MoveGroup.Extras, "Shop purchases", _profile.StorePurchases.Count, _catalog.Lookup(DestinationArea.RecordType, "Record:RedemptionStorePurchaseModel"));
        var statistics = _profile.Report[SourceSection.Statistics];
        if (statistics.State == SourceSectionState.CountedOnly)
            Counted(SourceSection.Statistics, MoveGroup.Statistics, "Old statistics", statistics.Read, _catalog.LookupDatabaseTable("Statistics"));
        foreach (var hotKey in _profile.HotKeys)
        {
            // Its saved name is the key itself, which is what the streamer knows it by.
            var called = hotKey.CommandId is { } id && _commands.TryGetValue(id, out var command) ? command : null;
            var draft = Item(hotKey, MoveGroup.HotKeys, hotKey.Id.Key, "Hotkey", "HotKeyConfiguration", called is null ? "" : $"Runs \"{called.Name}\"");
            if (called is not null) _calls.Add((draft, hotKey.CommandId!.Value));
            else draft.Add(MoveOutcome.NeedsALook, "", "The command it runs is not in this backup.");
        }
        Quotes();
    }

    private Draft Item(SourceItem item, MoveGroup group, string name, string kind, string record, string detail = "")
    {
        var draft = Add(new Draft { Section = item.Id.Section, Group = group, Name = Named(name), Kind = kind, Detail = detail }, item.Id);
        Judge(draft, _catalog.Lookup(DestinationArea.RecordType, RecordPrefix + record));
        return draft;
    }

    private Draft? Counted(SourceSection section, MoveGroup group, string name, long count, ProfileDestinationEntry entry)
    {
        if (count == 0) return null;
        var draft = Add(new Draft { Section = section, Group = group, Name = name, Kind = MoveTexts.Title(section), Count = count });
        Judge(draft, entry);
        return draft;
    }

    private void Quotes()
    {
        var entry = _catalog.LookupDatabaseTable("Quotes");
        foreach (var group in QuoteRules.Of(_profile, _decisions?.QuoteDates ?? SourceDateOrder.Unclear).GroupBy(q => (q.IsHidden, q.Outcome, q.Name, q.Why)).OrderBy(g => g.Key.IsHidden).ThenBy(g => g.Key.Outcome).ThenBy(g => g.Key.Name, StringComparer.Ordinal))
        {
            var (isHidden, outcome, name, why) = group.Key;
            var draft = Counted(SourceSection.Quotes, MoveGroup.Quotes, name, group.LongCount(), entry)!;
            if (why.Length > 0) draft.Add(outcome, "", why);
            if (outcome == MoveOutcome.NeedsYou && (_decisions is null || group.Any(q => _planned.Contains(q.Source.Id))))
                _tasks.Add(MoveTaskKind.Question, why, "Quotes");
            if (isHidden) Hide(draft);
        }
    }

    private void Overlays()
    {
        foreach (var page in _profile.OverlayPages)
        {
            var draft = Item(page, MoveGroup.Overlays, page.Name, "Overlay page", "OverlayEndpointV3Model");
            foreach (var note in WidgetPlan.PageNotes(page.Fields)) draft.Add(MoveOutcome.Differs, "", note);
            Details(draft, page.Fields, "");
        }
        foreach (var widget in _profile.Widgets)
        {
            var old = widget.Id.Section == SourceSection.OldWidgets;
            var draft = Add(new Draft
            {
                Section = widget.Id.Section, Group = MoveGroup.Overlays, Name = Named(widget.Name), Kind = old ? "Old widget" : "Widget",
                Detail = string.Join(" · ", new[] { widget.Type?.Name is { } type ? MoveTexts.Words(type) : "", widget.Enabled ? "" : "Switched off in the other bot" }.Where(t => t.Length > 0)),
            }, widget.Id);
            var entry = old ? _catalog.LookupSetting("SettingsV3Model", "OverlayWidgets")
                : widget.Type is { Number: >= 0 and <= int.MaxValue } known && widget.IsKnown ? _catalog.LookupOverlayWidget((int)known.Number) : _catalog.Lookup(DestinationArea.OverlayWidget, "");
            var plan = WidgetPlan.For(widget);
            // A widget that stays behind says why itself. What Cuebot does with others of its kind would be a false promise.
            if (plan.Problem is not null && OutcomeOf(entry) != MoveOutcome.StaysOff && entry.IsKnown) CountKind(entry);
            else Judge(draft, entry);
            plan.BindWheel(_profile, c => c.OwnId);
            foreach (var (outcome, text) in plan.Notes) draft.Add(outcome, "", text);
            if (plan.Target.Length > 0 && WidgetPlace.For(widget.Fields.Map("Item"), plan.Target).Note is { } moved) draft.Add(MoveOutcome.Differs, "", moved);
            if (plan.Problem is { } problem) draft.Add(MoveOutcome.StaysOff, "", problem);
            Ask(draft, widget.Fields, "");
            Details(draft, widget.Fields, "");
            Codes(draft, widget.Fields);
        }
    }

    /// <summary>
    /// Viewers are counted by what happens to them and never named, however many there are. The import counts by the same rules.
    /// </summary>
    private void Viewers(IProgress<long>? progress)
    {
        var people = ViewerPeople.Of(_profile, progress, _cancel).People;
        foreach (var (section, group, pending) in new[] { (SourceSection.Viewers, MoveGroup.Viewers, false), (SourceSection.PendingViewers, MoveGroup.WaitingViewers, true) })
        {
            foreach (var kind in people.GroupBy(p => p.Kind).OrderBy(g => g.Key))
            {
                var count = kind.Sum(p => (long)(pending ? p.PendingRows : p.Rows - p.PendingRows));
                if (count == 0) continue;
                var (name, outcome, text) = ViewerPeople.Line(kind.Key);
                Add(new Draft { Section = section, Group = group, Name = name, Kind = MoveTexts.Title(section), Count = count })
                    .Add(SkippedViewers is null ? outcome : MoveOutcome.StaysOff, "", SkippedViewers ?? text);
            }
        }
    }
}
