using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// What starts a command of another kind than chat, timer and action group. Register one through DI for each kind Cuebot
/// learns; without one the action comes over and nothing starts it.
/// </summary>
public interface ISourceStartTranslator
{
    /// <summary>The saved type names it is for, such as <c>EventCommandModel</c> (<see cref="SourceCommand.Kind"/>).</summary>
    IReadOnlyCollection<string> Kinds { get; }

    /// <summary>Adds the triggers, or says on <paramref name="item"/> why the action has to stay off.</summary>
    void Start(SourceCommand command, ActionDefinition action, ProfileImportDraft item, ProfileImportBuilder builder);
}

/// <summary>
/// Commands: the steps become an action, off and to be approved, and a chat command also gets its words and rules. Rules of
/// other commands go into a command without words, where "Run action" finds them.
/// </summary>
internal sealed class CommandImport(IEnumerable<ISourceStepTranslator> translators, IEnumerable<ISourceStartTranslator> starts, ISourceTextConverter texts, IImportLinks links,
    Func<IEnumerable<string>>? reserved = null) : IProfileImportPart
{
    public const string ActionRole = "action", CommandRole = "command";
    private const string TimerKind = "TimerCommandModel", GroupKind = "ActionGroupCommandModel";

    /// <summary>The group in Cuebot of commands that had none.</summary>
    public const string DefaultGroup = "Imported";

    public int Order => 20;

    public static bool IsChat(SourceCommand command) => command.Kind is "ChatCommandModel" or "UserOnlyChatCommandModel";
    public static bool IsTimer(SourceCommand command) => command.Kind == TimerKind;

    /// <summary>It comes over as an action. The answers of games, shops and ranks wait for the things they belong to.</summary>
    public static bool HasAction(SourceCommand command) => command.IsKnown && !command.Embedded && !command.IsGame && command.Kind != "CustomCommandModel";

    /// <summary>Also for the two commands the other bot ran for its queue, which have a trigger of their own here.</summary>
    public static bool HasAction(SourceCommand command, SourceProfile source) => HasAction(command) || ViewerQueueImport.TriggersOf(command, source).Any();
    internal static bool CanLink(SourceCommand command) => HasAction(command) || command.Kind == "CustomCommandModel";

    public static string GroupOf(SourceCommand command) => MoveTexts.Line(command.Group) is { Length: > 0 } group ? group : DefaultGroup;

    internal const string Unlinked = "No supported feature uses this command. It stays in your original backup.";

    internal static Func<SourceCommand, bool> LinkedCommands(SourceProfile source, Func<SourceCommand, bool> personal)
    {
        var ids = WidgetPlan.WheelCommands(source);
        ids.UnionWith(ModerationImport.Commands(source.Settings));
        return c => c.Kind == "CustomCommandModel" && (personal(c) || c.OwnId is { } id && ids.Contains(id));
    }

    public void Plan(ProfileImportBuilder builder)
    {
        var steps = new SourceStepTranslators(translators, builder.Source);
        var converter = texts is SourceTextConverter ? new SourceTextConverter(builder) : texts;
        var hotkeys = builder.Source.HotKeys.ToLookup(k => k.CommandId);
        var queues = new QueueImport(builder);
        var welcomes = ViewerPeople.Of(builder.Source, cancel: builder.Cancel).Welcomes;
        bool Personal(SourceCommand c) => c.OwnId is { } id && welcomes.Contains(id) && builder.FindCommand(id) == c;
        var linked = LinkedCommands(builder.Source, Personal);
        var byKind = new Dictionary<string, ISourceStartTranslator>(StringComparer.Ordinal);
        foreach (var start in starts)
            foreach (var kind in start.Kinds) byKind[kind] = start;

        // Two commands of the source with the same words are the source's own affair: only Cuebot's own commands can clash.
        var imported = builder.Source.Commands.Select(c => builder.IdOf(c.Id, CommandRole)).ToHashSet();
        var others = builder.Commands.Where(c => !imported.Contains(c.Id)).ToArray();
        var games = builder.Source.Games.Select(g => builder.IdOf(g.Id, GameStore.Id)).ToHashSet();
        var rules = new CommandRulesImport(builder, links, others);
        var ownActions = builder.Source.Commands.Select(c => builder.IdOf(c.Id, ActionRole)).ToHashSet();
        var taken = others.Select(c => c.Group).Concat(builder.Profile.Actions.Where(a => !ownActions.Contains(a.Id)).Select(a => a.Group))
            .Select(g => g.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in builder.Source.Commands.Where(c => HasAction(c, builder.Source) || linked(c)).Select(GroupOf).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var name = BundleImporter.UniqueName(group, taken);
            builder.CommandGroups[group] = name;
            taken.Add(name);
        }
        // An action that runs for every command is no clash of this one.
        var actions = builder.Profile.Actions.Where(a => a.Enabled && !a.Triggers.Any(t => t.Type == CommandService.TriggeredEvent && string.IsNullOrWhiteSpace(t.Settings.GetValueOrDefault("command")))).ToArray();
        foreach (var command in builder.Source.Commands)
        {
            var item = builder.Item(command.Id);
            if (!builder.IsFirst(command.Id, ActionRole)) item.Note("The backup has two commands with this ID. Only the first one comes over.");
            else if (!command.IsKnown) item.Skip("Cuebot does not know this kind of command.");
            else if (GameMapping.IsGame(command)) GameImport.Add(builder, command, item, steps, reserved);
            else if (!HasAction(command, builder.Source) && !linked(command)) item.Skip(Unlinked);
            else Add(command, item);
        }
        queues.Finish();

        void Add(SourceCommand command, ProfileImportDraft item)
        {
            using var reads = builder.Reads.Follow(command.Id);
            var id = builder.IdOf(command.Id, ActionRole);
            if (converter is SourceTextConverter scoped) scoped.BeginCommand(command);
            var context = new SourceStepContext(builder, item, steps, converter);
            var action = new ActionDefinition
            {
                Id = id, Name = builder.NameFor(ActionStore.Id, id, Named(command)), Group = builder.CommandGroups[GroupOf(command)], Enabled = false,
                Review = new ActionReview { FromProfile = true }, ContinueAfterFailure = true, RandomAction = command.Fields.Flag("RunOneRandomly"),
                SubActions = context.Steps(command.Steps),
            };
            if (!string.Equals(action.Group, GroupOf(command), StringComparison.OrdinalIgnoreCase))
                item.Note($"Cuebot already has this group. This one is called \"{action.Group}\".");
            if (action.Name != MoveTexts.Line(Named(command))) item.Note($"Cuebot already has an action with this name. This one is called \"{action.Name}\".");
            var chat = IsChat(command);
            var made = rules.Read(command, item, out var platform);
            if (DeleteMessageRule.Applies(command, builder.Source.Settings)) DeleteMessageRule.AddTo(action, builder.IdOf(command.Id, CommandRole), context);
            if (chat || made is not null || platform is not null)
            {
                var rule = new CommandDefinition
                {
                    Id = builder.IdOf(command.Id, CommandRole), Group = action.Group, ExtraRules = made,
                    // Without words it answers nobody. It has to be on, because the rules of a command that is off let nobody through.
                    Enabled = !chat,
                    Include = chat,
                };
                rule.Name = builder.NameFor(ChatCommandStore.Id, rule.Id, Named(command));
                if (chat && rule.Name != MoveTexts.Line(Named(command))) item.Note($"Cuebot already has a command with this name. This one is called \"{rule.Name}\".");
                if (chat) Words(command, rule, item, platform);
                else
                {
                    rule.Description = "The rules of an imported action, for steps that run it. It has no words, so nobody can type it.";
                    if (platform is not null) rule.Sources = [platform];
                }
                action.Triggers.Add(new TriggerDefinition
                {
                    Id = builder.IdOf(command.Id, "trigger"), Type = CommandService.TriggeredEvent, Settings = { ["command"] = rule.Id.ToString("D") },
                });
                item.Put(ChatCommandStore.Id, CommandRole, rule, wasOn: chat && command.Enabled);
            }
            if (byKind.TryGetValue(command.Kind, out var start)) start.Start(command, action, item, builder);
            else if (ViewerQueueImport.TriggersOf(command, builder.Source).ToArray() is { Length: > 0 } own)
                action.Triggers.AddRange(own.Select(type => new TriggerDefinition { Id = builder.IdOf(command.Id, type), Type = type }));
            else if (!chat && !linked(command) && command.Kind is not (TimerKind or GroupKind)) item.KeepOff("Cuebot has no matching trigger. Choose one before switching this action on.");
            if (command.OwnId is { } ownId)
                foreach (var hotkey in hotkeys[ownId]) HotkeyImport.Attach(hotkey, action, builder);
            if (context.NeedsResolver) action.SourceText = true;
            if (Personal(command))
            {
                action.Triggers.Add(new TriggerDefinition
                {
                    Id = builder.IdOf(command.Id, "personalWelcome"), Type = "users.firstWords",
                    OnlyWhileLive = builder.Source.Settings.Flag("UserEntranceCommandsOnlyWhenLive"),
                    Settings = { ["welcome"] = ViewerPeople.WelcomeKey(builder.Source, command.OwnId!.Value).ToString("D") },
                    Imported = new() { Event = 59, Rules = CommandStarts.Rules(action) },
                });
                if (builder.Options.Leave.Contains(ViewerImport.All)) item.Note("You left viewers out. This welcome needs its viewer link.");
            }
            queues.Assign(command, action, item, Personal(command));
            item.Put(ActionStore.Id, ActionRole, action, wasOn: command.Enabled);
        }

        void Words(SourceCommand command, CommandDefinition made, ProfileImportDraft item, string? platform)
        {
            // Words that stand anywhere in a message have no "!" of their own in the other bot.
            var prefix = command.NeedsExclamation && !command.Wildcards ? "!" : "";
            made.Commands = [.. command.Triggers.Select(t => t.Trim()).Where(t => t.Length > 0)
                .Select(t => prefix.Length > 0 && !t.StartsWith('!') ? prefix + t : t).Distinct(StringComparer.OrdinalIgnoreCase)];
            made.Location = command.Wildcards ? CommandLocation.Anywhere : CommandLocation.Start;
            var routing = new CommandRouting { ShortestFirst = true };
            (made.ExtraRules ??= new CommandRules()).Routing = routing;
            made.ExtraRules.RequireReviewedAction = true;
            if (platform is not null) made.Sources = [platform];
            if (made.Commands.Count == 0) item.KeepOff("It has no words viewers could type.");
            if (command.Kind == "UserOnlyChatCommandModel") Owner(command, routing, item);

            var own = builder.IdOf(command.Id, ActionRole);
            foreach (var clash in CommandConflicts.Find(made, others, actions.Where(a => a.Id != own))) item.KeepOff(clash);
            foreach (var game in builder.Profile.ChatGames.Where(g => !games.Contains(g.Id) && made.Commands.Contains(g.Command, StringComparer.OrdinalIgnoreCase)))
                item.KeepOff($"Your chat game '{game.Name}' uses {game.Command} too. It stops answering when this command is on.");
            foreach (var off in others.Where(o => !o.Enabled && o.Commands.Any(w => made.Commands.Contains(w.Trim(), StringComparer.OrdinalIgnoreCase))))
                item.Note($"Your command '{off.Name}', which is off, has the same words.");
        }

        void Owner(SourceCommand command, CommandRouting routing, ProfileImportDraft item)
        {
            var accounts = command.ViewerId is { } viewer ? builder.Accounts.Find(viewer) : [];
            // An owner nobody has: without one, everybody could use the command.
            (routing.OwnerPlatform, routing.OwnerId) = accounts.Count > 0 ? accounts[0] : ("", "");
            if (accounts.Count == 0) item.KeepOff("It is for one viewer, and Cuebot cannot tell which one.");
            else if (accounts.Count > 1) item.Note($"It is for one viewer. In Cuebot it works with their {accounts[0].Platform} account.");
        }
    }

    private static string Named(SourceCommand command) =>
        !string.IsNullOrWhiteSpace(command.Name) ? command.Name : command.Triggers.FirstOrDefault(t => t.Trim().Length > 0) ?? MoveTexts.Words(command.Kind.Replace("CommandModel", "", StringComparison.Ordinal));
}

