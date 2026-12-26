namespace Cuebot.VoiceControl.Wake;

/// <summary>Voice Control → Wake word (part of voicecontrol.json).</summary>
public sealed class WakeWordSettings
{
    public const string DefaultPhrases = "Hey Cuebot, OK Cuebot";

    public bool Enabled { get; set; }

    /// <summary>What to say first, separated by commas; each one works.</summary>
    public string Phrases { get; set; } = DefaultPhrases;

    /// <summary>After the wake word alone: how long the next sentence still counts as the request.</summary>
    public int ListenSeconds { get; set; } = 8;

    /// <summary>What Cuebot says when it hears only the wake word; empty = nothing.</summary>
    public string Acknowledge { get; set; } = "Yes?";

    /// <summary>The streamer's own voice commands also need the wake word first.</summary>
    public bool RequiredForCommands { get; set; }

    /// <summary>A wake word heard while Cuebot speaks is not the streamer: the microphone picks up the speakers.</summary>
    public bool IgnoreWhileSpeaking { get; set; } = true;

    /// <summary>Requests nothing else knows go to the AI of the Assistant page.</summary>
    public bool AskAssistant { get; set; } = true;

    /// <summary>The AI may also run and change things; it asks out loud first where the Assistant page shows Approve.</summary>
    public bool AssistantMayAct { get; set; }

    /// <summary>Read answers aloud.</summary>
    public bool Speak { get; set; } = true;

    /// <summary>Also say so when something was done ("Recording.").</summary>
    public bool SpeakWhenDone { get; set; } = true;

    /// <summary>Voice alias for answers; empty = the default voice.</summary>
    public string VoiceAlias { get; set; } = "";

    /// <summary>Changed built-in functions by id (see <see cref="VoiceFunctions"/>); the others are on, with their own phrases.</summary>
    public Dictionary<string, VoiceFunctionSettings> Functions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal IReadOnlyList<string> PhraseList => Split(Phrases);

    internal static IReadOnlyList<string> Split(string? list) =>
        (list ?? "").Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal void Normalize()
    {
        if (PhraseList.Count == 0) Phrases = DefaultPhrases;
        ListenSeconds = Math.Clamp(ListenSeconds, 3, 60);
        Acknowledge ??= "";
        VoiceAlias ??= "";
        // Read from the file, the dictionary compares letter case.
        Functions = new Dictionary<string, VoiceFunctionSettings>(Functions ?? [], StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>What the streamer changed about one built-in function.</summary>
public sealed class VoiceFunctionSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>What to say, separated by commas; empty = the function's own phrases.</summary>
    public string Phrases { get; set; } = "";
}
