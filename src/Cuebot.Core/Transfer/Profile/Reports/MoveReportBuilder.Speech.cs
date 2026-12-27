using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Speech steps, judged by the rule the import follows (<see cref="SpeechPlan"/>).</summary>
public sealed partial class MoveReportBuilder
{
    private const string SpeechStep = "TextToSpeechActionModel";

    private readonly SpeechChoices _speech;
    private readonly VoiceNames? _voiceNames;

    /// <summary>Judges a speech step. False when the destination list has to do it.</summary>
    private bool Speech(Draft draft, SourceStep step, string where)
    {
        if (_voiceNames is null || !step.IsKnown || step.Kind != SpeechStep) return false;
        foreach (var entry in _steps.Find(step)) CountKind(entry);
        // A step no voice can help, such as one with a random voice: the caller says why.
        if (PlanFor(step) is not { } plan) return true;

        if (plan.Question.Length > 0)
        {
            draft.Add(MoveOutcome.NeedsYou, where, plan.Question);
            _tasks.Add(MoveTaskKind.Question, plan.Question, draft.Name);
            return true;
        }
        // A service the other bot no longer spoke with asks for nothing until the streamer switches the step on.
        if (plan.Key.Length > 0 && !plan.Silent) _tasks.Add(MoveTaskKind.EnterKey, $"Enter your {plan.Key} key or password again.", draft.Name);
        if (plan.Voice is null)
        {
            draft.Add(MoveOutcome.NeedsYou, where, plan.Problem);
            return true;
        }
        if (plan.UsesDevice && NoOutput(step))
            draft.Add(MoveOutcome.NeedsYou, where, Import.AudioSteps.MissingDevice);
        if (plan.KeepOff.Length > 0) draft.Add(MoveOutcome.NeedsYou, where, plan.KeepOff);
        foreach (var note in plan.Notes) draft.Add(MoveOutcome.Differs, where, note);
        // The very same voice with the very same settings needs no words.
        if (plan.Unchanged) draft.Raise(MoveOutcome.Ready);
        else draft.Add(MoveOutcome.Differs, where, plan.Description);
        return true;
    }

    /// <summary>The step names an audio output that is not on this computer, or more than one with that name.</summary>
    private bool NoOutput(SourceStep step)
    {
        var device = step.Fields.Text("OutputDevice");
        if (string.IsNullOrWhiteSpace(device)) device = _profile.Settings.Text("DefaultAudioOutput");
        return !string.IsNullOrWhiteSpace(device) && _voiceNames?.Voices.Devices is { } devices && Import.AudioSteps.MatchDevice(device, devices) is null;
    }

    private SpeechPlan? PlanFor(SourceStep step) =>
        _voiceNames is not null && step.IsKnown && step.Kind == SpeechStep && Import.AudioSteps.Problem(step) is null ? SpeechPlan.For(step, _voiceNames, _speech) : null;

    /// <summary>One line for each voice alias, or for each reason there is none, with every step that uses it.</summary>
    private IReadOnlyList<MoveVoice> SpokenVoices()
    {
        if (_voiceNames is null) return [];
        var rows = new List<(SpeechPlan First, List<string> Notes, long Steps)>();
        var byKey = new Dictionary<(string, string), int>();

        void Walk(IReadOnlyList<SourceStep> steps)
        {
            foreach (var step in steps)
            {
                Walk(step.Children);
                if (PlanFor(step) is not { } plan) continue;
                var key = plan.Voice is null ? (plan.SourceVoice, plan.Service + plan.Problem) : (plan.Alias.ToUpperInvariant(), "");
                if (!byKey.TryGetValue(key, out var at))
                {
                    byKey[key] = at = rows.Count;
                    rows.Add((plan, [], 0));
                }
                var row = rows[at];
                foreach (var note in plan.Notes.Prepend(plan.Voice is null ? plan.Problem : plan.KeepOff))
                    if (note.Length > 0 && !row.Notes.Contains(note)) row.Notes.Add(note);
                rows[at] = (row.First, row.Notes, row.Steps + 1);
            }
        }

        void Visit(SourceCommand command)
        {
            _cancel.ThrowIfCancellationRequested();
            Walk(command.Steps);
            foreach (var inner in command.Inner()) Visit(inner);
        }

        foreach (var command in _profile.Commands) Visit(command);
        return [.. rows.Select(r => new MoveVoice(r.First.SourceVoice, r.First.Service, r.First.Speaks, r.First.Voice is null ? "" : r.First.Alias, r.Steps, r.Notes, r.First.Sample))];
    }
}
