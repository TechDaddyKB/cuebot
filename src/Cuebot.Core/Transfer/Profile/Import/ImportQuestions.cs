using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>How old the source is, next to the last one used.</summary>
public enum ImportSourceAge
{
    /// <summary>Newer, just as old, or the first one.</summary>
    Newer,
    Older,

    /// <summary>The file does not say when it was made, and an import was made before.</summary>
    Unknown,
}

/// <summary>A speech service number that meant two things.</summary>
/// <param name="Meanings">What to answer (<see cref="SpeechChoices.Meanings"/>), and its name for the streamer.</param>
public sealed record UnclearSpeechService(long Number, IReadOnlyList<(string Value, string Title)> Meanings, int Steps);

/// <summary>What an import has to ask the streamer, as far as the source needs it. Nothing is asked twice, and every question has a safe answer.</summary>
public sealed record ImportQuestions
{
    /// <summary>Services with an account whose key is not in Cuebot yet, while <see cref="LocalVoice"/> could speak until it is.</summary>
    public IReadOnlyList<string> VoicesWithoutKey { get; init; } = [];

    /// <summary>The voice of this computer that would speak instead, for example.</summary>
    public string LocalVoice { get; init; } = "";
    public IReadOnlyList<UnclearSpeechService> UnclearSpeech { get; init; } = [];

    /// <summary>People the streamer wrote a note or a title about.</summary>
    public int ViewerNotes { get; init; }

    /// <summary>Quotes whose date could be day-month or month-day.</summary>
    public int UnclearQuoteDates { get; init; }

    /// <summary>One of those dates as it was saved.</summary>
    public string QuoteDateSample { get; init; } = "";

    /// <summary>Counters that write a text file.</summary>
    public int CounterFiles { get; init; }

    /// <summary>Where those files go when the streamer does not choose; empty when this computer has no such folder.</summary>
    public string CounterFolder { get; init; } = "";
    public ImportSourceAge Age { get; init; }

    internal static ImportQuestions Of(SourceProfile source, VoiceNames? voices, SpeechChoices choices, ImportSourceAge age, IReadOnlySet<SourceId> planned, CancellationToken cancel)
    {
        var unclear = new SortedDictionary<long, (SourceChoice Choice, int Steps)>();
        var noKey = new SortedSet<string>(StringComparer.Ordinal);
        var local = "";
        if (voices is not null)
        {
            var names = new VoiceNames(source.Info.Id, voices.Voices);
            foreach (var step in source.Commands.SelectMany(c => c.AllSteps()).Where(s => s.IsKnown && s.Kind == "TextToSpeechActionModel" && AudioSteps.Problem(s) is null))
            {
                cancel.ThrowIfCancellationRequested();
                if (SpeechPlan.For(step, names, new()).Question.Length > 0 && step.Fields.Choice("ProviderType") is { } choice)
                    unclear[choice.Number] = (choice, unclear.GetValueOrDefault(choice.Number).Steps + 1);
                if (SpeechPlan.For(step, names, choices with { LocalUntilKey = false }) is not { CouldSpeak.Length: > 0 } plan) continue;
                noKey.Add(plan.Service);
                if (local.Length == 0) local = plan.CouldSpeak;
            }
        }
        var dates = source.Quotes.Where(q => q.DateStatus == SourceDateStatus.Unclear && planned.Contains(q.Id)).ToList();
        return new()
        {
            VoicesWithoutKey = [.. noKey], LocalVoice = local,
            UnclearSpeech = [.. unclear.Select(u => new UnclearSpeechService(u.Key, [.. u.Value.Choice.Meanings.Select(m => (m, SpeechPlan.TitleOf(m)))], u.Value.Steps))],
            ViewerNotes = source.Viewers.Count + source.PendingViewers.Count == 0 ? 0 : ViewerPeople.Of(source, cancel: cancel).People.Count(p => p.Note is not null || p.Title is not null),
            UnclearQuoteDates = dates.Count, QuoteDateSample = dates.Count == 0 ? "" : Reports.MoveTexts.Line(dates[0].DateText, 40),
            CounterFiles = source.Counters.Count(c => c.SaveToFile), CounterFolder = CounterImport.DefaultFolder(), Age = age,
        };
    }
}
