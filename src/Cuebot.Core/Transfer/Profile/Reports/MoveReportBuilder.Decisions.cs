using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>What the plan decided about each item goes before what the item could do.</summary>
public sealed partial class MoveReportBuilder
{
    private readonly MoveDecisions? _decisions;

    private void Settle()
    {
        if (_decisions is null) return;
        foreach (var draft in _byId.Values.Where(d => !d.IsClosed))
            if (_decisions.Of(draft.Id) is { } decision) Settle(draft, decision);
        // Rows that are only counted: one line for each thing that becomes of them.
        for (var i = _drafts.Count - 1; i >= 0; i--)
        {
            var draft = _drafts[i];
            if (draft.Id is not null || _decisions.Rows(draft.Section, draft.Name).ToArray() is not { Length: > 0 } rows || rows.Sum(r => r.Count) != draft.Count) continue;
            _drafts.RemoveAt(i);
            _drafts.InsertRange(i, rows.Select(r => Of(draft, r)));
        }
    }

    private static void Settle(Draft draft, MoveDecision decision)
    {
        if (decision.Status is ProfileImportStatus.YouChanged || decision is { Status: ProfileImportStatus.Skipped, Why.Length: > 0 })
        {
            // What stays as it is in Cuebot can still need what the backup's version needs.
            var stays = decision.Status == ProfileImportStatus.YouChanged ? MoveOutcome.Differs : MoveOutcome.StaysOff;
            Say(draft, draft.Outcome > MoveOutcome.Differs ? draft.Outcome : stays, decision.Why);
        }
        foreach (var why in decision.KeptOff) Say(draft, decision.Blocked.Contains(why) ? MoveOutcome.StaysOff : MoveOutcome.NeedsYou, why);
        foreach (var step in decision.Placeholders) Say(draft, MoveOutcome.NeedsYou, step);
    }

    /// <summary>Adds a reason of the plan, unless the report found it too.</summary>
    private static void Say(Draft draft, MoveOutcome outcome, string why)
    {
        if (draft.Reasons.Any(r => why.Contains(r.Text, StringComparison.Ordinal) || r.Text.Contains(why, StringComparison.Ordinal)
            || r.Where.StartsWith('$') && why.Contains(r.Where + ".", StringComparison.OrdinalIgnoreCase))) draft.Raise(outcome);
        else draft.Add(outcome, "", why);
    }

    private static Draft Of(Draft line, ProfileImportItem rows)
    {
        var draft = new Draft { Section = line.Section, Group = line.Group, Name = line.Name, Kind = line.Kind, Detail = line.Detail, Count = rows.Count };
        if (rows.Status is not (ProfileImportStatus.Skipped or ProfileImportStatus.YouDeleted or ProfileImportStatus.Clash or ProfileImportStatus.YouChanged))
            foreach (var (outcome, where, text) in line.Reasons) draft.Add(outcome, where, text);
        draft.Raise(rows.Outcome);
        foreach (var reason in rows.Reasons.Where(r => draft.Reasons.All(known => known.Text != r.Text))) draft.Add(reason.Outcome, reason.Where, reason.Text);
        return draft;
    }
}