/// <summary>
/// The other bot let commands of one kind wait for each other, or whatever its setting said. Cuebot does that with queues
/// that run one action at a time.
/// </summary>
internal sealed class QueueImport(ProfileImportBuilder builder)
{
    /// <summary>Steps that show or play something.</summary>
    private static readonly HashSet<string> Shows = new(StringComparer.Ordinal)
    {
        "OverlayActionModel", "OvrStreamActionModel", "PolyPopActionModel", "SoundActionModel", "StreamingSoftwareActionModel", "TextToSpeechActionModel", "MusicPlayerActionModel",
        "TITSActionModel", "VoicemodActionModel", "VTubeStudioActionModel", "VTSPogActionModel", "LumiaStreamActionModel", "MtionStudioActionModel", "MeldStudioActionModel",
    };

    private readonly long _mode = builder.Source.Settings.Choice("CommandServiceLockType")?.Number ?? 0;
    private readonly bool _allUnlocked = builder.Source.Settings.Flag("UnlockAllCommands");
    private readonly SortedDictionary<string, string> _used = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, bool> _shows = [];
    private readonly bool _personal = ViewerPeople.Of(builder.Source, cancel: builder.Cancel).Welcomes.Count > 0;
    private readonly bool _pausesWelcomes = PausesWelcomes(builder.Source);
    private bool _welcomesWait;

