using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer;

/// <summary>One parameter (or the mere presence of a step) that needs something.</summary>
/// <param name="Rewrite">Puts another value in exactly that parameter; null when it is only reported.</param>
internal sealed record DependencyUse(DependencyKey Key, bool Trigger, Action<string>? Rewrite);

/// <summary>
/// Which parameters of steps and triggers name something outside the action. Only whole literal values count: a value
/// with %variables%, ~globals~ or $functions()$ is decided when the action runs. Extend the tables when a module adds a
/// step that names a file, voice or account (a test checks them against the registered types).
/// </summary>
internal static partial class DependencyBindings
{
    /// <summary>Step type → parameters that hold a file or folder on this computer.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Key, DependencyKind Kind)[]> Files =
        new Dictionary<string, (string, DependencyKind)[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["audio.playSound"] = [("file", DependencyKind.File)],
            ["audio.playSoundFromFolder"] = [("folder", DependencyKind.Folder)],
            ["core.readFile"] = [("path", DependencyKind.File)],
            ["core.readLines"] = [("path", DependencyKind.File)],
            ["core.readRandomLine"] = [("path", DependencyKind.File)],
            ["core.readSpecificLine"] = [("path", DependencyKind.File)],
            ["core.runProgram"] = [("path", DependencyKind.File), ("workingDirectory", DependencyKind.Folder)],
            ["discord.sendFile"] = [("path", DependencyKind.File)],
            ["desktop.showNotification"] = [("icon", DependencyKind.File)],
            ["streamDeck.setBackground"] = [("image", DependencyKind.File)],
            ["pngtuberRemix.loadModel"] = [("path", DependencyKind.File)],
            ["meldstudio.setLayerSource"] = [("source", DependencyKind.File)],
            ["fourthwall.sendThankYou"] = [("file", DependencyKind.File)],
            ["obs.setImageFile"] = [("file", DependencyKind.ObsFile)],
            ["obs.setMediaFile"] = [("file", DependencyKind.ObsFile)],
        };

