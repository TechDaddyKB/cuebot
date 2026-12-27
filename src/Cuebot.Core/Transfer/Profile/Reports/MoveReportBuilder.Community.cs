using System.Globalization;
using Cuebot.Core.Transfer.Profile.Destinations;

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
            Judge(draft, _catalog.Lookup(DestinationArea.RecordType, "Record:CurrencyModel"));
            var earning = currency.Fields.Where(f => IsSet(f.Value)).Select(f => _catalog.LookupField("CurrencyModel", f.Key)).FirstOrDefault(e => e.Reason == "field_currency_differs");
            if (earning is not null) draft.Add(MoveOutcome.Differs, "How viewers earn it", _catalog.FormatReason(earning));
            if (currency.IsRankSystem) draft.Add(MoveOutcome.Ready, "Ranks", _catalog.FormatReason("req_rank_tables"));
            Ask(draft, currency.Fields, "");
        }

        foreach (var counter in _profile.Counters)
        {
            var draft = Item(counter, MoveGroup.Counters, counter.Name, "Counter", "CounterModel",
                counter.Amount is { } amount ? "Stands at " + amount.ToString("0.##########", CultureInfo.InvariantCulture) : "");
            if (counter.Amount is null) draft.Add(MoveOutcome.NeedsALook, "", "The number of this counter could not be read. Look it up in the other bot.");
            if (counter.SaveToFile) Judge(draft, _catalog.LookupField("CounterModel", "SaveToFile"), "Text file");
        }
        foreach (var group in _profile.CommandGroups) Item(group, MoveGroup.CommandGroups, group.Name, "Command group", "CommandGroupSettingsModel");
        foreach (var cooldown in _profile.CooldownGroups)
        {
            var draft = Add(new Draft { Section = SourceSection.CooldownGroups, Group = MoveGroup.CommandGroups, Name = Named(cooldown.Name), Kind = "Shared cooldown", Detail = Many(cooldown.Seconds, "second") }, cooldown.Id);
            Judge(draft, _catalog.LookupRequirement("CooldownRequirementModel"));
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
        var hidden = _profile.Report.Redactions.Where(r => r.Item.Section == SourceSection.Quotes).Select(r => r.Item).ToHashSet();
        var entry = _catalog.LookupDatabaseTable("Quotes");
        foreach (var group in _profile.Quotes.GroupBy(q => (Hidden: hidden.Contains(q.Id), q.DateStatus)).OrderBy(g => g.Key))
        {
            var (isHidden, date) = group.Key;
            var draft = Counted(SourceSection.Quotes, MoveGroup.Quotes, date switch
            {
                SourceDateStatus.Unclear => "Quotes with an unclear date",
                SourceDateStatus.Unreadable => "Quotes with an unreadable date",
                SourceDateStatus.None => "Quotes without a date",
                _ => "Quotes",
            } + (isHidden ? ", with hidden text" : ""), group.LongCount(), entry)!;
            if (date == SourceDateStatus.Unclear)
            {
                const string question = "Were your quote dates saved as day-month or month-day? The backup does not say.";
                draft.Add(MoveOutcome.NeedsYou, "", question);
                _tasks.Add(MoveTaskKind.Question, question, "Quotes");
            }
            else if (date == SourceDateStatus.Unreadable)
            {
                draft.Add(MoveOutcome.Differs, "", "The quote moves without its date.");
            }
            if (isHidden) Hide(draft);
        }
    }

    private void Overlays()
    {
        foreach (var page in _profile.OverlayPages)
        {
            var draft = Item(page, MoveGroup.Overlays, page.Name, "Overlay page", "OverlayEndpointV3Model");
            foreach (var note in WidgetPlan.PageNotes(page.Fields)) draft.Add(MoveOutcome.Differs, "", note);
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
            Judge(draft, entry);
            var plan = WidgetPlan.For(widget);
            plan.BindWheel(_profile, c => c.OwnId);
            foreach (var (outcome, text) in plan.Notes) draft.Add(outcome, "", text);
            if (plan.Target.Length > 0 && WidgetPlace.For(widget.Fields.Map("Item"), plan.Target).Note is { } moved) draft.Add(MoveOutcome.Differs, "", moved);
            if (plan.Problem is { } problem) draft.Add(MoveOutcome.StaysOff, "", problem);
            Ask(draft, widget.Fields, "");
            Codes(draft, widget.Fields);
        }
    }

    /// <summary>Viewers are counted by what happens to them and never named, however many there are.</summary>
    private void Viewers(SourceViewers viewers, SourceSection section, MoveGroup group, IProgress<long>? progress)
    {
        var shared = viewers.SharedAccounts.SelectMany(a => a.Viewers).ToHashSet();
        var counts = new SortedDictionary<ViewerFate, long>();
        long done = 0;
        foreach (var viewer in viewers)
        {
            var fate = FateOf(viewer, shared);
            counts[fate] = counts.GetValueOrDefault(fate) + 1;
            if (++done % ProgressRows != 0) continue;
            _cancel.ThrowIfCancellationRequested();
            progress?.Report(done);
        }
        progress?.Report(done);
        foreach (var (fate, count) in counts)
        {
            var (name, outcome, text) = fate switch
            {
                ViewerFate.Matched => ("Known by their account ID", MoveOutcome.Ready, _catalog.FormatReason("record_user_data")),
                ViewerFate.YouTube => ("Known only on YouTube", MoveOutcome.Ready, _catalog.FormatReason("field_user_youtube_retention")),
                ViewerFate.Shared => ("Same account saved more than once", MoveOutcome.Differs, "Cuebot will put the entries of one person together and add up their points."),
                ViewerFate.NameOnly => ("Known only by name", MoveOutcome.Differs, _catalog.FormatReason("table_pending_viewers")),
                ViewerFate.OtherPlatform => ("Only on platforms Cuebot does not support", MoveOutcome.StaysOff, "They are kept, but Cuebot cannot meet them in chat."),
                _ => ("No account saved", MoveOutcome.NeedsALook, "The backup does not say who they are, so Cuebot cannot match them to anyone."),
            };
            var draft = Add(new Draft { Section = section, Group = group, Name = name, Kind = MoveTexts.Title(section), Count = count });
            draft.Add(outcome, "", text);
        }
    }

    private enum ViewerFate { Matched, YouTube, Shared, NameOnly, OtherPlatform, NoAccount }

    private static ViewerFate FateOf(SourceViewer viewer, HashSet<SourceId> shared)
    {
        if (viewer.Accounts.Count == 0) return ViewerFate.NoAccount;
        var here = viewer.Accounts.Where(a => a.Platform.Name is { } name && SupportedPlatforms.Contains(name)).ToList();
        if (here.Count == 0) return ViewerFate.OtherPlatform;
        if (shared.Contains(viewer.Id)) return ViewerFate.Shared;
        var known = here.Where(a => !string.IsNullOrEmpty(a.PlatformId)).ToList();
        if (known.Count == 0) return ViewerFate.NameOnly;
        return known.TrueForAll(a => a.Platform.Name == "YouTube") ? ViewerFate.YouTube : ViewerFate.Matched;
    }

    /// <summary>It was used: not empty, off or zero.</summary>
    private static bool IsSet(SourceValue value) => value.Kind switch
    {
        SourceValueKind.None => false,
        SourceValueKind.Flag => value.Flag == true,
        SourceValueKind.Integer or SourceValueKind.Decimal => value.Number is not 0,
        SourceValueKind.Text => !string.IsNullOrWhiteSpace(value.Text),
        SourceValueKind.List => value.Items.Count > 0,
        SourceValueKind.Map => value.Fields.Count > 0,
        SourceValueKind.Requirements => value.Requirements.Count > 0,
        _ => true,
    };
}