    internal const string Welcome = "welcome";
    internal const string WelcomeNote = "Welcome commands share a separate queue so you can pause them together. If one needs to wait, they all run one at a time.";

    internal static bool IsWelcome(SourceCommand command) => command.Kind == "EventCommandModel" && command.EventType?.Number == 59;

    /// <summary>A step pauses or resumes the welcome commands on their own. The report asks the same question.</summary>
    internal static bool PausesWelcomes(SourceProfile profile) => profile.Commands.Where(CommandImport.HasAction)
        .SelectMany(c => c.Steps).SelectMany(s => s.All())
        .Any(s => s.Kind == "CommandActionModel" && s.Fields.Choice("ActionType")?.Number is 11 or 12);

    public void Assign(SourceCommand command, ActionDefinition action, ProfileImportDraft item, bool personal)
    {
        SourceReads.Same(builder.Source.Settings, "CommandServiceLockType", "UnlockAllCommands");
        if (personal || (_personal || _pausesWelcomes) && IsWelcome(command))
        {
            var waits = _personal || !(_allUnlocked || command.Unlocked || _mode == 4 || _mode == 2 && !ShowsSomething(command));
            // All welcomes share one queue. Keep it blocking if any of them needs to wait.
            _welcomesWait |= waits;
            action.Concurrent = !waits;
            action.Queue = builder.IdOf(Source, Welcome).ToString("D");
            item.Note(WelcomeNote);
            return;
        }
        if (_allUnlocked || command.Unlocked || _mode == 4)
        {
            action.Concurrent = true;
            return;
        }
        switch (_mode)
        {
            case 0:
                var title = CommandImport.IsChat(command) ? "Chat commands" : command.Kind == "CustomCommandModel" ? "Other commands" : MoveTexts.Words(command.Kind.Replace("CommandModel", "", StringComparison.Ordinal)) + "s";
                Use(command.Kind == "UserOnlyChatCommandModel" ? "ChatCommandModel" : command.Kind, title);
                break;
            case 2:
                if (ShowsSomething(command)) Use("shows", "Pictures and sounds");
                else action.Concurrent = true;
                break;
            case 1:
                item.Note("The other bot let commands run together when they had different kinds of steps. In Cuebot they wait for each other.");
                Use("all", "Commands");
                break;
            default:
                Use("all", "Commands");
                break;
        }

        void Use(string key, string name)
        {
            _used[key] = name;
            action.Queue = builder.IdOf(Source, key).ToString("D");
        }
    }

