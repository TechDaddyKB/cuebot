using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Commands of every kind: their type, start, rules, steps, text codes and the commands they run.</summary>
public sealed partial class MoveReportBuilder
{
    private const string RecordPrefix = "Record:";
    internal const string ViewerTargetNote = "When Run action checks this command’s rules, it runs only for the last viewer to join. Only that viewer pays. In chat it runs for each viewer.";

    internal const string InventoryCode = "Inventories do not come over, so Cuebot cannot answer this text code.";

    internal static string? TierProblem(SourceFields fields, bool exact)
    {
        var list = fields.List("UserRoleList");
        var checksTier = list.Count == 0 ? fields.Choice("UserRole")?.Number is 600 or 601 : list.Any(r => r.Choice?.Number is 600 or 601);
        if (!checksTier) return null;
        var tier = fields["SubscriberTier"] is { } value ? value.Integer : 1;
        if (tier is null or < 1 or > 3) return "Cuebot does not recognise the subscriber tier for this command. It stays off.";
        return exact && tier < 3 ? "This command needs one exact subscriber tier. Cuebot would also let higher tiers in, so it stays off." : null;
    }

    internal static bool BadCost(SourceFields fields) => fields["MinAmount"]?.Integer is not (>= 0 and <= int.MaxValue)
        || fields.Choice("RequirementType")?.Number == 2 && (fields["MaxAmount"]?.Integer is not (>= 0 and <= int.MaxValue) || fields.Integer("MaxAmount") < fields.Integer("MinAmount"));

    private readonly Dictionary<Guid, Draft> _commands = [];
    private readonly List<(Draft Caller, Guid Called)> _calls = [];
    private bool? _pausesWelcomes;
    private bool _gameStays;
    private Import.GroupUse? _groupUse;
    private Import.GroupUse Groups => _groupUse ??= Import.GroupUse.Of(_profile, _reads is null ? null : _planned);

    private void Commands()
    {
        var viewers = Import.ViewerPeople.Of(_profile, cancel: _cancel);
        var linked = Import.CommandImport.LinkedCommands(_profile, c => c.OwnId is { } id && viewers.Welcomes.Contains(id) && _own.GetValueOrDefault(id) == c);
        if (viewers.ConflictingWelcomes > 0 || viewers.Welcomes.Any(id => !_own.TryGetValue(id, out var c) || !Import.CommandImport.CanLink(c)))
            _tasks.Add(MoveTaskKind.Review, "Check personal welcomes. Some viewers have conflicting commands or a missing action.", "Viewers");
        foreach (var command in _profile.Commands)
        {
            _cancel.ThrowIfCancellationRequested();
            var draft = Add(new Draft
            {
                Section = SourceSection.Commands, Group = GroupOf(command), Name = Named(command.Name), Kind = KindOf(command), Detail = DetailOf(command),
            }, command.Id);
            if (command is { IsKnown: true, Kind: "CustomCommandModel" } && !Import.CommandImport.HasAction(command, _profile) && !linked(command))
                draft.Add(MoveOutcome.StaysOff, "", Import.CommandImport.Unlinked);
            if (command.OwnId is { } own && !_commands.TryAdd(own, draft))
            {
                const string duplicate = "Two commands have the same ID. Check which one should run.";
                draft.Add(MoveOutcome.NeedsALook, "", duplicate);
                _commands[own].Add(MoveOutcome.NeedsALook, "", duplicate);
            }
            if (command.OwnId is { } id && viewers.Welcomes.Contains(id) && Import.CommandImport.CanLink(command))
                draft.Add(MoveOutcome.Differs, "Start", "This welcome runs for the linked viewer’s first words, only after an account ID matches. " + Import.QueueImport.WelcomeNote);
            if (_reads is not null && Import.CommandImport.IsTimer(command) && _planned.Contains(command.Id) &&
                (!_reads.TimerSchedules.TryGetValue(command.Id, out var schedule) || !_planned.Contains(schedule)))
                draft.Add(MoveOutcome.NeedsALook, "Start", "The action comes over without its schedule and choice of platform from this backup. Check its timer group.");
            _gameStays = false;
            if (Import.GameMapping.IsGame(command) && !Import.GameMapping.Supports(command))
            {
                // Nothing in its settings or replies can be checked in Cuebot.
                draft.Close(MoveOutcome.StaysOff, Import.GameImport.WhyNoGame(command));
            }
            else if (Import.GameMapping.IsGame(command))
            {
                var mapping = new Import.GameMapping(_profile, command, id => _profile.Currencies.Count(c => c.OwnId == id) == 1 ? id.ToString("D") : null);
                _gameStays = mapping.Read() is null;
                if (_gameStays) draft.Add(MoveOutcome.NeedsYou, "Game", Import.GameImport.Skipped);
                else Todo(draft, MoveTaskKind.Review, Import.GameImport.Check);
                foreach (var text in mapping.Review.Distinct(StringComparer.Ordinal))
                {
                    draft.Add(MoveOutcome.NeedsYou, "Game", text);
                    Todo(draft, MoveTaskKind.Review, text);
                }
            }
            Command(draft, command, "", Import.GameMapping.IsGame(command));
        }
    }

