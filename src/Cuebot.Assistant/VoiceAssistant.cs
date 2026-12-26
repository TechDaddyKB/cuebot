using Cuebot.Core.Voice;
using Cuebot.Server.Mcp;

namespace Cuebot.Assistant;

/// <summary>
/// Answers questions asked out loud with the AI of the Assistant page, in a conversation of its own (<see cref="ScopedAssistant"/>).
/// It gets a short list of tools: without permission to act only ones that look something up, and never ones that return
/// links with a secret in them, because the answer may be heard on stream.
/// </summary>
public sealed class VoiceAssistant(AssistantService assistant, ScopedAssistant conversations) : IVoiceAssistant
{
    /// <summary>What a question may look up.</summary>
    internal static readonly string[] LookUp =
    [
        "get_status", "list_connections", "list_actions", "list_commands", "list_timers", "get_recent_chat", "find_viewers", "get_stream_totals",
        "list_stream_events", "get_history", "get_polls", "get_giveaway", "get_media_requests", "points_leaderboard", "get_user_points",
        "list_points_currencies", "list_quotes", "get_store", "list_queues",
    ];

    /// <summary>What it may also do when the streamer allows it. Nothing here deletes or changes how Cuebot is set up for good.</summary>
    internal static readonly string[] Act =
    [
        "run_action", "run_subactions", "list_subaction_types", "describe_subaction_type", "set_action_enabled", "set_timer_state",
        "send_chat_message", "start_poll", "end_poll", "start_prediction", "control_prediction", "start_giveaway", "control_giveaway",
        "control_media", "add_media_request", "control_speech", "control_queue", "control_alerts", "add_quote",
    ];

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(50);

    public async Task<VoiceAssistantStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var provider = await assistant.ResolveProviderAsync(ct).ConfigureAwait(false);
        if (provider is null) return new VoiceAssistantStatus(false, "No AI is set up yet.");
        var status = await assistant.SafeStatusAsync(provider, ct).ConfigureAwait(false);
        return new VoiceAssistantStatus(status.Ready, status.Ready ? provider.Name : $"{provider.Name}: {status.Message}");
    }

    public async Task<string> AskAsync(string question, bool mayAct, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken ct = default)
    {
        // One conversation per permission: turning acting off must also take the tools away.
        var conversation = conversations.For(mayAct ? "voice-act" : "voice", () => new McpScope(Tools(mayAct), AssistantPrompt.BuildForVoice(mayAct)),
            () => AssistantPrompt.BuildForVoice(mayAct));
        var before = conversation.Seq;
        if (conversation.Send(question) is { } problem) throw new InvalidOperationException(problem);
        var asked = new HashSet<int>();
        try
        {
            while (true)
            {
                var busy = conversation.Busy;   // read first: lines added after it are read in the next round
                foreach (var line in conversation.Since(before).Where(l => l is { Kind: "confirm", State: "waiting" } && asked.Add(l.Id)))
                    conversation.Answer(line.Id, await confirm(line.Text, ct).ConfigureAwait(false));
                if (!busy) break;
                await Task.Delay(Poll, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            conversation.Stop();
            throw;
        }
        var lines = conversation.Since(before);
        if (lines.LastOrDefault(l => l.Kind == "error") is { } error) throw new InvalidOperationException(error.Text);
        // The text after the last tool call: before it, AIs only say what they are about to look up.
        return lines.LastOrDefault(l => l.Kind == "assistant")?.Text.Trim() ?? "";
    }

    internal IReadOnlyList<McpTool> Tools(bool mayAct)
    {
        string[] names = mayAct ? [.. LookUp, .. Act] : LookUp;
        return [.. assistant.Servers.Mcp.Tools.Where(t => names.Contains(t.Name, StringComparer.Ordinal))];
    }
}
