using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;

namespace Cuebot.App.ViewModels.History;

/// <summary>One step in a preview's timeline (the same look as <see cref="RunStepRow"/>).</summary>
public sealed record PreviewStepRow(int Number, Guid StepId, Guid ActionId, int Depth, string Name, string Text, string Detail, string Problem, PreviewState State, bool MayRun)
{
    public Thickness Indent => new(Math.Min(Depth, 8) * 14, 0, 0, 0);
    public bool HasText => Text.Length > 0;
    public bool HasDetail => Detail.Length > 0;
    public bool HasProblem => Problem.Length > 0;
    public bool IsPlanned => State == PreviewState.Planned;
    public bool IsBad => State == PreviewState.WouldFail;
    public bool IsNotPreviewed => State == PreviewState.NotPreviewed;

    public string StateText => State switch
    {
        PreviewState.Planned => MayRun ? "Might do" : "Would do",
        PreviewState.NotPreviewed => "Not previewed",
        PreviewState.WouldFail => MayRun ? "Might fail" : "Would fail",
        PreviewState.Skipped => "Skipped",
        _ => MayRun ? "Might run" : "Would run",
    };

    public static PreviewStepRow From(PreviewStep s, Registry? registry)
    {
        var parts = new List<string>();
        if (s.Choice is { } choice) parts.Add(choice);
        if (s.Lane is { } lane) parts.Add($"lane {lane}");
        if (s.Branch is { } branch) parts.Add($"takes {branch}");
        if (s.Rounds is { } rounds) parts.Add(rounds);
        if (s.Note is { } note && s.State != PreviewState.WouldFail) parts.Add(note);
        return new PreviewStepRow(s.Number, s.StepId, s.ActionId, s.Depth, s.Name ?? registry?.GetSubAction(s.Type)?.DisplayName ?? s.Type,
            s.Text, string.Join(" · ", parts), s.State == PreviewState.WouldFail ? s.Note ?? "" : "", s.State, s.MayRun);
    }
}

/// <summary>A preview as a timeline ("Preview, nothing ran"). It is kept until closed and nowhere else.</summary>
public sealed partial class EffectPreviewViewModel(Registry? registry) : ObservableObject
{
    public const string Title = "Preview, nothing ran";

    private CancellationTokenSource? _running;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _problem = "";

    public string Heading => Title;

    public ObservableCollection<PreviewStepRow> Steps { get; } = [];

    /// <summary>Raised to show a step on the Actions page: the action and the step.</summary>
    public event Action<Guid, IReadOnlyList<Guid>>? OpenStepRequested;

    /// <summary>Makes and shows a preview, off the window's thread. Never throws.</summary>
    /// <param name="prepare">Takes the copies it works from (on this thread).</param>
    public async Task ShowAsync(Func<PreviewRequest> prepare, string? note = null)
    {
        Close();
        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        try
        {
            var request = prepare();
            var preview = await Task.Run(() => ActionPreviewer.Run(request, cancellation.Token));
            if (_running == cancellation) Show(preview, note);   // not closed, and no newer one asked for
        }
        catch (Exception ex)
        {
            if (_running != cancellation) return;
            Problem = $"The preview could not be made: {ex.Message}";
            IsOpen = true;
        }
        finally
        {
            if (_running == cancellation) _running = null;
        }
    }

    private void Show(ActionPreview preview, string? note)
    {
        Steps.Clear();
        foreach (var step in preview.Steps) Steps.Add(PreviewStepRow.From(step, registry));
        var parts = new List<string>();
        if (note is not null) parts.Add(note);
        if (preview.Steps.Count == 0) parts.Add("The action has no steps.");
        else parts.Add("It assumes that every step works. Other actions and what happens meanwhile are not followed.");
        if (preview.HasUnpreviewed) parts.Add("Some steps cannot be previewed. What they set is unavailable in the steps after them.");
        if (preview.GlobalsRead.Count > 0) parts.Add($"Global variables as they are now: {string.Join(", ", preview.GlobalsRead)}.");
        if (preview.Omitted > 0) parts.Add($"{preview.Omitted} more lines are left out. A preview lists {PreviewLimits.Steps}.");
        Summary = string.Join(" ", parts);
        Problem = preview.Problem ?? "";
        IsOpen = true;
    }

    [RelayCommand]
    public void Close()
    {
        _running?.Cancel();
        _running = null;
        IsOpen = false;
        Steps.Clear();
        Summary = "";
        Problem = "";
    }

    [RelayCommand]
    private void OpenStep(PreviewStepRow? row)
    {
        if (row is not null) OpenStepRequested?.Invoke(row.ActionId, [row.StepId]);
    }
}
