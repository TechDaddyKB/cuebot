namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>A voice this computer can speak with right now.</summary>
/// <param name="Language">Such as "pt-BR" or "zh"; empty when unknown.</param>
/// <param name="Gender">"Female", "Male" or empty when unknown.</param>
public sealed record ImportSpeechVoice(string Engine, string Id, string Name, string Language = "", string Gender = "", bool SystemDefault = false);

/// <summary>A voice on this computer the streamer can download. Cuebot only names it.</summary>
/// <param name="Megabytes">How much has to be downloaded.</param>
public sealed record ImportVoiceDownload(string Name, IReadOnlyList<string> Languages, int Megabytes);

/// <summary>An alias already on this computer, with its original id even after a rename.</summary>
public sealed record ExistingVoiceAlias(Guid? ImportId, string Name, string Engine, string Voice);

/// <summary>What this computer can speak with. Making the list downloads nothing and asks no service.</summary>
public sealed record ImportVoiceList
{
    /// <summary>Free voices that need no account.</summary>
    public IReadOnlyList<ImportSpeechVoice> Local { get; init; } = [];

    public IReadOnlyList<ExistingVoiceAlias> Aliases { get; init; } = [];
    public string DefaultAlias { get; init; } = "";
    public IReadOnlyList<(string Id, string Name)>? Devices { get; init; }

    // Windows also lists online voices, and a blank name would follow a later change of system default.
    public static bool IsLocalVoice(string engine, string id) => !string.IsNullOrWhiteSpace(id) && engine switch
    {
        "windows" => !id.Contains("Online", StringComparison.OrdinalIgnoreCase),
        "kokoro" or "piper" or "kitten" or "matcha" or "espeak" => true,
        _ => false,
    };

    /// <summary>Engines with an account whose key the streamer has entered in Cuebot.</summary>
    public IReadOnlyList<string> Ready { get; init; } = [];
    public IReadOnlyList<ImportVoiceDownload> Downloads { get; init; } = [];
    public static ImportVoiceList Empty { get; } = new();
}

/// <summary>The streamer's answers about speech.</summary>
/// <param name="LocalUntilKey">A voice on this computer speaks for a voice with an account until its key is entered.</param>
/// <param name="Meanings">For a service number that meant two things: the number and the name that was meant.</param>
public sealed record SpeechChoices(bool LocalUntilKey = false, IReadOnlyDictionary<long, string>? Meanings = null);
