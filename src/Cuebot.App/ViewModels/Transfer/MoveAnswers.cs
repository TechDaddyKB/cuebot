using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>
/// import-answers.json: what the streamer answered at the last import, so that a newer backup is read the same way. Without
/// them the next import would undo what an answer did.
/// </summary>
public sealed class MoveAnswers
{
    public bool LocalVoices { get; set; }

    /// <summary>What an unclear speech service number meant.</summary>
    public Dictionary<long, string> SpeechServices { get; set; } = [];
    public SourceDateOrder QuoteDates { get; set; }
    public bool LeaveViewerNotes { get; set; }

    /// <summary>Null for the folder Cuebot suggests.</summary>
    public string? CounterFolder { get; set; }

    internal ProfileImportOptions Options(bool useOlder) => new()
    {
        Speech = new(LocalVoices, new Dictionary<long, string>(SpeechServices)), QuoteDates = QuoteDates, LeaveViewerNotes = LeaveViewerNotes, CounterFolder = CounterFolder, UseOlderBackup = useOlder,
    };

    internal MoveAnswers Copy() => new()
    {
        LocalVoices = LocalVoices, SpeechServices = new(SpeechServices ?? []), QuoteDates = QuoteDates, LeaveViewerNotes = LeaveViewerNotes, CounterFolder = CounterFolder,
    };
}
