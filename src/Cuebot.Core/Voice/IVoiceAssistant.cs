namespace Cuebot.Core.Voice;

/// <summary>Whether questions asked out loud can be answered by an AI, and which one or why not.</summary>
public sealed record VoiceAssistantStatus(bool Ready, string Message);

/// <summary>What the streamer said to Cuebot, answered by the AI set up on the Assistant page.</summary>
public interface IVoiceAssistant
{
    Task<VoiceAssistantStatus> GetStatusAsync(CancellationToken ct = default);

    /// <summary>
    /// The answer, as plain text to read aloud ("" when the AI had nothing to say). Questions continue one conversation.
    /// Throws <see cref="InvalidOperationException"/> with a readable message when there is no answer.
    /// </summary>
    /// <param name="mayAct">False: it can only look things up in Cuebot. True: it can also run and change things.</param>
    /// <param name="confirm">Asks the streamer before something that needs their yes (what it will do) and answers it.</param>
    Task<string> AskAsync(string question, bool mayAct, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken ct = default);
}
