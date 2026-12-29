using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer;

/// <summary>
/// Which imported actions the user should read before switching them on: those with steps that run code or programs,
/// press keys, write files, make web requests, control another Cuebot or send raw requests to another app; those that
/// read files or the clipboard when something in the import can send them away; and those that run or switch on such an
/// action. Running an action works while it is
/// switched off, so an action that runs one counts the same as the one it runs.
/// </summary>
internal static class ImportReview
{
    private static readonly HashSet<string> Reaches = new(StringComparer.OrdinalIgnoreCase)
        { "core.runAction", "core.setActionState", "core.setActionGroupState" };

    /// <summary>Action → why it needs a review; actions without a reason are left out. Switched-off steps count too.</summary>
    public static Dictionary<ActionDefinition, string> Reasons(IReadOnlyList<ActionDefinition> actions, PayloadKind source = PayloadKind.Cuebot)
    {
        var reasons = new Dictionary<ActionDefinition, string>(ReferenceEqualityComparer.Instance);
        // What one action reads, another can send: variables are shared.
        var sends = actions.Any(a => TransferReferences.Walk(a.SubActions).Any(s => Sends(s.Type)));
        foreach (var action in actions)
            if (OwnReason(action, sends, source) is { } reason) reasons[action] = reason;
        if (reasons.Count == 0) return reasons;

        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var action in actions)
            {
                if (reasons.ContainsKey(action)) continue;
                if (TransferReferences.Walk(action.SubActions).Any(s => Reaches.Contains(s.Type) && MayReach(s, actions, reasons)))
                {
                    reasons[action] = "Runs or switches on an imported action that needs a review.";
                    changed = true;
                }
            }
        }
        return reasons;
    }

    /// <summary>Steps that send another app whatever request they hold; also listed under "What it needs" (<see cref="DependencyBindings"/>).</summary>
    internal static readonly IReadOnlySet<string> RawRequests = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "obs.rawRequest", "obs.rawBatch", "obs.callVendorRequest", "slobs.raw", "vtubestudio.rawRequest", "meldstudio.sendCommand", "goxlr.sendCommand",
    };

    /// <summary>Steps that read what is private: files, the clipboard, the stream key.</summary>
    private static readonly HashSet<string> Reads = new(StringComparer.OrdinalIgnoreCase)
    {
        "core.readFile", "core.readLines", "core.readRandomLine", "core.readSpecificLine", "core.editFileLines", "discord.sendFile", "desktop.getClipboard",
        "obs.getStreamService",
    };

    /// <summary>
    /// Modules whose steps stay on this computer. Steps of any other module (chat, web services, servers; also modules
    /// this list does not know yet) count as sending, unless they only get something.
    /// </summary>
    private static readonly HashSet<string> Local = new(StringComparer.OrdinalIgnoreCase)
    {
        "animaze", "audio", "commands", "controller", "core", "credits", "decks", "desktop", "elgato", "giveaways", "goals", "goxlr", "groups",
        "heartrate", "input", "media", "meldstudio", "midi", "mtion", "nizima", "nowplaying", "obs", "obsbot", "overlays", "pngtuberRemix", "points",
        "polypop", "pronouns", "quotes", "rahituber", "slobs", "speech", "spending", "spotify", "store", "streamDeck", "streamTotals", "subathon", "timers",
        "tits", "users", "veadotube", "vmc", "vnyan", "voiceControl", "voicemod", "vtubestudio", "warudo", "wavelink",
    };

    private static bool Sends(string? type)
    {
        if (string.IsNullOrEmpty(type)) return false;
        if (type.Equals("core.httpRequest", StringComparison.OrdinalIgnoreCase) || type.Equals("core.udpBroadcast", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = type.Split('.', 2);
        return parts.Length == 2 && !Local.Contains(parts[0]) && !parts[1].StartsWith("get", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool ChangesModeration(string type) =>
        type.StartsWith("automod.", StringComparison.OrdinalIgnoreCase) && StepApproval.KindOf(type) is not null;

    private static string? OwnReason(ActionDefinition action, bool importSends, PayloadKind source)
    {
        foreach (var step in TransferReferences.Walk(action.SubActions))
        {
            if (ChangesModeration(step.Type)) return "Changes automatic chat moderation or strikes.";
            if (step.Type.StartsWith("code.", StringComparison.OrdinalIgnoreCase)) return "Runs script code on your computer.";
            if (step.Type.Equals("core.runProgram", StringComparison.OrdinalIgnoreCase)) return "Runs a program on your computer.";
            if (step.Type.StartsWith("input.", StringComparison.OrdinalIgnoreCase)) return "Presses keys or moves the mouse.";
            if (step.Type.Equals("core.editFileLines", StringComparison.OrdinalIgnoreCase)
                || step.Type.Equals("core.writeFile", StringComparison.OrdinalIgnoreCase)
                || step.Type.Equals("core.deleteFile", StringComparison.OrdinalIgnoreCase)) return "Changes files on your computer.";
            if (step.Type.StartsWith("remote.", StringComparison.OrdinalIgnoreCase)) return "Controls another Cuebot.";
            if (step.Type.Equals("core.httpRequest", StringComparison.OrdinalIgnoreCase)) return "Sends requests to the internet or to devices on your network.";
            if (step.Type.Equals("discord.sendFile", StringComparison.OrdinalIgnoreCase)
                || step.Type.Equals("fourthwall.sendThankYou", StringComparison.OrdinalIgnoreCase)) return "Sends a file from your computer.";
            if (RawRequests.Contains(step.Type)) return "Sends raw requests to another app, which can do anything that app can.";
            if (importSends && Reads.Contains(step.Type)) return "Reads files, the clipboard or your stream key, and the import can send them away.";
        }
        // Every step of Streamer.bot goes on like this, and Cuebot's importer marked them; in a Cuebot file somebody else may have.
        return source != PayloadKind.StreamerBot && TransferReferences.Walk(action.SubActions).Any(s => s.AfterMiss is not null)
            ? "Can carry on when a program, file or viewer is missing." : null;
    }

    /// <summary>A target only known at run time (a variable, a group) could be any action of the import.</summary>
    private static bool MayReach(SubActionDefinition step, IReadOnlyList<ActionDefinition> actions, Dictionary<ActionDefinition, string> reasons)
    {
        if (!step.Parameters.TryGetValue("action", out var target) || !TransferReferences.IsLiteral(target)) return true;
        target = target.Trim();
        return actions.Any(a => reasons.ContainsKey(a)
            && (string.Equals(a.Name.Trim(), target, StringComparison.OrdinalIgnoreCase) || (Guid.TryParse(target, out var id) && a.Id == id)));
    }
}
