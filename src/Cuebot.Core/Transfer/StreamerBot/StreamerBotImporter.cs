using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Import;
using static Cuebot.Core.Transfer.StreamerBot.SbJson;

namespace Cuebot.Core.Transfer.StreamerBot;

/// <summary>
/// Converts Streamer.bot export JSON (already decoded by <see cref="TransferCodec.Decode"/>) into a Cuebot
/// <see cref="TransferBundle"/> plus an <see cref="ImportReport"/>. Clean-room and tolerant: the layout handled is the
/// publicly described one (an optional "meta" header and a "data" object holding "actions", "queues", "commands" and
/// "timers"; sub-actions either nested or flat with "parentId"/"index"), with field names matched loosely. Items no
/// rule maps become disabled placeholder steps carrying the original type and JSON, so nothing is dropped silently.
/// Nothing is executed: code is copied as text and actions containing code are imported disabled.
/// </summary>
public sealed class StreamerBotImporter(StreamerBotMappingTable? table = null)
{
    public const string PlaceholderSource = "streamerbot";
    private const int MaxPlaceholderJson = 32 * 1024;
    private const string SyntheticGroupKey = "cuebotGroupFromNames";

    private readonly StreamerBotMappingTable _table = table ?? StreamerBotMappingTable.Default;

    public (TransferBundle Bundle, ImportReport Report) Convert(string json)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(json, null, TransferCodec.DocumentOptions) as JsonObject
                   ?? throw new TransferFormatException("The Streamer.bot export is not a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new TransferFormatException("The Streamer.bot export is not valid JSON: " + ex.Message, ex);
        }

