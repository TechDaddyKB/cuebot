using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>One line of the report. All of them are in one virtualised list, so its length does not matter.</summary>
public abstract class MoveRow : ObservableObject
{
    /// <summary>The whole line in words, for a screen reader.</summary>
    public abstract string Spoken { get; }

    protected static string N(long number) => number.ToString("N0", CultureInfo.CurrentCulture);
}

public sealed class MoveHeadingRow(string text) : MoveRow
{
    public string Text => text;
    public override string Spoken => text;
}

public sealed class MoveTextRow(string text, bool isWarning = false) : MoveRow
{
    public string Text => text;
    public bool IsWarning => isWarning;
    public override string Spoken => text;
}

/// <summary>One voice of the other bot, what speaks instead, and a button to hear it.</summary>
public sealed class MoveVoiceRow(MoveVoice voice, Func<ImportedVoice, Task> listen) : MoveRow
{
    public string Text { get; } = MoveReportText.Voice(voice);
    public string Notes { get; } = string.Join(" ", voice.Notes);
    public bool HasNotes => Notes.Length > 0;
    public bool CanListen => voice.Sample is not null;
    public string ListenSpoken => $"Listen to the voice for {voice.Source}";
    public IAsyncRelayCommand ListenCommand { get; } = new AsyncRelayCommand(() => voice.Sample is { } sample ? listen(sample) : Task.CompletedTask);
    public override string Spoken => $"{Text} {Notes}".TrimEnd();
}

/// <summary>One big number. Pressing it shows only these.</summary>
public sealed class MoveNumberViewModel(MoveOutcome outcome, long count, Action<MoveOutcome> show)
{
    public string Count { get; } = count.ToString("N0", CultureInfo.CurrentCulture);
    public string Title => MoveTexts.Title(outcome);
    public string Tip => MoveTexts.Explain(outcome) + " Press to show only these.";
    public string Spoken => $"{Count} commands: {Title}";
    public IRelayCommand ShowCommand { get; } = new RelayCommand(() => show(outcome));
}

/// <summary>The headline and the big numbers.</summary>
public sealed class MoveTopRow(MoveReport report, Action<MoveOutcome> show) : MoveRow
{
    public string Headline => MoveTexts.Headline;
    public string NotYet => MoveTexts.NotYet;
    public string Source { get; } = string.Join(" · ", new[]
    {
        report.ProfileName, report.Saved is { } saved ? "Backup from " + saved.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "",
    }.Where(t => t.Length > 0));
    public string NumbersTitle { get; } = $"Your commands, timers and events: {N(report.Commands())}";
    public string Privacy => report.PrivacyNotice;
    public IReadOnlyList<MoveNumberViewModel> Numbers { get; } =
        [.. Enum.GetValues<MoveOutcome>().Select(o => (Outcome: o, Count: report.Commands(o))).Where(n => n.Count > 0).Select(n => new MoveNumberViewModel(n.Outcome, n.Count, show))];
    public override string Spoken => $"{Headline} {NotYet} {NumbersTitle}. {string.Join(", ", Numbers.Select(n => $"{n.Count} {n.Title}"))}. {Privacy}";
}

/// <summary>A line that opens to show more.</summary>
public abstract class MoveFoldRow : MoveRow
{
    private bool _isOpen;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (!SetProperty(ref _isOpen, value)) return;
            OnPropertyChanged(nameof(Arrow));
            OnPropertyChanged(nameof(ShowsFor));
            OnPropertyChanged(nameof(Spoken));
        }
    }

    public string Arrow => IsOpen ? "▾" : "▸";

    /// <summary>The short line that the open one replaces.</summary>
    public virtual bool ShowsFor => false;
    protected string Fold => IsOpen ? "open" : "closed";
}

public sealed class MoveTaskRow(MoveTask task, bool startsKind) : MoveFoldRow
{
    private const int Most = 200;

    public string Text => task.Text;
    public string Kind => MoveTexts.Title(task.Kind);

    /// <summary>The first of its kind: the kind stands above it once.</summary>
    public bool StartsKind => startsKind;
    public bool CanOpen => task.Items.Count > 0;
    public string For { get; } = task.Items.Count switch { 0 => "", 1 => "For " + task.Items[0], var n => $"For {N(n)} items" };
    public override bool ShowsFor => CanOpen && !IsOpen;
    public string Items { get; } = string.Join(", ", task.Items.Take(Most)) + (task.Items.Count > Most ? $" and {N(task.Items.Count - Most)} more. The saved report lists all of them." : "");
    public override string Spoken => $"{Kind}: {Text} {For}{(CanOpen ? $", {Fold}" : "")}{(IsOpen ? ": " + Items : "")}";
}

/// <summary>A section with its items, which the list shows below it while it is open.</summary>
public sealed class MoveGroupRow : MoveFoldRow
{
    public MoveGroupRow(MoveGroup group, IReadOnlyList<MoveItemRow> items)
    {
        (Group, Items) = (group, items);
        Title = MoveTexts.Title(group);
        Count = N(items.Sum(i => i.Item.Count));
        Detail = string.Join(" · ", items.GroupBy(i => i.Item.Outcome).OrderBy(g => g.Key).Select(g => $"{MoveTexts.Title(group, g.Key)}: {N(g.Sum(i => i.Item.Count))}"));
    }

    public MoveGroup Group { get; }
    public IReadOnlyList<MoveItemRow> Items { get; }
    public string Title { get; }
    public string Count { get; }
    public string Detail { get; }
    public override string Spoken => $"{Title}: {Count}. {Detail}, {Fold}";
}

public sealed class MoveItemRow(MoveItem item) : MoveFoldRow
{
    public MoveItem Item => item;
    public string Name { get; } = item.Count == 1 ? item.Name : $"{item.Name}: {N(item.Count)}";
    public string StateText => MoveTexts.Title(item.Group, item.Outcome);
    public string About { get; } = item.Detail.Length > 0 ? $"{item.Kind} · {item.Detail}" : item.Kind;
    public bool CanOpen => item.Reasons.Count > 0;
    public IReadOnlyList<string> Reasons { get; } = [.. item.Reasons.Select(MoveReportText.Reason)];
    public bool IsGood => item.Outcome is MoveOutcome.Ready or MoveOutcome.Differs;
    public bool IsBad => item.Outcome is MoveOutcome.StaysOff or MoveOutcome.NotRead;
    public bool IsWaiting => !IsGood && !IsBad;
    public override string Spoken => $"{Name}, {About}. {StateText}{(CanOpen ? $", {Fold}" : "")}{(IsOpen ? ". " + string.Join(" ", Reasons) : "")}";

    public bool Matches(string search)
    {
        return Has(item.Name) || Has(item.Kind) || Has(item.Detail) || Has(StateText) || item.Reasons.Any(r => Has(r.Text) || Has(r.Where)) || item.TextCodes.Any(c => Has("$" + c.Name));

        bool Has(string text) => text.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
}