    /// <param name="game">A game or a reply inside one: <see cref="Import.GameMapping"/> has said what happens to its rules and replies.</param>
    private void Command(Draft draft, SourceCommand command, string inside, bool game)
    {
        _names.BeginCommand(command);
        if (command.Steps.Count == 0 && command.Kind is "ChatCommandModel" or "TimerCommandModel" or "EventCommandModel" or "ActionGroupCommandModel")
            draft.Add(MoveOutcome.NeedsALook, inside, "This command has no steps. Check what it should do.");
        if (!command.Enabled) draft.Add(MoveOutcome.StaysOff, inside, "This command was switched off. It will stay off.");
        if (!command.IsKnown) draft.Add(MoveOutcome.NeedsALook, inside, "Cuebot does not know this kind of command.");
        else if (game && (inside.Length > 0 || _gameStays)) CountKind(_catalog.Lookup(DestinationArea.RecordType, RecordPrefix + command.Kind));
        else Judge(draft, _catalog.Lookup(DestinationArea.RecordType, RecordPrefix + command.Kind), inside, silentWhenReady: true);
        if (Import.CommandStarts.Problem(command) is { } startProblem) draft.Add(MoveOutcome.NeedsYou, inside + "Start", startProblem);
        if (Import.QueueImport.IsWelcome(command) && (_pausesWelcomes ??= Import.QueueImport.PausesWelcomes(_profile) || Import.ViewerPeople.Of(_profile).Welcomes.Count > 0))
            draft.Add(MoveOutcome.Differs, inside + "Start", Import.QueueImport.WelcomeNote);
        if (command.Kind == "EventCommandModel")
            Judge(draft, command.EventType is { Number: >= 0 and <= int.MaxValue } start ? _catalog.LookupEvent((int)start.Number) : _catalog.Lookup(DestinationArea.Event, ""), inside + "Event");

        foreach (var rule in command.Requirements)
        {
            var where = inside + (rule.IsKnown ? $"Rule ({MoveTexts.Words(rule.Kind.Replace("RequirementModel", "", StringComparison.Ordinal))})" : "Rule");
            if (rule.Kind == "CooldownRequirementModel" && Groups.WaitProblem(rule.Fields) is { } wait)
            {
                CountKind(_catalog.LookupRequirement(rule.Kind));
                draft.Add(MoveOutcome.NeedsALook, where, wait);
            }
            else if (rule.IsKnown && (game || Import.RuleProblem.IsUnset(rule))) CountKind(_catalog.LookupRequirement(rule.Kind));
            else if (game || Import.RuleProblem.Of(command, rule, _profile).ToArray() is not { Length: > 0 } problems)
            {
                if (rule.IsKnown) Judge(draft, _catalog.LookupRequirement(rule.Kind), where);
                else draft.Add(MoveOutcome.NeedsALook, where, "Cuebot does not know this rule. Without it, the wrong people could use the command.");
            }
            else
            {
                // What Cuebot does with rules of this kind is no promise for this one.
                CountKind(_catalog.LookupRequirement(rule.Kind));
                foreach (var problem in problems) draft.Add(MoveOutcome.StaysOff, where, problem.Why);
            }
            var fields = rule.Fields;
            if (rule.Kind == "ThresholdRequirementModel" && fields.Integer("Amount") > 1 && fields.Flag("RunForEachUser"))
                draft.Add(MoveOutcome.Differs, where, ViewerTargetNote);
            if (rule.Kind == Import.DeleteMessageRule.Kind && Import.DeleteMessageRule.NoteOf(command, fields, _profile.Settings) is { } deletes)
            {
                draft.Add(MoveOutcome.Differs, where, deletes);
                if (deletes == Import.DeleteMessageRule.Note && (_reads is null || _planned.Contains(command.Id)))
                {
                    draft.Add(MoveOutcome.NeedsYou, where, Import.DeleteMessageRule.Review);
                    Todo(draft, MoveTaskKind.Review, Import.DeleteMessageRule.Review);
                }
            }
            Ask(draft, fields, where);
            Details(draft, fields, where);
        }
        if (!Import.GameMapping.IsGame(command) && command.Requirements.Count(r => r.Kind == "ThresholdRequirementModel" && r.Fields.Integer("Amount") > 1) > 1)
            draft.Add(MoveOutcome.StaysOff, inside.TrimEnd(',', ' '), Import.RuleProblem.Targets.Why);
        Steps(draft, command.Steps, inside + "Step ");
        // Command names, rule names and reward identifiers are literals. Costs and feedback settings are numbers.
        Ask(draft, command.Fields, inside);
        Details(draft, command.Fields, inside.TrimEnd(',', ' '));

        _names.EndCommand();
        var number = 0;
        foreach (var inner in command.Inner().Where(c => !_untouched.Contains(c))) Command(draft, inner, $"{inside}Inside {(++number).ToString(CultureInfo.InvariantCulture)}, ", game);
    }