        var run = new Run(_table);
        var bundle = run.Convert(root);
        if (bundle.IsEmpty) throw new TransferFormatException("No actions, commands, queues or timers were found in this Streamer.bot export.");
        return (bundle, run.Report);
    }

    private sealed class Run(StreamerBotMappingTable table) : ISbMapContext
    {
        private readonly Dictionary<string, (Guid Id, string Name)> _actions = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Guid> _commands = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _timers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _queues = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _codeNames = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _mapped = [];
        private Dictionary<string, List<JsonObject>>? _flatChildren;

        public ImportReport Report { get; } = new();
        public string ActionName { get; private set; } = "";
        public int FormatVersion { get; private set; }

        public TransferBundle Convert(JsonObject root)
        {
            var data = Obj(root, "data") ?? root;
            FormatVersion = int.TryParse(Str(root, "version"), out var format) ? format : 0;
            var bundle = new TransferBundle { Header = HeaderOf(root) };

            var actionNodes = Objects(Arr(data, ActionsList)).ToList();
            // A copied single action (no "data" wrapper, its own triggers/sub-actions at the top level).
            if (actionNodes.Count == 0 && Has(data, "triggers") && Str(data, "name") is not null) actionNodes.Add(data);
            else ReportUnread(data);

            MapQueues(data, bundle);
            var commandNodes = Objects(Arr(data, "commands")).ToList();
            var timerNodes = Objects(Arr(data, "timers", "timedActions")).ToList();
            IndexIds(actionNodes, commandNodes, timerNodes);

            foreach (var a in actionNodes) bundle.Actions.Add(MapAction(a));
            foreach (var c in commandNodes) bundle.Commands.Add(MapCommand(c));
            foreach (var t in timerNodes) bundle.Timers.Add(MapTimer(t));

            ReportTotals(bundle);
            return bundle;
        }

        private static TransferHeader HeaderOf(JsonObject root)
        {
            var meta = Obj(root, "meta");
            return new TransferHeader
            {
                Name = Str(meta, "name") ?? "", Author = Str(meta, "author") ?? "", Description = Str(meta, "description") ?? "",
                BundleVersion = Str(meta, "version") ?? "",
                Generator = "Streamer.bot import" + (Str(root, "version") is { } v ? $" (export version {v}" +
                    (Str(root, "exportedFrom") is { } from ? $", from {from})" : ")") : ""),
            };
        }

        private void MapQueues(JsonObject data, TransferBundle bundle)
        {
            foreach (var q in Objects(Arr(data, "queues", "actionQueues")))
            {
                var queue = new QueueDefinition { Id = IdOf(q), Name = Str(q, "name") ?? "Queue", Blocking = Bool(q, "blocking") ?? false };
                if (Str(q, "id") is { } raw) _queues[raw] = queue.Name;
                bundle.Queues.Add(queue);
            }
        }

        /// <summary>Ids first, so references resolve whatever the order.</summary>
        private void IndexIds(List<JsonObject> actionNodes, List<JsonObject> commandNodes, List<JsonObject> timerNodes)
        {
            foreach (var a in actionNodes)
            {
                if (Str(a, "id") is { } raw) _actions[raw] = (IdOf(a), Str(a, "name") ?? UnnamedAction);
                IndexCode(Arr(a, "subActions", ActionsList), Str(a, "name") ?? UnnamedAction);
            }
            foreach (var c in commandNodes)
                if (Str(c, "id") is { } raw) _commands[raw] = IdOf(c);
            foreach (var t in timerNodes)
                if (Str(t, "id") is { } raw) _timers[raw] = Str(t, "name") ?? "Timer";
        }

        private void ReportTotals(TransferBundle bundle)
        {
            foreach (var (line, count) in _mapped.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                Report.Mapped.Add(count > 1 ? $"{line} ×{count}" : line);
            if (bundle.Commands.Count > 0) Report.Mapped.Add($"Commands: {bundle.Commands.Count}");
            if (bundle.Timers.Count > 0) Report.Mapped.Add($"Timers: {bundle.Timers.Count}");
            if (bundle.Queues.Count > 0) Report.Mapped.Add($"Queues: {bundle.Queues.Count}");
        }

        /// <summary>The export's lists this importer reads (normalized names); see <see cref="Convert(JsonObject)"/>.</summary>
        private const string ActionsList = "actions";
        private const string UnnamedAction = "Imported action";

        private static readonly HashSet<string> ReadLists = [ActionsList, "queues", "actionqueues", "commands", "timers", "timedactions"];

        /// <summary>
        /// Every other non-empty list in the export (WebSocket servers and clients, for example) gets a line under "Please check",
        /// so nothing is left out without a word. Matched by shape, not by name: the names are not documented.
        /// </summary>
        private void ReportUnread(JsonObject data)
        {
            foreach (var (key, value) in data)
            {
                if (value is not JsonArray { Count: > 0 } items || ReadLists.Contains(Normalize(key))) continue;
                var where = Normalize(key).Contains("websocket", StringComparison.Ordinal)
                    ? "add them again on the Servers page (WebSocket servers and WebSocket clients)"
                    : "set them up again in Cuebot if you need them";
                Warn($"'{key}' ({items.Count}) were not imported: {where}.");
            }
        }

        // ---- actions ----

        private ActionDefinition MapAction(JsonObject a)
        {
            var raw = Str(a, "id");
            var (id, name) = raw is not null && _actions.TryGetValue(raw, out var known) ? known : (IdOf(a), Str(a, "name") ?? UnnamedAction);
            ActionName = name;
            var action = new ActionDefinition
            {
                Id = id, Name = name, Group = Str(a, "group") ?? "", Enabled = Bool(a, "enabled") ?? true,
                Concurrent = Bool(a, "concurrent") ?? false, RandomAction = Bool(a, "randomAction", "random") ?? false,
                AlwaysRun = Bool(a, "alwaysRun") ?? false, ExcludeFromHistory = Bool(a, "excludeFromHistory") ?? false,
                Queue = QueueRef(Str(a, "queue", "queueId")),
            };

            var steps = GroupByName(a, Objects(Arr(a, "subActions", "actions")).ToList());
            _flatChildren = null;
            if (steps.Any(s => IsRealId(Str(s, "parentId"))))
            {
                // Flat layout: every sub-action in one list, children pointing at their parent.
                var ids = steps.Select(s => Str(s, "id")).Where(s => s is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
                _flatChildren = steps.Where(s => IsRealId(Str(s, "parentId")) && ids.Contains(Str(s, "parentId")!))
                    .GroupBy(s => Str(s, "parentId")!, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
                steps = steps.Where(s => !IsRealId(Str(s, "parentId")) || !ids.Contains(Str(s, "parentId")!)).ToList();
            }
            action.SubActions.AddRange(MapList(steps));

            var triggerPlaceholders = new List<SubActionDefinition>();
            foreach (var t in Objects(Arr(a, "triggers")))
            {
                var rule = table.FindTrigger(t, out var inferred);
                if (rule is not null)
                {
                    try
                    {
                        action.Triggers.AddRange(StreamerBotMappingTable.PerTier(rule, t).Select(part => rule.Map(part, this)).ToList());
                        Count(rule, "Trigger", inferred);
                        continue;
                    }
                    catch (Exception ex) when (ex is SbMappingException or FormatException or InvalidOperationException)
                    {
                        triggerPlaceholders.Add(Placeholder(t, "trigger", ": " + ex.Message));
                        continue;
                    }
                }
                triggerPlaceholders.Add(Placeholder(t, "trigger", ""));
            }
            action.SubActions.InsertRange(0, triggerPlaceholders);

            var all = TransferReferences.Walk(action.SubActions).ToList();
            if (all.Any(s => s.Type.StartsWith("code.", StringComparison.OrdinalIgnoreCase)))
                action.Enabled = false;
            if (all.Any(s => s.Type == "core.runProgram" && s.Enabled))
            {
                action.Enabled = false;
                Warn($"'{ActionName}': runs a program. The action was imported disabled; check the program before enabling it.");
            }
            return action;
        }

        /// <summary>
        /// Older exports keep every sub-action in one list; a sub-action inside a group names the group in its "group"
        /// field, and the action lists its groups in "actionGroups" (id, name, random, index). Groups and ungrouped
        /// sub-actions share one index order. Each group becomes a nested group node here.
        /// </summary>
        private List<JsonObject> GroupByName(JsonObject action, List<JsonObject> steps)
        {
            var groups = Objects(Arr(action, "actionGroups")).Where(g => !string.IsNullOrWhiteSpace(Str(g, "name"))).ToList();
            if (groups.Count == 0) return steps;
            var names = groups.Select(g => Str(g, "name")!).ToHashSet(StringComparer.Ordinal);
            var result = steps.Where(s => Str(s, "group") is not { } g || !names.Contains(g)).ToList();
            foreach (var g in groups.DistinctBy(g => Str(g, "name"), StringComparer.Ordinal))
            {
                var name = Str(g, "name")!;
                var children = new JsonArray();
                foreach (var child in steps.Where(s => Str(s, "group") == name)) children.Add(child.DeepClone());
                result.Add(new JsonObject
                {
                    ["type"] = "Group", ["name"] = name, ["random"] = Bool(g, "random") ?? false,
                    ["index"] = Int(g, "index") ?? int.MaxValue, ["enabled"] = true, ["subActions"] = children, [SyntheticGroupKey] = true,
                });
            }
            return result;
        }

        /// <summary>Remembers each "Execute C# Code" sub-action's name for "Execute C# Method" references.</summary>
        private void IndexCode(JsonArray? steps, string actionName)
        {
            foreach (var step in Objects(steps))
            {
                if (StreamerBotMappingTable.TypeKeyOf(step) == "99999" && Str(step, "id") is { } id)
                    _codeNames[id] = Str(step, "name") is { Length: > 0 } name ? name : actionName;
                IndexCode(StreamerBotMappingTable.ChildArray(step), actionName);
            }
        }

        private List<SubActionDefinition> MapList(IEnumerable<JsonObject> nodes)
        {
            var result = new List<SubActionDefinition>();
            foreach (var node in nodes.Select((n, i) => (n, i)).OrderBy(x => Int(x.n, "index") ?? int.MaxValue).ThenBy(x => x.i).Select(x => x.n))
                result.AddRange(MapStep(node));
            return result;
        }

        public List<SubActionDefinition> MapChildren(JsonArray? children) => children is null ? [] : MapList(Objects(children));

        /// <summary>One sub-action (plus, in the flat layout, children that could not be attached).</summary>
        private IEnumerable<SubActionDefinition> MapStep(JsonObject node)
        {
            List<JsonObject>? flat = null;
            if (_flatChildren is not null && Str(node, "id") is { } nodeId) flat = _flatChildren.GetValueOrDefault(nodeId);
            var rule = table.FindSubAction(node, out var inferred);
            SubActionDefinition step;
            if (rule is null)
            {
                var children = MapChildren(StreamerBotMappingTable.ChildArray(node));
                if (flat is not null) children.AddRange(MapList(flat));
                return [Placeholder(node, "sub-action", "", children)];
            }
            try
            {
                step = rule.Map(node, this);
            }
            catch (Exception ex) when (ex is SbMappingException or FormatException or InvalidOperationException)
            {
                var children = MapChildren(StreamerBotMappingTable.ChildArray(node));
                if (flat is not null) children.AddRange(MapList(flat));
                return [Placeholder(node, "sub-action", ": " + ex.Message, children)];
            }
            if (!Has(node, SyntheticGroupKey)) Count(rule, "Sub-action", inferred);
            // Streamer.bot goes on with the next step when a message cannot be sent or OBS is not connected.
            CarryOnSteps.Mark([step]);
            if (flat is null) return [step];

            switch (step.Type)
            {
                case GroupSubAction.Id:
                    step.Branch(GroupSubAction.Steps).AddRange(MapList(flat));
                    return [step];
                case "core.if":
                    step.Branch("True").AddRange(MapList(flat.Where(k => !IsFalseBranch(k))));
                    step.Branch("False").AddRange(MapList(flat.Where(IsFalseBranch)));
                    return [step];
                default:
                    Warn($"'{ActionName}': sub-action children of a {rule.Name} step were placed after it.");
                    return [step, .. MapList(flat)];
            }
        }

        private static bool IsFalseBranch(JsonObject node) =>
            Normalize(Str(node, "branch", "conditionBranch")) is "false" or "else" or "1"
            || Bool(node, "isElse", "elseBranch") == true;

        private SubActionDefinition Placeholder(JsonObject node, string kind, string reason, List<SubActionDefinition>? children = null)
        {
            var type = StreamerBotMappingTable.TypeKeyOf(node);
            if (type.Length == 0) type = "unknown";
            var copy = (JsonObject)node.DeepClone();
            foreach (var key in new[] { "subActions", "actions", "children", "items", "true", "false", "trueActions", "falseActions" })
                foreach (var name in copy.Select(kv => kv.Key).Where(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)).ToArray())
                    copy.Remove(name);
            var json = copy.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            if (json.Length > MaxPlaceholderJson) json = json[..MaxPlaceholderJson] + "\n… (truncated)";
            Report.Placeholders.Add(new ImportPlaceholder(ActionName, kind, type, json));

            var title = $"Streamer.bot {kind} not converted (type {type}){reason}";
            var step = children is { Count: > 0 }
                ? new SubActionDefinition
                {
                    Type = GroupSubAction.Id, Enabled = false,
                    Parameters = { ["name"] = title, ["random"] = "false", ["color"] = "" },
                    Branches = { [GroupSubAction.Steps] = children },
                }
                : new SubActionDefinition
                {
                    Type = CommentSubAction.Id, Enabled = false,
                    Parameters = { ["text"] = $"{title}. Original JSON:\n{json}" },
                };
            step.Parameters[BundleImporter.PlaceholderMarkerKey] = PlaceholderSource;
            step.Parameters[BundleImporter.PlaceholderTypeKey] = type;
            step.Parameters["sourceJson"] = json;
            return step;
        }

        private void Count(SbRule rule, string kind, bool inferred)
        {
            var line = $"{kind} {rule.Name} → {rule.TargetType}" + (inferred ? " (recognised by its fields; please check)"
                : rule.Tentative ? " (type code meaning inferred; please check)" : "");
            _mapped[line] = _mapped.GetValueOrDefault(line) + 1;
        }

        // ---- commands, timers ----

        private CommandDefinition MapCommand(JsonObject c)
        {
            var command = new CommandDefinition
            {
                Id = Str(c, "id") is { } raw && _commands.TryGetValue(raw, out var id) ? id : IdOf(c),
                Name = Str(c, "name") ?? "Imported command",
                Group = Str(c, "group") ?? "",
                Enabled = Bool(c, "enabled") ?? true,
                Mode = Normalize(Str(c, "mode")) is "1" or "regex" ? CommandMode.Regex : CommandMode.Basic,
                Location = Normalize(Str(c, "location")) switch
                {
                    "1" or "exact" => CommandLocation.Exact,
                    "2" or "anywhere" => CommandLocation.Anywhere,
                    _ => CommandLocation.Start,
                },
                CaseSensitive = Bool(c, "caseSensitive") ?? false,
                IgnoreBotAccount = Bool(c, "ignoreBotAccount") ?? true,
                IgnoreInternal = Bool(c, "ignoreInternal") ?? true,
                GlobalCooldownSeconds = Math.Max(0, Num(c, "globalCooldown", "cooldown") ?? 0),
                UserCooldownSeconds = Math.Max(0, Num(c, "userCooldown") ?? 0),
                PersistCounter = Bool(c, "persistCounter") ?? false,
                PersistUserCounter = Bool(c, "persistUserCounter") ?? false,
                Include = Bool(c, "include") ?? true,
                Sources = CommandSources(c, Str(c, "name") ?? "Imported command"),
            };
            command.Commands = Strings(Get(c, "command", "commands"));
            if (command.Commands.Count == 0) Warn($"Command '{command.Name}' has no command text.");

            // Permissions: grant type 0 = Allow (only the listed users/groups), 1 = Deny (everyone except them). An
            // empty Allow list allows everyone; an empty Deny list denies everyone (the broadcaster always may).
            var users = Strings(Get(c, "permittedUsers", "allowedUsers"));
            var groups = Strings(Get(c, "permittedGroups", "allowedGroups")).ConvertAll(GroupName);
            if (Normalize(Str(c, "grantType")) is "1" or "deny")
            {
                command.DeniedUsers = users;
                command.DeniedGroups = groups;
                if (users.Count == 0 && groups.Count == 0) command.MinimumRole = ChatPermission.Broadcaster;
            }
            else if (users.Count > 0 || groups.Count > 0)
            {
                command.AllowedUsers = users;
                command.AllowedGroups = groups;
                command.MinimumRole = ChatPermission.Broadcaster;
            }
            return command;
        }

        // Streamer.bot's own groups, by their name in Cuebot. Another name ("Regulars") is a group the streamer made.
        private static string GroupName(string group) => BuiltInOnes.FirstOrDefault(g => g[1..].Equals(group.Trim(), StringComparison.OrdinalIgnoreCase)) ?? group;

        private static readonly string[] BuiltInOnes = [BuiltInGroups.Moderators, BuiltInGroups.Vips, BuiltInGroups.Subscribers];

        /// <summary>
        /// Chat sources. Older exports list their indexes in the documented order ([0, 1] = Twitch Message, YouTube Message; 2 is
        /// Twitch Whisper). 1.0 saves one number with a bit for each box (<see cref="SourceBits"/>, read off Streamer.bot 1.0.7).
        /// Anything unknown keeps every source, with a warning.
        /// </summary>
        private List<string> CommandSources(JsonObject c, string name)
        {
            var node = Get(c, "sources");
            var codes = new List<int>();
            var names = SourceIndexes;
            if (node is JsonArray list)
            {
                foreach (var item in list)
                    if (int.TryParse(AsString(item), out var code)) codes.Add(code);
            }
            else if (int.TryParse(AsString(node), out var flags) && flags > 0)
            {
                names = SourceBits;
                for (var bit = 0; bit < 31; bit++)
                    if ((flags & (1 << bit)) != 0) codes.Add(1 << bit);
            }
            var sources = new List<string>();
            foreach (var code in codes.Distinct())
            {
                if (!names.TryGetValue(code, out var source))
                {
                    Warn($"Command '{name}' listens to a chat source Cuebot does not know (code {code}); it was set to every source.");
                    return [];
                }
                if (source.Length > 0) sources.Add(source);
            }
            // Cuebot hears shared chat as Twitch chat, and has no command source for the text of a resub.
            if (names == SourceBits && codes.Contains(16) && !codes.Contains(1))
                Warn($"Command '{name}' listened only to the shared part of a Twitch shared chat. In Cuebot it listens to your whole Twitch chat.");
            if (names == SourceBits && codes.Contains(8))
                Warn($"Command '{name}' also listened to the messages of Twitch resubs. Cuebot's commands do not hear those: use the Resubscription trigger.");
            // No source at all would mean every chat.
            if (codes.Count > 0 && sources.Count == 0) sources.Add("Twitch:Message");
            return [.. sources.Distinct()];
        }

        private static readonly Dictionary<int, string> SourceIndexes = new() { [0] = "Twitch:Message", [1] = "YouTube:Message", [2] = "Twitch:Whisper" };

        private static readonly Dictionary<int, string> SourceBits = new()
        {
            [1] = "Twitch:Message", [2] = "Twitch:Whisper", [4] = "Twitch:Whisper" /* to the bot */, [8] = "" /* resub message */,
            [16] = "Twitch:Message" /* shared chat */, [1024] = "YouTube:Message", [2097152] = "Kick:Message",
        };

        private TimerDefinition MapTimer(JsonObject t)
        {
            var interval = Math.Max(1, Int(t, "interval", "intervalSeconds") ?? 300);
            return new TimerDefinition
            {
                Id = IdOf(t), Name = Str(t, "name") ?? "Timer", Enabled = Bool(t, "enabled") ?? true,
                IntervalSeconds = interval, Repeat = Bool(t, "repeat") ?? true,
                RandomInterval = Bool(t, "randomInterval", "random") ?? false,
                MinIntervalSeconds = Math.Max(1, Int(t, "minInterval", "minimumInterval", "lowerInterval") ?? interval),
                // Streamer.bot writes 0 for an unused upper bound.
                MaxIntervalSeconds = Math.Max(1, Int(t, "maxInterval", "maximumInterval", "upperInterval") is { } max and > 0 ? max : interval),
                MinChatLines = Math.Max(0, Int(t, "lines", "minLines", "minChatLines") ?? 0),
            };
        }

        /// <summary>A JSON array of strings, or one string with one entry per line.</summary>
        private static List<string> Strings(JsonNode? node) => node switch
        {
            JsonArray a => a.Select(AsString).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList(),
            JsonValue => (AsString(node) ?? "").Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList(),
            _ => [],
        };

        // ---- references ----

        public string ActionRef(string? idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName)) return "";
            if (_actions.TryGetValue(idOrName.Trim(), out var a)) return a.Name;
            if (Guid.TryParse(idOrName, out _)) Warn($"'{ActionName}': runs action id {idOrName}, which is not in this export.");
            return idOrName.Trim();
        }

        public string CommandRef(string? idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName)) return "";
            if (_commands.TryGetValue(idOrName.Trim(), out var id)) return id.ToString();
            if (Guid.TryParse(idOrName, out _)) Warn($"'{ActionName}': command trigger names command id {idOrName}, which is not in this export.");
            return idOrName.Trim();
        }

        public string CodeRef(string? subActionId)
        {
            if (string.IsNullOrWhiteSpace(subActionId)) return "";
            if (_codeNames.TryGetValue(subActionId.Trim(), out var name)) return name;
            if (Guid.TryParse(subActionId, out _)) Warn($"'{ActionName}': calls C# code id {subActionId}, which is not in this export.");
            return subActionId.Trim();
        }

        public string TimerRef(string? idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName)) return "";
            if (_timers.TryGetValue(idOrName.Trim(), out var name)) return name;
            if (Guid.TryParse(idOrName, out _)) Warn($"'{ActionName}': timer trigger names timer id {idOrName}, which is not in this export.");
            return idOrName.Trim();
        }

        public string QueueRef(string? idOrName)
        {
            if (!IsRealId(idOrName)) return "";
            if (_queues.TryGetValue(idOrName!.Trim(), out var name)) return name;
            if (Guid.TryParse(idOrName, out _))
            {
                Warn($"'{ActionName}': uses queue id {idOrName}, which is not in this export; it was set to the default queue.");
                return "";
            }
            return idOrName.Trim();
        }

        public void Warn(string message)
        {
            if (!Report.Warnings.Contains(message)) Report.Warnings.Add(message);
        }

        private static bool IsRealId(string? value) =>
            !string.IsNullOrWhiteSpace(value) && !(Guid.TryParse(value, out var g) && g == Guid.Empty);

        private static Guid IdOf(JsonObject node) =>
            Guid.TryParse(Str(node, "id"), out var id) && id != Guid.Empty ? id : Guid.NewGuid();
    }
}
