using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Cuebot.Core.Transfer;

namespace Cuebot.Core.Actions;

/// <summary>
/// The saved review of an imported action. An action that has one does not start until the streamer approves it, and
/// again when a risky step is added or changed after that. Actions without one are never locked.
/// </summary>
public sealed class ActionReview
{
    /// <summary>Copies and replacements from a profile each need their own review.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FromProfile { get; set; }

    /// <summary>The streamer read the action and approved it. JSON: "approved".</summary>
    public bool Approved { get; set; }

    /// <summary>The risky steps that were read, by <see cref="StepApproval.HashOf"/> of what they were then. JSON: "approvedSteps".</summary>
    public List<string> ApprovedSteps { get; set; } = [];

    /// <summary>
    /// What an action from outside (a file, the API, pasted text, a mod) keeps of the review it says it has: that it needs
    /// one, never that it passed it.
    /// </summary>
    public static ActionReview? Unapproved(ActionReview? claimed) => claimed is null ? null : new ActionReview { FromProfile = claimed.FromProfile };
}

/// <summary>Why a step has to be approved by itself.</summary>
public enum StepApprovalKind { Script, Program, Input, File, WebRequest, Device, WidgetCode, RawRequest, Other, PrivateData, OwnData, Moderation }

/// <summary>A step that has to be read before the action may run.</summary>
/// <param name="Hash">Stands for the step as it is now; approving it approves nothing else.</param>
public sealed record StepToApprove(Guid StepId, string Type, StepApprovalKind Kind, string Hash)
{
    public string? LayerMode { get; init; }
}