    private void Steps(Draft draft, IReadOnlyList<SourceStep> steps, string prefix, bool detailsOnly = false)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var number = prefix + (i + 1).ToString(CultureInfo.InvariantCulture);
            var where = $"{number} ({StepDestinations.Title(step)})";
            Details(draft, step.Fields, where);
            if (detailsOnly || !step.Enabled && step.IsKnown)
            {
                Steps(draft, step.Children, number + ".", detailsOnly: true);
                if (detailsOnly) continue;
                // It does nothing in the other bot either, so it cannot make the command worse.
                draft.Add(MoveOutcome.Ready, where, "Switched off in the other bot. It stays switched off and was not judged.");
                continue;
            }
            var spoken = Speech(draft, step, where);
            foreach (var entry in spoken ? [] : _steps.Find(step))
            {
                Judge(draft, entry, where);
                // Cuebot asks for approval of these even where it has the same step.
                if (!entry.IsKnown || OutcomeOf(entry) >= MoveOutcome.NeedsYou) continue;
                if (ReviewOf(step.Risk) is { } what)
                {
                    draft.Add(MoveOutcome.NeedsYou, where, _catalog.FormatReason(what));
                    draft.Asks.Add(what);
                }
                else if (ApprovalOf(entry) is { } kind)
                {
                    var mode = step.Fields["ShowWidget"]?.Flag switch { true => "Show", false => "Hide", _ => null };
                    draft.Add(MoveOutcome.NeedsYou, where, StepApproval.Reason(kind, mode) + " Read the step and approve it.");
                }
            }
            CheckSetup(draft, step, where);
            foreach (var check in _steps.Checks(step))
            {
                draft.Add(check.Outcome, where, check.Text);
                if (check.Outcome == MoveOutcome.NeedsYou) Todo(draft, check.Task, check.Text);
            }
            if ((Import.LocalReview.Problem(step) ?? Import.CommandStep.Problem(step, _profile, id => _own.GetValueOrDefault(id))) is { } problem) draft.Add(MoveOutcome.NeedsYou, where, problem);
            if (step.Kind == "SoundActionModel" && step.Fields.Integer("ActionType") != 1 && NoOutput(step)) draft.Add(MoveOutcome.NeedsYou, where, Import.AudioSteps.MissingDevice);
            if ((Import.LocalReview.Difference(step) ?? Import.QueueSteps.Difference(step, _profile.Settings)) is { } note) draft.Add(MoveOutcome.Differs, where, note);
            if (Import.LocalReview.MissingFile(step) is { } missing)
            {
                draft.Add(MoveOutcome.NeedsYou, where, missing);
                Todo(draft, MoveTaskKind.PickFile, missing);
            }
            if (step.Risk.HasFlag(SourceRisk.PageCode) && !OverlayStepPlan.Temporary(step.Fields.Map("OverlayItemV3")))
                draft.Add(MoveOutcome.Differs, where, "This overlay has its own page code. Cuebot cannot tell yet if you changed it. Your changes stay off until you read them.");
            _hasSteps |= step.IsKnown && !draft.IsClosed;
            if (step.IsKnown && !draft.IsClosed) _services.Add(Compact(step.Kind[..^"ActionModel".Length]));
            // The speech rule asks about the service itself, once for all steps.
            Ask(draft, step.Fields, where, spoken ? "ProviderType" : "");
            StepCodes(draft, step);
            if (step.Kind == "CommandActionModel" && step.Fields.Choice("ActionType")?.Number == 0) Call(draft, step, where);
            Steps(draft, step.Children, number + ".");
        }
    }

    private void CheckSetup(Draft draft, SourceStep step, string where)
    {
        var fields = step.Fields;
        if (step.Kind == "ConditionalActionModel" && (fields.Choice("Operator") is null || fields.List("Clauses").Count == 0
            || fields.List("Clauses").Any(c => c.Fields.Choice("ComparisionType") is null)))
            draft.Add(MoveOutcome.NeedsALook, where, "Part of the condition is missing. Check when this step should run.");
        if (step.Kind == "ConsumablesActionModel" && fields.Id("CurrencyID") is not null && Import.ViewerSteps.LinkProblem(fields, _profile, _links) is { } link)
            draft.Add(MoveOutcome.NeedsYou, where, link);
        if (step.Kind == "ConsumablesActionModel" && fields.Id("CurrencyID") is not null && fields.Choice("ActionType")?.Number is 3 or 5 or 6)
        {
            const string review = "Check and approve changes to many viewers’ points before running this step.";
            draft.Add(MoveOutcome.NeedsYou, where, review);
            Todo(draft, MoveTaskKind.Review, review);
        }

        var service = step.Kind switch
        {
            "StreamlabsActionModel" => "Streamlabs",
            "DiscordActionModel" when fields.Choice("ActionType")?.Number is 0 or 3 => "Discord",
            "VTubeStudioActionModel" => "VTube Studio",
            "LumiaStreamActionModel" => "Lumia Stream",
            "MeldStudioActionModel" => "Meld Studio",
            "PolyPopActionModel" => "PolyPop",
            "TITSActionModel" => "T.I.T.S.",
            "VeadotubeActionModel" => "Veadotube",
            "StreamingSoftwareActionModel" => _steps.SoftwareTarget(fields) switch
            {
                1 => "OBS", 3 => "Streamlabs Desktop", 4 => "Meld Studio", _ => null,
            },
            _ => null,
        };
        if (service is null || draft.IsClosed) return;
        _services.Add(Compact(service));
        var connect = MoveTasks.Connect(service);
        draft.Add(MoveOutcome.NeedsYou, where, connect);
        Todo(draft, MoveTaskKind.SignIn, connect);
    }

    /// <summary>What Cuebot's own step can do that needs approval. Where there are more steps, one with a file is only made when a file is set, which the risk of the step tells.</summary>
    private static StepApprovalKind? ApprovalOf(ProfileDestinationEntry entry) => entry.Targets.Where(t => t.Kind == DestinationKind.SubAction)
        .Select(t => StepApproval.KindOf(t.Id)).FirstOrDefault(k => k is not null && (k != StepApprovalKind.File || entry.Targets.Count == 1));

    private ProfileDestinationEntry? ReviewOf(SourceRisk risk) => risk switch
    {
        _ when risk.HasFlag(SourceRisk.Input) => _catalog.Lookup(DestinationArea.Action, "4:Input/0 Click, key"),
        _ when risk.HasFlag(SourceRisk.File) => _catalog.Lookup(DestinationArea.Action, "13:File/0 Save"),
        _ => null,   // the other risky steps need the streamer by their own rule
    };

    private void Call(Draft draft, SourceStep step, string where)
    {
        if (step.Fields.Id("CommandID") is { } id) _calls.Add((draft, id));
        else if (string.IsNullOrEmpty(step.Fields.Text("PreMadeType"))) draft.Add(MoveOutcome.NeedsALook, where, "No command is chosen in this step.");
        else draft.Add(MoveOutcome.NeedsALook, where, "It runs a built-in command of the other bot. Look for the same one in Cuebot.");
    }

    /// <summary>A command that runs another one works only as well as that one does, however long the chain is.</summary>
    private void FollowCalls()
    {
        _calls.RemoveAll(c => c.Caller.IsClosed);
        var callers = _calls.Where(c => _commands.ContainsKey(c.Called)).ToLookup(c => _commands[c.Called], c => c.Caller);
        foreach (var (caller, called) in _calls)
            if (!_commands.TryGetValue(called, out var target)) caller.Add(MoveOutcome.NeedsALook, "", "It runs a command that is no longer in this backup.");
            else if (_reads is not null && target.Id is { } id && !_planned.Contains(id))
                caller.Add(MoveOutcome.NeedsALook, "", "Check the action it runs. The other command from this backup is not being imported.");
        if (_calls.Count == 0) return;
        CheckChains(callers);
        var own = _drafts.ToDictionary(d => d, d => d.Outcome);
        var changed = new Queue<Draft>(_commands.Values.Where(d => d.Outcome > MoveOutcome.Ready));
        while (changed.TryDequeue(out var called))
            foreach (var caller in called.IsClosed ? [] : callers[called])
                if (caller.Outcome < called.Outcome)
                {
                    caller.Raise(called.Outcome);
                    changed.Enqueue(caller);
                }
        foreach (var (caller, id) in _calls.Distinct())
            if (_commands.TryGetValue(id, out var called) && called != caller && !called.IsClosed && called.Outcome > own[caller])
                caller.Add(called.Outcome, "", $"It runs \"{called.Name}\", and for that one the answer is: {MoveTexts.Title(called.Outcome)}.");
    }

    // Work backwards from commands that call nobody. Anything left calls into a loop.
    private void CheckChains(ILookup<Draft, Draft> callers)
    {
        var pending = _calls.Where(c => _commands.ContainsKey(c.Called)).CountBy(c => c.Caller).ToDictionary();
        var depth = new Dictionary<Draft, int>();
        var leaves = new Queue<Draft>(_commands.Values.Where(d => !pending.ContainsKey(d)));
        while (leaves.TryDequeue(out var target))
        {
            _cancel.ThrowIfCancellationRequested();
            foreach (var caller in callers[target])
            {
                depth[caller] = Math.Max(depth.GetValueOrDefault(caller), depth.GetValueOrDefault(target) + 1);
                if (--pending[caller] != 0) continue;
                if (depth[caller] > Actions.ActionEngine.MaxDepth)
                    caller.Add(MoveOutcome.NeedsALook, "", "This chain of commands is too long. Cuebot may stop before it finishes.");
                leaves.Enqueue(caller);
            }
        }
        foreach (var (caller, remaining) in pending)
            if (remaining > 0) caller.Add(MoveOutcome.NeedsALook, "", "These commands can call each other in a loop. Check where the loop should stop.");
    }

    /// <summary>Numbers that meant something else in older versions are asked, never guessed.</summary>
    private void Ask(Draft draft, SourceFields fields, string where, string answered = "")
    {
        if (fields.HasUnreadDetails || fields.Kind == SourceStep.Unknown)
            draft.Add(MoveOutcome.NeedsALook, where, "Cuebot could not read all the options here. Check them in the other bot.");
        // A mode that has no random voice does not use this list.
        var skipVoices = fields.Choice("ActionType") is { IsUncertain: false } && fields["RandomVoiceType"] is not null;
        foreach (var (name, value) in fields)
        {
            if (name == "RandomVoiceType" && skipVoices || name == answered) continue;
            Ask(draft, name, value, where);
        }
    }

    private void Ask(Draft draft, string name, SourceValue value, string where)
    {
        if (value.Choice is { Name: null, IsUncertain: false })
            draft.Add(MoveOutcome.NeedsALook, where, "Cuebot does not recognise one of the choices saved here.");
        if (value.Choice is { IsUncertain: true } choice)
        {
            var question = $"What did you choose for \"{MoveTexts.Words(name)}\": {string.Join(" or ", choice.Meanings.Select(MoveTexts.Words))}? The backup does not say which.";
            draft.Add(MoveOutcome.NeedsYou, where, question);
            Todo(draft, MoveTaskKind.Question, question);
        }
        foreach (var item in value.Items) Ask(draft, name, item, where);
        if (value.Kind == SourceValueKind.Map) Ask(draft, value.Fields, where);
    }

    private void StepCodes(Draft draft, SourceStep step)
    {
        var fields = step.Fields;
        var mode = fields.Choice("ActionType")?.Number;
        foreach (var (name, value) in fields)
        {
            var resolved = step.Kind switch
            {
                "ChatActionModel" => name == "ChatText" || name == "WhisperUserName" && fields.Flag("IsWhisper"),
                "CommandActionModel" => name == "Arguments" && mode is 0 or 10,
                "CounterActionModel" => name == "Amount" && mode != 1,
                "SpecialIdentifierActionModel" => name == "ReplacementText",
                "SoundActionModel" => name == "FilePath" && mode is null or 0,
                "TextToSpeechActionModel" => name == "Text",
                "FileActionModel" => name == "FilePath" || name == "TransferText" && mode is 0 or 1 or 7 or 8 or 9
                    || name == "LineIndex" && mode is 3 or 5 or 7 || name == "SearchText" && mode is 12 or 13,
                "ExternalProgramActionModel" => name is "FilePath" or "Arguments",
                "WebRequestActionModel" => name is "Url" or "CustomHeaders" || name == "RequestBody" && fields.Choice("HttpMethod")?.Number is 1 or 2,
                "ModerationActionModel" => name == "TimeoutAmount" && mode == 0 || name == "TargetUsername" && mode is 0 or 1 or 3 or 4 or 5 or 6 or 7 or 8
                    || name == "ModerationReason" && mode is 0 or 1 or 3 or 4 or 7,
                "ConsumablesActionModel" => name == "Amount" && mode is >= 0 and <= 5 || name == "Username" && mode is 2 or 4,
                "ScriptActionModel" => false, // Code is kept verbatim for review. Never substitute viewer input into code.
                _ => name is not ("SpecialIdentifierName" or "OutputDevice"),
            };
            if (resolved) Codes(draft, value);
        }
    }

    private void Codes(Draft draft, SourceFields fields)
    {
        foreach (var (name, value) in fields) Codes(draft, value, name is "Script" or "Javascript" or "HTML" or "CSS" or "Head");
    }

    private void Codes(Draft draft, SourceValue value, bool isCode = false)
    {
        if (draft.IsClosed) return;
        if (value.Text is { } text)
        {
            foreach (System.Text.RegularExpressions.Match match in TextCodes.Code().Matches(text))
            {
                var (name, status, _) = TextCodes.Read(match, text, _names);
                if (draft.TextCodes.ContainsKey(name)) continue;
                if (isCode && status == TextCodeStatus.Unknown) continue;   // programs use the dollar sign for their own things
                draft.TextCodes[name] = status;
                switch (status)
                {
                    case TextCodeStatus.Differs:
                        draft.Add(MoveOutcome.Differs, "$" + name, "Cuebot has this text code in another form. Check what it says.");
                        break;
                    case TextCodeStatus.NotYet:
                        draft.Add(MoveOutcome.Later, "$" + name, name.EndsWith("usernotes", StringComparison.Ordinal) ? "Viewer notes are private. Cuebot leaves this code as text."
                            : _names.IsInventory(name) ? InventoryCode : "Cuebot cannot answer this text code yet.");
                        break;
                    case TextCodeStatus.Unknown:
                        draft.Add(MoveOutcome.NeedsALook, "$" + name, "Cuebot does not know this text code. It may be ordinary text.");
                        break;
                }
            }
        }
        foreach (var item in value.Items) Codes(draft, item, isCode);
        if (value.Kind == SourceValueKind.Map) Codes(draft, value.Fields);
    }

    private static string Named(string name) => MoveTexts.Line(name) is { Length: > 0 } text ? text : "(no name)";

    private static MoveGroup GroupOf(SourceCommand command) => command.Kind switch
    {
        _ when command.IsGame || command.Kind.EndsWith("GameCommandModel", StringComparison.Ordinal) => MoveGroup.Games,
        "ChatCommandModel" or "UserOnlyChatCommandModel" => MoveGroup.ChatCommands,
        "ActionGroupCommandModel" => MoveGroup.ActionGroups,
        "TimerCommandModel" => MoveGroup.Timers,
        "EventCommandModel" => MoveGroup.Events,
        "WebhookCommandModel" or "StreamlootsCardCommandModel" or "CrowdControlEffectCommandModel" => MoveGroup.ServiceCommands,
        "TwitchBitsCommandModel" or "KickKicksCommandModel" or "TwitchCustomPowerUpCommandModel" or "TrovoSpellCommandModel" => MoveGroup.Rewards,
        _ when command.Kind.EndsWith("ChannelPointsCommandModel", StringComparison.Ordinal) => MoveGroup.Rewards,
        _ => MoveGroup.OtherCommands,
    };

    private static string KindOf(SourceCommand command) => command.Kind switch
    {
        SourceCommand.Unknown => "Unknown kind of command",
        "UserOnlyChatCommandModel" => "Chat command for one viewer",
        "CustomCommandModel" when command.Embedded => "Command used by another item",
        _ => MoveTexts.Words(command.Kind.Replace("CommandModel", "", StringComparison.Ordinal)),
    };

    private static string DetailOf(SourceCommand command)
    {
        var parts = new List<string>();
        if (command.Triggers.Count > 0)
            parts.Add(string.Join(", ", command.Triggers.Take(5).Select(t => (command.NeedsExclamation ? "!" : "") + MoveTexts.Line(t, 40))) + (command.Triggers.Count > 5 ? ", …" : ""));
        if (command.EventType?.Name is { } start) parts.Add(MoveTexts.Words(start));
        if (command.Group is { } group) parts.Add($"Group {MoveTexts.Line(group, 60)}");
        if (!command.Enabled) parts.Add("Switched off in the other bot");
        return string.Join(" · ", parts);
    }
}
