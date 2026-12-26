using System.Text.Json.Nodes;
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

    /// <summary>
    /// Tools whose answers hold only what the streamer wrote. Any other one may bring in words of a viewer (chat, names, quotes,
    /// what an action was given), and those words may try to give the AI orders. So look at what a tool returns before adding it
    /// here: only saved settings and counts belong, not get_store (what viewers typed) or the
    /// connections (messages from other services).
    /// </summary>
    internal static readonly string[] OwnWordsOnly =
    [
        "list_actions", "list_commands", "list_timers", "list_points_currencies", "list_queues", "list_subaction_types", "describe_subaction_type",
        "set_action_enabled", "set_timer_state", "control_queue", "control_alerts",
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
        var tools = assistant.Servers.Mcp.Tools.Where(t => names.Contains(t.Name, StringComparer.Ordinal));
        return mayAct ? AskAfterViewersWords(tools) : [.. tools];
    }

    /// <summary>
    /// Once the conversation has read something a viewer may have written, every tool that acts asks the streamer first: the
    /// order may be the viewer's. One call to this belongs to one conversation, because what was read stays in it.
    /// </summary>
    internal static IReadOnlyList<McpTool> AskAfterViewersWords(IEnumerable<McpTool> tools)
    {
        var read = false;
        return [.. tools.Select(tool =>
        {
            var guarded = tool;
            if (!OwnWordsOnly.Contains(tool.Name, StringComparer.Ordinal))
            {
                guarded = guarded with
                {
                    Invoke = (args, ct) =>
                    {
                        Volatile.Write(ref read, true);   // before the answer is there: tools may be called side by side
                        return tool.Invoke(args, ct);
                    },
                };
            }
            if (!tool.Hints.ReadOnly)
                guarded = guarded with { Confirmation = args => tool.Confirmation?.Invoke(args) ?? (Volatile.Read(ref read) ? Describe(tool, args) : null) };
            return guarded;
        })];
    }

    /// <summary>"Run action: action Hug", in words that can be read out.</summary>
    private static string Describe(McpTool tool, JsonObject args)
    {
        var what = string.Join(", ", args.Where(a => a.Value is not null).Select(a => $"{a.Key} {a.Value}"));
        return what.Length == 0 ? tool.Title : $"{tool.Title}: {what}";
    }
}