    /// <summary>Step or trigger types whose "alias" names a voice.</summary>
    internal static readonly IReadOnlySet<string> Voices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "speech.speak", "speech.setUserVoice", "speech.setAlias", "speech.started", "speech.finished" };

    /// <summary>References to other items that renames do not follow yet (<see cref="TransferReferences.SubActionRefs"/> has the rest).</summary>
    internal static readonly IReadOnlyDictionary<string, (string Key, DependencyKind Kind)> References =
        new Dictionary<string, (string, DependencyKind)>(StringComparer.OrdinalIgnoreCase)
        {
            ["core.cancelRuns"] = ("action", DependencyKind.Action),
            ["core.clearActionQueue"] = ("queue", DependencyKind.Queue),
            ["core.setActionQueuePause"] = ("queue", DependencyKind.Queue),
            ["core.setActionQueueBlocking"] = ("queue", DependencyKind.Queue),
        };

    /// <summary>Parameters of obs.* steps and triggers, by key.</summary>
    private static readonly (string Key, DependencyKind Kind)[] Obs =
    [
        ("scene", DependencyKind.ObsScene), ("destinationScene", DependencyKind.ObsScene), ("source", DependencyKind.ObsSource),
        ("group", DependencyKind.ObsSource), ("input", DependencyKind.ObsInput), ("transition", DependencyKind.ObsTransition),
        ("profile", DependencyKind.ObsProfile), ("sceneCollection", DependencyKind.ObsSceneCollection),
    ];

    /// <summary>Type prefix → account. Discord's webhook steps need none.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Accounts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["twitch"] = "Twitch", ["youtube"] = "YouTube", ["kick"] = "Kick", ["rumble"] = "Rumble", ["discord"] = "Discord bot", ["spotify"] = "Spotify",
    };

    /// <summary>Type prefix → name of the connection (<see cref="IConnectionStatus.Name"/>).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Connections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["slobs"] = "Streamlabs Desktop", ["meldstudio"] = "Meld Studio", ["vtubestudio"] = "VTube Studio", ["voicemod"] = "Voicemod",
        ["goxlr"] = "GoXLR", ["wavelink"] = "Wave Link", ["lumia"] = "Lumia Stream", ["tits"] = "T.I.T.S.", ["warudo"] = "Warudo",
        ["veadotube"] = "veadotube", ["vrchat"] = "VRChat", ["vnyan"] = "VNyan", ["animaze"] = "Animaze", ["nizima"] = "nizima LIVE",
        ["pngtuberRemix"] = "PNGTuber Remix", ["rahituber"] = "RahiTuber", ["polypop"] = "PolyPop", ["mtion"] = "mtion studio", ["obsbot"] = "OBSBOT",
        ["crowdcontrol"] = "Crowd Control", ["streamloots"] = "StreamLoots", ["streamelements"] = "StreamElements", ["streamlabs"] = "Streamlabs",
    };

    private static readonly HashSet<string> WebhookSteps = new(StringComparer.OrdinalIgnoreCase)
        { "discord.basicWebhook", "discord.editWebhookMessage", "discord.deleteWebhookMessage" };

    /// <summary>Where a step's own name for something new is: it does not have to exist yet.</summary>
    private static readonly Dictionary<string, (string Key, DependencyKind Kind)> Makers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["obs.createScene"] = ("name", DependencyKind.ObsScene), ["obs.renameScene"] = ("newName", DependencyKind.ObsScene),
        ["obs.createInput"] = ("name", DependencyKind.ObsInput), ["obs.renameInput"] = ("newName", DependencyKind.ObsInput),
        ["obs.createProfile"] = ("profile", DependencyKind.ObsProfile), ["obs.createSceneCollection"] = ("sceneCollection", DependencyKind.ObsSceneCollection),
    };

    [GeneratedRegex(@"^https?://[^/?#]+/o/(?<id>[0-9a-fA-F-]{36})(?:[?#]|$)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex OverlayUrl();

    /// <summary>A value that is used exactly as it is.</summary>
    internal static bool IsLiteral(string? value) =>
        !string.IsNullOrWhiteSpace(value) && (!VariableResolver.HasMarkers(value) || TextTemplate.Parse(value).Literal == value);

    /// <summary>Names the steps of <paramref name="action"/> give to new things (a scene it creates, a global it sets).</summary>
    internal static IEnumerable<DependencyKey> Makes(ActionDefinition action)
    {
        foreach (var step in TransferReferences.Walk(action.SubActions))
        {
            if (Makers.TryGetValue(step.Type, out var m) && step.Parameters.TryGetValue(m.Key, out var name) && IsLiteral(name))
                yield return new DependencyKey(m.Kind, name, ConnectionOf(step.Parameters));
            if (Is(step.Type, "core.setGlobal") && step.Parameters.TryGetValue("name", out var global) && IsLiteral(global))
                yield return new DependencyKey(DependencyKind.Global, global.Trim());
        }
    }

    /// <summary>Everything <paramref name="action"/> needs, with writers bound to that very object.</summary>
    internal static IEnumerable<DependencyUse> Collect(ActionDefinition action, Registry? registry)
    {
        if (!string.IsNullOrWhiteSpace(action.Queue) && !Is(action.Queue.Trim(), "Default"))
            yield return new DependencyUse(new DependencyKey(DependencyKind.Queue, action.Queue.Trim()), false, v => action.Queue = v);

        foreach (var trigger in action.Triggers)
        {
            if (registry is not null && registry.GetTrigger(trigger.Type) is null)
                yield return new DependencyUse(new DependencyKey(DependencyKind.Step, trigger.Type), true, null);
            foreach (var use in OfTrigger(trigger)) yield return use;
        }

        foreach (var step in TransferReferences.Walk(action.SubActions))
        {
            if (BundleImporter.IsPlaceholder(step))
            {
                yield return new DependencyUse(new DependencyKey(DependencyKind.Step,
                    (step.Parameters[BundleImporter.PlaceholderMarkerKey] == Profile.Import.SourceStepTranslators.PlaceholderSource ? "step of your other bot: " : "Streamer.bot type ")
                    + step.Parameters.GetValueOrDefault(BundleImporter.PlaceholderTypeKey)), false, null);
                continue;
            }
            if (registry is not null && registry.GetSubAction(step.Type) is null)
                yield return new DependencyUse(new DependencyKey(DependencyKind.Step, step.Type), false, null);
            foreach (var use in OfStep(step)) yield return use;
        }
    }

    private static IEnumerable<DependencyUse> OfTrigger(TriggerDefinition trigger)
    {
        var s = trigger.Settings;
        if (TransferReferences.TriggerRefs.TryGetValue(trigger.Type, out var r) && Reference(s, r.Key, KindOf(r.Kind), true) is { } use) yield return use;
        if (Voices.Contains(trigger.Type) && Literal(s, "alias", true, v => new DependencyKey(DependencyKind.Voice, v.Trim())) is { } voice) yield return voice;
        if (Starts(trigger.Type, "variables.global") && Literal(s, "variable", true, v => new DependencyKey(DependencyKind.Global, v.Trim())) is { } global)
            yield return global with { Rewrite = null };
        foreach (var obs in OfObs(trigger.Type, s, true)) yield return obs;
        foreach (var service in OfService(trigger.Type, true)) yield return service;
    }

    /// <summary>Code is only reported; a raw request is reported and then read like any other step.</summary>
    private static IEnumerable<DependencyUse> OfStep(SubActionDefinition step)
    {
        var (type, p) = (step.Type, step.Parameters);
        if (Starts(type, "code.")) return [Script(type)];
        var uses = OfReferences(type, p).Concat(OfFiles(type, p)).Concat(OfVoice(type, p)).Concat(OfGlobals(type, p))
            .Concat(OfOverlays(type, p)).Concat(OfObs(type, p, false)).Concat(OfStreamlabs(type, p))
            .Concat(OfService(type, false)).Concat(OfSender(type, p));
        return ImportReview.RawRequests.Contains(type) ? uses.Prepend(Script(type)) : uses;
    }

    private static DependencyUse Script(string type) => new(new DependencyKey(DependencyKind.Script, type), false, null);

    private static IEnumerable<DependencyUse> OfReferences(string type, Dictionary<string, string> p)
    {
        if (TransferReferences.SubActionRefs.TryGetValue(type, out var r) && Reference(p, r.Key, KindOf(r.Kind), false) is { } reference) yield return reference;
        if (References.TryGetValue(type, out var more) && Reference(p, more.Key, more.Kind, false) is { } other) yield return other;
    }

    private static IEnumerable<DependencyUse> OfVoice(string type, Dictionary<string, string> p)
    {
        if (Voices.Contains(type) && Literal(p, "alias", false, v => new DependencyKey(DependencyKind.Voice, v.Trim())) is { } voice) yield return voice;
    }

    private static IEnumerable<DependencyUse> OfFiles(string type, Dictionary<string, string> p)
    {
        if (!Files.TryGetValue(type, out var files)) yield break;
        foreach (var (key, kind) in files)
            if (Literal(p, key, false, v => new DependencyKey(kind, v, kind == DependencyKind.ObsFile ? ConnectionOf(p) : "")) is { } file
                && !IsWebAddress(file.Key.Value))
                yield return file;
    }

    private static IEnumerable<DependencyUse> OfGlobals(string type, Dictionary<string, string> p)
    {
        if (Is(type, "core.getGlobal") && string.IsNullOrEmpty(p.GetValueOrDefault("defaultValue"))
            && Literal(p, "name", false, v => new DependencyKey(DependencyKind.Global, v.Trim())) is { } read)
            yield return read with { Rewrite = null };
        foreach (var name in p.Values.SelectMany(GlobalsIn).Distinct(StringComparer.OrdinalIgnoreCase))
            yield return new DependencyUse(new DependencyKey(DependencyKind.Global, name), false, null);
    }

    private static IEnumerable<DependencyUse> OfOverlays(string type, Dictionary<string, string> p)
    {
        if (Is(type, "overlays.layer") || Is(type, "overlays.showOnce") || Is(type, "overlays.stopOnce"))
        {
            var target = p.GetValueOrDefault(Is(type, "overlays.layer") ? "layer" : "overlay");
            if (!string.IsNullOrEmpty(target)) yield return new DependencyUse(new DependencyKey(DependencyKind.Overlay, target), false, null);
        }
        if (Is(type, "overlays.showAlert")) yield return new DependencyUse(new DependencyKey(DependencyKind.Overlay, CoreDependencySource.AlertBox), false, null);
        if (p.TryGetValue("url", out var url) && OverlayUrl().Match(url.Trim()) is { Success: true } match)
            yield return new DependencyUse(new DependencyKey(DependencyKind.Overlay, match.Groups["id"].Value), false, null);
    }

    private static IEnumerable<DependencyUse> OfStreamlabs(string type, Dictionary<string, string> p)
    {
        if (!Starts(type, "slobs.")) yield break;
        foreach (var (key, kind) in new[] { ("scene", DependencyKind.StreamlabsScene), ("source", DependencyKind.StreamlabsSource), ("group", DependencyKind.StreamlabsSource) })
            if (Literal(p, key, false, v => new DependencyKey(kind, v)) is { } slobs)
                yield return slobs;
    }

    private static IEnumerable<DependencyUse> OfObs(string type, Dictionary<string, string> p, bool trigger)
    {
        if (!Starts(type, "obs.")) yield break;
        var connection = ConnectionOf(p);
        if (Literal(p, "connection", trigger, v => new DependencyKey(DependencyKind.ObsConnection, v.Trim())) is { } named) yield return named;
        var namesNothing = connection.Length == 0 && !trigger;
        foreach (var (key, kind) in Obs)
        {
            if (Makers.TryGetValue(type, out var made) && made.Key == key) continue;
            if (key == "source" && Is(type, "obs.openProjector") && !Is(p.GetValueOrDefault("projector", "").Trim(), "Source")) continue;
            if (Literal(p, key, trigger, v => new DependencyKey(kind, v, connection, p.GetValueOrDefault("canvas", "").Trim())) is not { } use) continue;
            namesNothing = false;
            yield return use;
        }
        // Stopping the stream names nothing in OBS, but it needs OBS all the same.
        if (namesNothing) yield return new DependencyUse(new DependencyKey(DependencyKind.Connection, "OBS"), false, null);
    }

    private static IEnumerable<DependencyUse> OfService(string type, bool trigger)
    {
        var dot = type.IndexOf('.');
        if (dot <= 0 || WebhookSteps.Contains(type)) yield break;
        if (Accounts.TryGetValue(type[..dot], out var account)) yield return new DependencyUse(new DependencyKey(DependencyKind.Account, account), trigger, null);
        if (Connections.TryGetValue(type[..dot], out var connection)) yield return new DependencyUse(new DependencyKey(DependencyKind.Connection, connection), trigger, null);
    }

    /// <summary>A step that must send as the bot, or on one platform's chat.</summary>
    private static IEnumerable<DependencyUse> OfSender(string type, Dictionary<string, string> p)
    {
        if (Is(type, "chat.send") && !IsOn(p, "sameAsTrigger"))
        {
            if (Literal(p, "platform", false, v => new DependencyKey(DependencyKind.Account, v.Trim(), DependencyKey.ChatScope)) is { } chat
                && !Is(chat.Key.Value, Chat.ChatHub.AllPlatforms))
                yield return chat;
            yield break;
        }
        if (Starts(type, "twitch.") && Is(p.GetValueOrDefault("sendAs", "").Trim(), "Bot"))
            yield return new DependencyUse(new DependencyKey(DependencyKind.Account, "Twitch bot"), false, v => p["sendAs"] = v);
        foreach (var (prefix, bot) in new[] { ("youtube.", "YouTube bot"), ("kick.", "Kick bot") })
            if (Starts(type, prefix) && IsOn(p, "useBot") && Is(p.GetValueOrDefault("fallback", "true").Trim(), "false"))
                yield return new DependencyUse(new DependencyKey(DependencyKind.Account, bot), false, _ => p["useBot"] = "false");
    }

    private static DependencyUse? Literal(Dictionary<string, string> p, string key, bool trigger, Func<string, DependencyKey> make) =>
        p.TryGetValue(key, out var value) && IsLiteral(value) ? new DependencyUse(make(value), trigger, v => p[key] = v) : null;

    private static DependencyUse? Reference(Dictionary<string, string> p, string key, DependencyKind kind, bool trigger)
    {
        if (!p.TryGetValue(key, out var value) || !TransferReferences.IsLiteral(value)) return null;
        if (kind == DependencyKind.Queue && (Is(value.Trim(), QueueChoices.All) || Is(value.Trim(), "Default"))) return null;
        return new DependencyUse(new DependencyKey(kind, value.Trim()), trigger, v => p[key] = v);
    }

    private static IEnumerable<string> GlobalsIn(string template)
    {
        if (template.IndexOf('~') < 0) return [];
        var found = new List<string>();
        Visit(TextTemplate.Parse(template).Nodes);
        return found;

        void Visit(TemplateNode[] nodes)
        {
            foreach (var node in nodes)
            {
                if (node is VariableNode { Global: true } variable) found.Add(variable.Name);
                else if (node is FunctionNode function) foreach (var arg in function.Args) Visit(arg);
            }
        }
    }

    internal static DependencyKind KindOf(TransferKind kind) => kind switch
    {
        TransferKind.Action => DependencyKind.Action,
        TransferKind.Queue => DependencyKind.Queue,
        TransferKind.Command => DependencyKind.Command,
        TransferKind.Timer => DependencyKind.Timer,
        TransferKind.TimerGroup => DependencyKind.TimerGroup,
        TransferKind.ChatGame => DependencyKind.ChatGame,
        _ => DependencyKind.Global,
    };

    internal static TransferKind? TransferKindOf(DependencyKind kind) => kind switch
    {
        DependencyKind.Action => TransferKind.Action,
        DependencyKind.Queue => TransferKind.Queue,
        DependencyKind.Command => TransferKind.Command,
        DependencyKind.Timer => TransferKind.Timer,
        DependencyKind.TimerGroup => TransferKind.TimerGroup,
        DependencyKind.ChatGame => TransferKind.ChatGame,
        _ => null,
    };

    private static string ConnectionOf(Dictionary<string, string> p) => p.GetValueOrDefault("connection", "").Trim();
    private static bool IsOn(Dictionary<string, string> p, string key) => Is(p.GetValueOrDefault(key, "").Trim(), "true");
    private static bool IsWebAddress(string value) => value.Contains("://", StringComparison.Ordinal) || Starts(value, "data:");
    private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Starts(string text, string prefix) => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
}