    internal static SourceId Source { get; } = new(SourceSection.Settings, "queues");

    public void Finish()
    {
        if (_used.Count == 0 && !_pausesWelcomes && !_welcomesWait) return;
        var item = builder.Item(Source, "Queues for imported actions", MoveGroup.Settings, "Queues");
        foreach (var (key, name) in _used)
        {
            var id = builder.IdOf(Source, key);
            item.Put(QueueStore.Id, key, new QueueDefinition { Id = id, Name = builder.NameFor(QueueStore.Id, id, $"{name} (imported)"), Blocking = true });
        }
        if (_pausesWelcomes || _welcomesWait)
            item.Put(QueueStore.Id, Welcome, new QueueDefinition { Id = builder.IdOf(Source, Welcome), Name = builder.WelcomeQueue, Blocking = _welcomesWait });
    }

    /// <summary>Itself, or a command it runs and waits for.</summary>
    private bool ShowsSomething(SourceCommand command)
    {
        using var reads = SourceReads.Pause();
        if (command.OwnId is not { } own) return Any(command);
        if (_shows.TryGetValue(own, out var known)) return known;
        _shows[own] = false;   // while looking: commands can call each other in a circle
        return _shows[own] = Any(command);

        bool Any(SourceCommand of) => of.Steps.SelectMany(s => s.All()).Any(s => Shows.Contains(s.Kind)
            || s.Kind == "CommandActionModel" && s.Fields.Choice("ActionType")?.Number == 0 && s.Fields.Flag("WaitForCommandToFinish")
                && s.Fields.Id("CommandID") is { } id && builder.FindCommand(id) is { } called && ShowsSomething(called));
    }
}
