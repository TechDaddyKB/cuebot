using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>All viewers as one item of the import, counted in the plan by what becomes of them and never named.</summary>
internal sealed class ViewerImport(ImportedViewers viewers) : IProfileImportPart
{
    /// <summary>Stands for all viewers in the choices of the streamer (<see cref="ProfileImportOptions.Leave"/>).</summary>
    public static readonly SourceId All = new(SourceSection.Viewers, "");
    private const string Role = "viewers";

    public int Order => 50;

    public void Plan(ProfileImportBuilder builder)
    {
        var source = builder.Source;
        if (source.Viewers.Count + source.PendingViewers.Count == 0) return;
        builder.ReplaceLines(SourceSection.Viewers);
        builder.ReplaceLines(SourceSection.PendingViewers);
        var item = builder.Item(All);
        (item.IsListed, item.AsksWithoutDate) = (false, true);

        // There is one starting balance and waiting list per Cuebot profile. A different
        // source cannot reuse either, even when it happens to use the same viewer ids.
        if (viewers.State.Token is not null && !builder.IsKnown(All, Role) && viewers.Switched is null)
        {
            const string why = "These viewers belong to a different source profile. Import that backup in a separate Cuebot profile.";
            item.Clash(why);
            builder.Counts.Add(new(All, All, "Viewers", MoveGroup.Viewers, "Viewers", new(MoveOutcome.NeedsYou, "", why),
                source.Viewers.Count + source.PendingViewers.Count, ProfileImportStatus.Clash, why));
            return;
        }
        var people = ViewerPeople.Of(source, cancel: builder.Cancel);
        var columns = people.Currencies.Select(c => builder.Currencies.GetValueOrDefault(c.OwnId) switch
        {
            { Variable: not null, Rules.Imported: { } imported } known => new ViewerColumn(imported.Id, known.Name, ""),
            { Problem: { } problem } known => new ViewerColumn(null, known.Name, problem),
            _ => new ViewerColumn(null, MoveTexts.Line(c.Name), "Its currency does not come over."),
        }).ToArray();
        var notNumbers = source.Report.Problems.Where(p => p.Code == SourceProblemCode.BadNumber && p.Section is SourceSection.Viewers or SourceSection.PendingViewers).Sum(p => p.Count);
        var prepared = viewers.Prepare(people, columns, !builder.Options.LeaveViewerNotes, notNumbers, builder.Cancel);
        item.Put(ImportedViewers.Id, Role, prepared.Token, ImportedViewers.Key);
        if (viewers.Switched is not null) item.Skip("You have switched to Cuebot, so its own numbers count now.");
        builder.Viewers = prepared;

        Lines(builder, prepared);
    }

    private static void Lines(ProfileImportBuilder builder, PreparedViewers prepared)
    {
        foreach (var pending in new[] { false, true })
        {
            var (section, group) = pending ? (SourceSection.PendingViewers, MoveGroup.WaitingViewers) : (SourceSection.Viewers, MoveGroup.Viewers);
            var rows = prepared.Decisions.GroupBy(d => (d.Person.Kind, d.Fate, Why: d.Fate == ViewerFate.Waits ? ImportedViewers.WhyWaiting(d.Reason) : d.Why))
                .Select(g => (g.Key, Count: g.Sum(d => (long)(pending ? d.Person.PendingRows : d.Person.Rows - d.Person.PendingRows))))
                .Where(g => g.Count > 0).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Fate).ThenBy(g => g.Key.Why, StringComparer.Ordinal);
            foreach (var ((kind, fate, why), count) in rows)
            {
                var (name, outcome, text) = ViewerPeople.Line(kind);
                builder.Counts.Add(new(All, new(section, ""), name, group, MoveTexts.Title(section), new(outcome, "", text), count,
                    fate switch { ViewerFate.Waits => ProfileImportStatus.Waiting, ViewerFate.LeftOut => ProfileImportStatus.Skipped, _ => null }, why));
            }
        }
    }

    /// <summary>When the whole viewer import stays out, report no writes or new waiting entries.</summary>
    internal static ViewerImportPreview Skipped(ViewerImportPreview preview, string why)
    {
        ViewerImportSum Skip(ViewerImportSum sum) => new(sum.Name, sum.Source, 0, 0,
            sum.Written + sum.Waiting == 0 ? sum.LeftOut : [.. sum.LeftOut, new(why, sum.IncludedCount, sum.Written + sum.Waiting)]);
        return new()
        {
            Entries = preview.Entries, LeftOut = [new(why, preview.Entries)], NotNumbers = preview.NotNumbers,
            Points = [.. preview.Points.Select(Skip)], Minutes = Skip(preview.Minutes), Strikes = Skip(preview.Strikes),
        };
    }

    internal static void Tasks(ProfileImportBuilder builder, ViewerImportPreview preview)
    {
        if (preview.StrikesWritten + preview.StrikesKept + preview.StrikesWaiting > 0)
            builder.Tasks.Add(new(MoveTaskKind.Review, FormattableString.Invariant($"Check viewer strikes in Auto-moderation. Accounts to update: {preview.StrikesWritten}. Kept as you set them: {preview.StrikesKept}. Still waiting: {preview.StrikesWaiting}."), []));
        if (preview.YouTubeToCheck > 0)
            builder.Tasks.Add(new(MoveTaskKind.Review, "Sign in to YouTube and leave Cuebot open now and then. It asks YouTube about your YouTube viewers, up to 3,000 a day, and gives each of them their points and watch time after that.", []));
        if (preview.Waiting.Any(w => w.Why == ImportedViewers.WhyWaiting(ViewerWaitReason.NameOnly) || w.Why == ImportedViewers.WhyWaiting(ViewerWaitReason.Unclear)))
            builder.Tasks.Add(new(MoveTaskKind.Look, "Some viewers wait because Cuebot cannot tell who they are. When one of them asks for their points, say in the waiting list which account is theirs.", []));
        if (preview.Notes > 0) builder.Tasks.Add(new(MoveTaskKind.Look, "Your notes about viewers are on the Users page. Click a viewer to read them. Only you see them.", []));
    }
}