/// <summary>
/// Which steps of a reviewed action need their own approval, and whether they have it. Built on <see cref="StepRiskCatalog"/>:
/// every step that is never available to mods counts, and so do web requests, devices and other apps. Switched-off steps
/// count too: switching one on must not start something nobody read.
/// </summary>
public static class StepApproval
{
    /// <summary>Steps named one by one: nothing about their module or portal level says what they can reach.</summary>
    private static readonly Dictionary<string, StepApprovalKind> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        // A layer can load a widget. Temporary media can contact a web server.
        ["overlays.layer"] = StepApprovalKind.WidgetCode, ["overlays.showOnce"] = StepApprovalKind.WebRequest,
        // The action chooses a file.
        ["audio.playSound"] = StepApprovalKind.File, ["audio.playSoundFromFolder"] = StepApprovalKind.File,
        ["meldstudio.setLayerSource"] = StepApprovalKind.File,
        // Settings typed as they are, which can name files, addresses and plugins.
        ["meldstudio.setProperty"] = StepApprovalKind.RawRequest, ["obs.createFilter"] = StepApprovalKind.RawRequest,
        ["obs.setFilterSettings"] = StepApprovalKind.RawRequest, ["obs.setTransitionSettings"] = StepApprovalKind.RawRequest,
        // An address that gets loaded.
        ["decks.itemSetIcon"] = StepApprovalKind.WebRequest, ["decks.itemSetBackground"] = StepApprovalKind.WebRequest,
        ["streamlabs.createAlert"] = StepApprovalKind.WebRequest,
        // The microphone.
        ["voiceControl.setInput"] = StepApprovalKind.Device, ["voiceControl.setListening"] = StepApprovalKind.Device,
        ["voiceControl.listenForRequest"] = StepApprovalKind.Device,
        // Settings and stored values of OBS: stream key, account tokens, addresses with keys in them.
        ["obs.getStreamService"] = StepApprovalKind.PrivateData, ["obs.getProfileParameter"] = StepApprovalKind.PrivateData,
        ["obs.getInputSettings"] = StepApprovalKind.PrivateData, ["obs.getOutputSettings"] = StepApprovalKind.PrivateData,
        ["obs.getPersistentData"] = StepApprovalKind.PrivateData,
        // Many of Cuebot's own records or settings at once. Changing one viewer's points stays with the action's approval.
        ["core.setActionGroupState"] = StepApprovalKind.OwnData, ["core.clearTemporaryGlobals"] = StepApprovalKind.OwnData,
        ["core.clearTemporaryUserVariables"] = StepApprovalKind.OwnData, ["core.deleteUserVariable"] = StepApprovalKind.OwnData,
        ["commands.resetCounters"] = StepApprovalKind.OwnData, ["commands.setGroupState"] = StepApprovalKind.OwnData,
        ["groups.clear"] = StepApprovalKind.OwnData, ["credits.reset"] = StepApprovalKind.OwnData,
        ["kofi.clearCommissions"] = StepApprovalKind.OwnData, ["spending.newStream"] = StepApprovalKind.OwnData,
        ["wheel.spin"] = StepApprovalKind.OwnData, ["wheel.cancelPending"] = StepApprovalKind.OwnData, ["wheel.resetOdds"] = StepApprovalKind.OwnData,
        ["chatGame.close"] = StepApprovalKind.OwnData, ["chatGame.cancel"] = StepApprovalKind.OwnData,
        ["viewerQueue.clear"] = StepApprovalKind.OwnData, ["viewerQueue.open"] = StepApprovalKind.OwnData,
        ["points.changeMany"] = StepApprovalKind.OwnData, ["points.resetAll"] = StepApprovalKind.OwnData,
        ["users.resetWatchTime"] = StepApprovalKind.OwnData, ["automod.resetStrikes"] = StepApprovalKind.OwnData,
        ["automod.setMode"] = StepApprovalKind.Moderation, ["automod.permit"] = StepApprovalKind.Moderation,
        ["automod.addStrike"] = StepApprovalKind.Moderation, ["automod.removeStrike"] = StepApprovalKind.Moderation,
        ["streamTotals.reset"] = StepApprovalKind.OwnData, ["streamTotals.removeEvents"] = StepApprovalKind.OwnData,
    };

    /// <summary>The kind of a step type, or null when it needs no approval of its own (chat, scenes, logic, points...).</summary>
    public static StepApprovalKind? KindOf(string? typeId)
    {
        var type = typeId ?? "";
        if (Named.TryGetValue(type, out var named)) return named;
        bool Is(string id) => type.Equals(id, StringComparison.OrdinalIgnoreCase);
        bool In(string module) => type.StartsWith(module, StringComparison.OrdinalIgnoreCase);

        if (In("code.")) return StepApprovalKind.Script;
        if (Is("core.runProgram")) return StepApprovalKind.Program;
        if (In("input.")) return StepApprovalKind.Input;
        if (ImportReview.RawRequests.Contains(type)) return StepApprovalKind.RawRequest;
        if (Is("obs.triggerHotkey") || Is("obs.triggerHotkeyKeys")
            || ((In("goxlr.") || In("wavelink.")) && StepRiskCatalog.ForStep(type) != StepRisk.Basic)) return StepApprovalKind.Device;
        if (Is("obs.setBrowserUrl") || Is("slobs.setBrowserUrl") || Is("meldstudio.setBrowserLayerUrl")) return StepApprovalKind.WebRequest;
        if (Is("obs.setImageFile") || Is("obs.setMediaFile")) return StepApprovalKind.File;
        if (Is("core.httpRequest") || Is("core.udpBroadcast") || In("websocket.") || In("remote.") || In("ifttt.")
            || (In("discord.") && type.Contains("webhook", StringComparison.OrdinalIgnoreCase))) return StepApprovalKind.WebRequest;
        if (Is("fourthwall.sendThankYou") || Is("obs.screenshot") || Is("obs.setRecordDirectory") || Is("desktop.getClipboard") || Is("desktop.setClipboard")
            || Is("discord.sendFile") || Is("core.editFileLines") || Is("core.fileExists") || Is("core.deleteFile") || Is("core.writeFile") || In("core.read")) return StepApprovalKind.File;

        return StepRiskCatalog.ForStep(type) switch
        {
            StepRisk.Never => StepApprovalKind.Other,
            // What is left at this level in Cuebot itself (variables, running actions, decks, voice commands) stays inside Cuebot.
            StepRisk.TrustedTech when !In("core.") && !In("decks.") && !In("voiceControl.") => StepApprovalKind.Device,
            _ => null,
        };
    }

    /// <summary>What such a step can do, in a short sentence.</summary>
    public static string Reason(StepApprovalKind kind, string? layerMode = null) => kind switch
    {
        StepApprovalKind.Script => "Runs script code on your computer.",
        StepApprovalKind.Program => "Runs a program on your computer.",
        StepApprovalKind.Input => "Presses keys or moves the mouse.",
        StepApprovalKind.File => "Reads or changes files or the clipboard on your computer.",
        StepApprovalKind.WebRequest => "Sends requests to the internet or to devices on your network.",
        StepApprovalKind.Device => "Controls a device or another app.",
        StepApprovalKind.WidgetCode => layerMode switch
        {
            "Hide" => "Hides an overlay layer.",
            "Show" => "Shows an overlay layer. Imported code needs separate approval.",
            "Toggle" => "Shows or hides an overlay layer.",
            "Move or resize" => "Moves or resizes an overlay layer.",
            "Read" => "Checks whether an overlay layer is shown.",
            "Reset" => "Restores an overlay layer to its saved design.",
            "Image" or "Video" => "Changes the media on an overlay layer. It can load a web link.",
            _ => "Changes an overlay layer.",
        },
        StepApprovalKind.RawRequest => "Sends raw requests to another app, which can do anything that app can.",
        StepApprovalKind.PrivateData => "Reads OBS settings, which can hold your stream key or other logins.",
        StepApprovalKind.Moderation => "Can change who may post in chat or how Cuebot handles a broken rule.",
        StepApprovalKind.OwnData => "Can change or clear a lot of what Cuebot has saved, all at once.",
        _ => "Changes things on your computer that Cuebot cannot check.",
    };

    /// <summary>
    /// A hash of what the step does: its type and settings. Its place, id, on/off state and the steps inside it are left
    /// out: moving or switching a step the streamer read changes nothing about it, and inner steps have their own hash.
    /// </summary>
    public static string HashOf(SubActionDefinition step)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((step.Type ?? "").ToLowerInvariant());
            foreach (var (key, value) in (step.Parameters ?? []).OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.Write(key);
                writer.Write(value ?? "");
            }
        }
        return Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
    }

    /// <summary>The risky steps of these steps and of everything inside them, in order.</summary>
    public static IEnumerable<StepToApprove> Risky(IEnumerable<SubActionDefinition?>? steps)
    {
        foreach (var step in steps ?? [])
        {
            if (step is null) continue;
            if (KindOf(step.Type) is { } kind)
                yield return new StepToApprove(step.Id, step.Type ?? "", kind, HashOf(step))
                {
                    LayerMode = kind == StepApprovalKind.WidgetCode ? step.Parameters?.GetValueOrDefault("mode", "Show") : null,
                };
            foreach (var inner in (step.Branches ?? []).Values.SelectMany(Risky)) yield return inner;
        }
    }

    /// <summary>The risky steps nobody approved as they are now. Empty for an action without a review.</summary>
    public static IReadOnlyList<StepToApprove> Pending(ActionDefinition action) => Pending(action, action.SubActions);

    /// <summary>The same for some of the action's steps.</summary>
    public static IReadOnlyList<StepToApprove> Pending(ActionDefinition action, IEnumerable<SubActionDefinition> steps)
    {
        if (action.Review is not { } review) return [];
        var approved = review.ApprovedSteps ?? [];
        return Risky(steps).Where(s => !approved.Contains(s.Hash, StringComparer.Ordinal)).ToArray();
    }

    /// <summary>The action waits for its (first or next) approval.</summary>
    public static bool IsLocked(ActionDefinition action) => action.Review is { } review && (!review.Approved || Pending(action).Count > 0);

    /// <summary>
    /// The streamer approves the action. <paramref name="read"/> are the hashes of the risky steps they were shown and
    /// approved: a step that was changed meanwhile, or not approved, keeps the action locked.
    /// </summary>
    public static void Approve(ActionDefinition action, IEnumerable<string> read)
    {
        if (action.Review is not { } review) return;
        action.Review = new ActionReview { FromProfile = review.FromProfile, Approved = true, ApprovedSteps = (review.ApprovedSteps ?? []).Union(read, StringComparer.Ordinal).ToList() };
    }
}
