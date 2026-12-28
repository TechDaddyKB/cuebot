using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>One thing of the backup and why the import does this with it.</summary>
public sealed class MoveStatusItem(ProfileImportItem item, IReadOnlyList<string> why)
{
    public string Name { get; } = item.Count == 1 ? item.Name : $"{item.Name}: {item.Count.ToString("N0", CultureInfo.CurrentCulture)}";
    public string Kind => item.Kind;
    public string Why { get; } = string.Join(" ", why.Where(w => w.Length > 0));
    public bool HasWhy => Why.Length > 0;
    public string Spoken => $"{Name}, {Kind}. {Why}".TrimEnd();
}

/// <summary>What happens with some of the backup, and how much of it there is. It opens to show what.</summary>
public sealed class MoveStatusRow : MoveFoldRow
{
    public MoveStatusRow(string title, string about, IReadOnlyList<MoveStatusItem> items, long count)
    {
        (Title, About, Items, Count) = (title, about, items, N(count));
        ToggleCommand = new RelayCommand(() => IsOpen = !IsOpen);
    }

    public string Title { get; }
    public string About { get; }
    public string Count { get; }
    public IReadOnlyList<MoveStatusItem> Items { get; }
    public IRelayCommand ToggleCommand { get; }
    public override string Spoken => $"{Title}: {Count}. {About} {Fold}";

    private static readonly (ProfileImportStatus Status, string Title, string About)[] Kinds =
    [
        (ProfileImportStatus.New, "Comes in", "Not in your Cuebot yet."),
        (ProfileImportStatus.Changed, "Gets replaced", "The backup version replaces the one in Cuebot."),
        (ProfileImportStatus.YouChanged, "Stays as you made it", "You changed it in Cuebot, so the backup does not replace it."),
        (ProfileImportStatus.YouDeleted, "Stays away", "You deleted it in Cuebot, so it does not come back."),
        (ProfileImportStatus.Clash, "Cuebot has its own", "What you already have in its place stays."),
        (ProfileImportStatus.Inside, "Part of other items", "It comes in with what uses it and has no entry of its own."),
        (ProfileImportStatus.Waiting, "Waits", "It waits in Cuebot until it is clear who these viewers are."),
        (ProfileImportStatus.Skipped, "Does not come in", "Open it to see why."),
        (ProfileImportStatus.Unchanged, "Already the same", "Nothing to do."),
    ];

    /// <summary>What an import would do with everything in the backup.</summary>
    public static IReadOnlyList<MoveStatusRow> Of(ProfileImportPlan plan) =>
        [.. from kind in Kinds
            let items = plan.Items.Where(i => i.Status == kind.Status).ToList()
            where items.Count > 0
            select new MoveStatusRow(kind.Title, kind.About, [.. items.Select(i => new MoveStatusItem(i, [i.Why]))], items.Sum(i => i.Count))];

    /// <summary>The same afterwards, with what stays off and what could not be translated.</summary>
    public static IReadOnlyList<MoveStatusRow> After(ProfileImportPlan plan)
    {
        var came = plan.Items.Where(i => i.IsWritten).ToList();
        var off = came.Where(i => i.KeptOff.Count > 0).ToList();
        var parts = came.Where(i => i.Placeholders.Count > 0 || i.Notes.Count > 0).ToList();
        var left = plan.Items.Where(i => i.Status is ProfileImportStatus.YouChanged or ProfileImportStatus.YouDeleted or ProfileImportStatus.Clash or ProfileImportStatus.Skipped).ToList();
        return
        [.. new[]
        {
            Row("Came in", "Everything that can start by itself is switched off until you have read it.", came, _ => []),
            Row("Has to stay off for now", "Open it to see what is missing.", off, i => i.KeptOff),
            Row("Works a little differently", "Some of it was left out, or is not exactly as before.", parts, i => [.. i.Placeholders.Select(p => $"Not translated: {p}"), .. i.Notes]),
            Row("Did not come in", "Open it to see why.", left, i => [i.Why]),
        }.OfType<MoveStatusRow>()];

        static MoveStatusRow? Row(string title, string about, List<ProfileImportItem> items, Func<ProfileImportItem, IReadOnlyList<string>> why) =>
            items.Count == 0 ? null : new(title, about, [.. items.Select(i => new MoveStatusItem(i, why(i)))], items.Sum(i => i.Count));
    }
}
