namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>A voice this computer can speak with right now.</summary>
/// <param name="Language">Such as "pt-BR" or "zh"; empty when unknown.</param>
/// <param name="Gender">"Female", "Male" or empty when unknown.</param>
public sealed record ImportSpeechVoice(string Engine, string Id, string Name, string Language = "", string Gender = "", bool SystemDefault = false);

/// <summary>A voice on this computer the streamer can download. Cuebot only names it.</summary>
/// <param name="Megabytes">How much has to be downloaded.</param>
public sealed record ImportVoiceDownload(string Name, IReadOnlyList<string> Languages, int Megabytes);

/// <summary>What this computer can speak with. Making the list downloads nothing and asks no service.</summary>
public sealed record ImportVoiceList
{
    /// <summary>Free voices that need no account.</summary>
    public IReadOnlyList<ImportSpeechVoice> Local { get; init; } = [];

    /// <summary>Engines with an account whose key the streamer has entered in Cuebot.</summary>
    public IReadOnlyList<string> Ready { get; init; } = [];
    public IReadOnlyList<ImportVoiceDownload> Downloads { get; init; } = [];
    public static ImportVoiceList Empty { get; } = new();
}

/// <summary>The streamer's answers about speech.</summary>
/// <param name="LocalUntilKey">A voice on this computer speaks for a voice with an account until its key is entered.</param>
/// <param name="Meanings">For a service number that meant two things: the number and the name that was meant.</param>
public sealed record SpeechChoices(bool LocalUntilKey = false, IReadOnlyDictionary<long, string>? Meanings = null);
