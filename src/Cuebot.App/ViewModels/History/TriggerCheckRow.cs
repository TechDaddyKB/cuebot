using System.Collections.ObjectModel;
using Cuebot.Core.Actions;

namespace Cuebot.App.ViewModels.History;

/// <summary>One line of an explanation: a trigger's name, or a check with its result.</summary>
public sealed record TriggerCheckRow(string Text, bool? Passed, bool IsTitle)
{
    public bool IsGood => Passed == true && !IsTitle;
    public bool IsBad => Passed == false && !IsTitle;
    public string Mark => IsTitle ? "" : Passed switch { true => "✓", false => "✗", _ => "·" };

    /// <summary>Lists an explanation and returns its verdict. With one trigger its name is left out.</summary>
    public static string Fill(ObservableCollection<TriggerCheckRow> rows, ActionExplanation explanation)
    {
        rows.Clear();
        foreach (var trigger in explanation.Triggers)
        {
            if (explanation.Triggers.Count > 1) rows.Add(new TriggerCheckRow(trigger.Title, null, true));
            foreach (var check in trigger.Checks) rows.Add(new TriggerCheckRow(check.Text, check.Passed, false));
        }
        foreach (var note in explanation.Notes) rows.Add(new TriggerCheckRow(note.Text, note.Passed, false));
        return explanation.Error is { } error ? $"The check failed: {error}"
            : explanation.WouldRun ? "It would run." : "It would not run.";
    }
}
