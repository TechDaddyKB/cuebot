using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Settings, logins and what was hidden or unreadable.</summary>
public sealed partial class MoveReportBuilder
{
    private const string SettingsModel = "SettingsV3Model";

    /// <summary>The program behind a private address, which the list of destinations does not name.</summary>
    private static readonly Dictionary<string, string> Addresses = new(StringComparer.Ordinal)
    {
        ["OBSStudioServerIP"] = "OBS", ["VTubeStudioIPAddress"] = "VTube Studio", ["VeadotubeManualAddress"] = "Veadotube", ["WarudoWebSocketAddress"] = "Warudo",
        ["MeldStudioWebSocketAddress"] = "Meld Studio", ["DonorDriveCharityURL"] = "DonorDrive",
    };

    private long UnknownSettings => _profile.Report.Unknown.Where(u => u.Section == SourceSection.Settings && u.Type == SettingsModel).Sum(u => u.Count);

    private void Settings()
    {
        foreach (var (name, value) in _profile.Settings)
            if (SourceDetails.IsSet(SettingsModel, name, value) && _catalog.LookupSetting(SettingsModel, name) is { Reason: "setting_service_toggle_reconnect" or "secret_oauth_token", ReasonArg: { } service })
                _services.Add(Compact(service));

        var moderation = _profile.Settings.Count(f => ModerationImport.Mapped(f.Key));
        if (moderation > 0 || ViewerPeople.Of(_profile, cancel: _cancel).Strikes > 0)
        {
            var rules = Add(new Draft { Section = SourceSection.Settings, Group = MoveGroup.Settings, Name = ModerationImport.Name, Kind = "Settings", Count = moderation }, ModerationImport.Source);
            rules.Add(MoveOutcome.Differs, "", ModerationImport.Watch);
            Todo(rules, MoveTaskKind.Review, ModerationImport.Watch);
            ModerationImport.Read(_profile.Settings, null, id => _own.TryGetValue(id, out var c) && CommandImport.CanLink(c) ? id : null, text =>
            {
                rules.Add(MoveOutcome.NeedsYou, "", text);
                Todo(rules, MoveTaskKind.Review, text);
            });
        }
        long unused = 0;
        foreach (var (name, value) in _profile.Settings)
        {
            var entry = _catalog.LookupSetting(SettingsModel, name);
            if (ModerationImport.Mapped(name))
            {
                CountKind(entry);
                continue;
            }
            if (!SourceDetails.IsSet(SettingsModel, name, value))
            {
                CountKind(entry);
                unused++;
                continue;
            }
            var draft = Add(new Draft { Section = SourceSection.Settings, Group = MoveGroup.Settings, Name = SettingName(name, entry), Kind = "Setting" }, name switch
            {
                RegularHoursImport.Setting => new SourceId(SourceSection.Settings, name),
                "GameQueueSubPriority" => ViewerQueueImport.Source,
                _ => null,
            });
            if (_reads is not null && !UsesSetting(name, entry))
            {
                CountKind(entry);
                draft.Add(MoveOutcome.StaysOff, "", "No imported command, step or timer uses this setting. It stays in your backup.");
            }
            else if (name == "DelimitedArgumentsSeparator" && string.IsNullOrEmpty(value.Text))
            {
                CountKind(entry);
                draft.Add(MoveOutcome.Differs, "", "The list separator was empty. Cuebot uses the | character instead.");
            }
            else if (name is "GameQueueUserJoinedCommandID" or "GameQueueUserSelectedCommandID"
                && (_profile.Settings.Id(name) is not { } id || !_own.TryGetValue(id, out var command) || !ViewerQueueImport.TriggersOf(command, _profile).Any()))
            {
                CountKind(entry);
                draft.Add(MoveOutcome.NeedsYou, "", "Cuebot could not find the queue command in this backup. Choose an action for this trigger.");
            }
            else if (entry.Reason == "setting_service_port_reconnect" && !_services.Contains(Compact(entry.ReasonArg ?? "")))
            {
                // Every backup has a port for these programs, used or not.
                CountKind(entry);
                draft.Add(MoveOutcome.Ready, "", $"Only matters for {entry.ReasonArg}, and nothing here uses it.");
            }
            else if (entry.Reason == "setting_pick_audio_or_file" && value.Text is null)
            {
                CountKind(entry);
                draft.Add(MoveOutcome.Differs, "", "Belongs to a sound. Set the volume again when you pick the sound.");
            }
            else
            {
                if (value.Kind == SourceValueKind.Removed && OutcomeOf(entry) == MoveOutcome.NeedsYou) JudgeLogin(draft, name, entry);
                else Judge(draft, entry);
                draft.IsPartOfOthers = OutcomeOf(entry) <= MoveOutcome.Differs || entry.Reason == "setting_audio";
                Ask(draft, name, value, "");
                Codes(draft, value);
            }
        }
        if (UnknownSettings > 0)
            Add(new Draft { Section = SourceSection.Settings, Group = MoveGroup.Settings, Name = "Unrecognised settings", Kind = "Setting", Count = UnknownSettings })
                .Add(MoveOutcome.NeedsALook, "", "Cuebot cannot move these settings. Their names and values are private.");
        if (unused > 0)
            Add(new Draft { Section = SourceSection.Settings, Group = MoveGroup.Settings, Name = "Settings you did not use", Kind = "Setting", Count = unused }).Add(MoveOutcome.Ready, "", "They are empty, switched off or just as the other bot started with, so there is nothing to do.");
    }

    private bool UsesSetting(string name, ProfileDestinationEntry entry)
    {
        if (name == DeleteMessageRule.Setting)
            return _profile.Commands.Any(c => _planned.Contains(c.Id) && DeleteMessageRule.UsesSetting(c));
        return entry.Reason is not ("setting_timer_rules_planned" or "setting_command_rules_planned" or "setting_ad" or "setting_gifts"
            or "command_queue" or "setting_software_default_differs" or "setting_audio" or "personal_welcome") || _reads!.UsedSetting(_profile.Settings, name, _planned);
    }

    private static string SettingName(string name, ProfileDestinationEntry entry) => name switch
    {
        "StreamingPlatformAuthentications" => "Your streaming accounts",
        "PreMadeChatCommandSettings" => "Built-in chat commands",
        "OBSStudioServerPassword" => "OBS password",
        "CommandServiceLockType" => "Which commands can run together",
        "DefaultStreamingPlatform" => "Your usual streaming platform",
        "DefaultStreamingSoftware" => "Your usual streaming app",
        "ExplicitUserRoleRequirements" => "Who can use each command",
        "DelimitedArgumentsSeparator" => "How to split a list in a command",
        "GameQueueSubPriority" => "Subscribers first in the viewer queue",
        "GameQueueUserJoinedCommandID" => "Command for joining the viewer queue",
        "GameQueueUserSelectedCommandID" => "Command for being picked from the viewer queue",
        "LatestSpecialIdentifiersData" => "Recent values used in messages",
        "TwitchAuthenticationMigration" => "Old Twitch sign-in details",
        "SettingsBackupLocation" => "Where backups are saved",
        "TimerCommandsMinimumMessages" => "Chat messages needed between timers",
        _ when entry.Reason == "secret_oauth_token" => $"Sign-in for {entry.ReasonArg}",
        _ when entry.Reason == "secret_credential" => $"Private details for {entry.ReasonArg}",
        _ when Addresses.TryGetValue(name, out var program) => $"Address of {program}",
        _ => MoveTexts.Words(name.Replace("CommandID", "Command", StringComparison.Ordinal).Replace("ExcemptUserRole", "ExemptRoles", StringComparison.Ordinal)),
    };

    /// <summary>A setting that held a login: asks to sign in only where Cuebot has that service.</summary>
    private void JudgeLogin(Draft draft, string name, ProfileDestinationEntry entry)
    {
        CountKind(entry);
        var text = _catalog.FormatReason(entry);
        if (entry.Reason is "secret_oauth_token" or "secret_credential" && MoveTasks.CanConnect(entry.ReasonArg ?? ""))
        {
            draft.Add(MoveOutcome.NeedsYou, "", text);
            draft.Asks.Add(entry);
        }
        else if (Addresses.TryGetValue(name, out var program))
        {
            draft.Add(MoveOutcome.NeedsYou, "", text);
            _tasks.Add(MoveTaskKind.SignIn, MoveTasks.Connect(program));
        }
        else if (entry.Reason == "secret_platform_auth")
        {
            draft.Add(MoveOutcome.NeedsYou, "", text);   // the accounts are asked for one by one in Logins
        }
        else
        {
            draft.Add(MoveOutcome.StaysOff, "", text);
        }
    }

    private void Logins()
    {
        foreach (var account in _profile.Connections.Where(c => c.Streamer || c.Bot))
        {
            var platform = account.Platform.Name ?? "";
            if (!SupportedPlatforms.Contains(platform)) continue;
            _tasks.Add(MoveTaskKind.SignIn, $"Sign in to {platform} in Cuebot" + (account.Bot ? account.Streamer ? ", with your own account and your bot account." : ", with your bot account." : "."));
        }
        // An empty login still asks for nothing; a removed one inside a step belongs to its command.
        if (_profile.Report.RemovedLogins.Contains("PortName", StringComparer.Ordinal))
            _tasks.Add(MoveTaskKind.Look, "Cuebot does not send to serial devices. Their ports were left out.");
    }

    /// <summary>Items with a piece of text that was replaced because it looked like a login or key.</summary>
    private void HiddenTexts()
    {
        var hidden = new HashSet<Draft>();
        foreach (var redaction in _profile.Report.Redactions.Where(r => r.Reason != SecretReason.WebhookLink && r.Item.Section != SourceSection.Quotes))
            if (Owner(redaction.Item) is { } draft && hidden.Add(draft)) Hide(draft);
    }

    private void Hide(Draft draft)
    {
        draft.Add(MoveOutcome.NeedsYou, "", "Something in it looked like a key, password or private address and was taken out. Enter it again if it is needed.");
        Todo(draft, MoveTaskKind.EnterKey, "Enter the keys, passwords or private addresses again that were taken out of these items.");
    }

    /// <summary>The item a place inside it belongs to: "command/a0/c2" is in "command".</summary>
    private Draft? Owner(SourceId place)
    {
        for (var key = place.Key; ; key = key[..key.LastIndexOf('/')])
        {
            if (_byId.TryGetValue(place with { Key = key }, out var draft)) return draft;
            if (!key.Contains('/', StringComparison.Ordinal)) return null;
        }
    }

    private void Problems()
    {
        foreach (var problem in _profile.Report.Problems.Where(p => p.Code is SourceProblemCode.BadNumber or SourceProblemCode.BadValue or SourceProblemCode.TooDeep or SourceProblemCode.TypeMismatch))
            foreach (var draft in problem.Examples.Select(Owner).OfType<Draft>().Distinct())
                draft.Add(MoveOutcome.NeedsALook, "", problem.Code switch
                {
                    SourceProblemCode.BadNumber => "A number in it could not be read. It was left out, not guessed.",
                    SourceProblemCode.TooDeep => "It has too many steps inside each other. The deepest ones were left out.",
                    SourceProblemCode.TypeMismatch => "The backup says two different things about what this is.",
                    _ => "A part of it is not what Cuebot expected and was left out.",
                });
    }

    private IEnumerable<string> Notes()
    {
        if (_hasChatReplies)
            yield return "Check who sends replies in each chat. Cuebot uses the account you choose for that chat, either your own or your bot account.";
        var people = ViewerPeople.Of(_profile, cancel: _cancel);
        if (ViewerPreview?.NotesLeftOut == true) yield return "You left out viewer notes and titles. They stay in your backup.";
        else if (people.LongNotes > 0 && SkippedViewers is null) yield return $"{Many(people.LongNotes, "viewer")} with a long title or note. Cuebot keeps the first 200 characters of titles and 20,000 of notes.";
        if (people.Statistics > 0) yield return $"{Many(people.Statistics, "viewer")} with old statistics. These stay in your original backup.";
        if (SkippedViewers is not null) yield return "Viewers stay out. " + SkippedViewers;
        else if (people.Strikes > 0) yield return $"{Many(people.Strikes, "viewer")} with strikes. They follow one exact account ID. Existing or changed strikes stay as they are. Unmatched viewers wait.";
        if (ViewerPreview is { } preview)
        {
            foreach (var sum in preview.Points.Append(preview.Minutes).Append(preview.Strikes))
            {
                if (sum.Source == 0 && sum.LeftOut.Count == 0) continue;
                yield return $"{sum.Name} in the backup: {N(sum.Source)}. {N(sum.Written)} come over and {N(sum.Waiting)} wait.";
                foreach (var left in sum.LeftOut) yield return $"{sum.Name} that do not count: {N(left.Sum)}. {left.Why}";
            }
        }
        else
        {
            foreach (var left in people.Losses.Where(l => l.Currency == -3)) yield return $"Strikes that do not count: {N(left.Sum)}. {left.Why}";
        }
        if (people.BadStrikes > 0) yield return $"{Many(people.BadStrikes, "viewer")} with conflicting or out-of-range strike counts. Check these in your backup.";
        if (people.Commands > 0) yield return $"{Many(people.Commands, "viewer")} with personal commands. Personal welcomes wait for the viewer’s exact account ID and run one at a time with other welcomes. Check that each welcome has an action.";
        if (people.HasCommandLists) yield return "Old personal command lists stay behind. The account on each command decides who can use it.";
        if (people.HasLastUpdate) yield return "The last update of each viewer record stays behind. Cuebot uses last activity for YouTube checks.";
        if (people.HasRoles) yield return "Old roles and subscription tiers stay behind. Only current roles can give access.";
        if (people.HasAccountDates) yield return "Old account, follow and subscription dates stay behind. Cuebot uses current information from the platform.";
        if (people.Items > 0) yield return $"{Many(people.Items, "viewer")} with inventory items or stream passes. These stay in your original backup.";
        if (people.OtherAccounts > 0) yield return $"{Many(people.OtherAccounts, "extra account")} without a supported ID. Cuebot cannot add these links.";
        if (_hasSteps)
            yield return "If a program is not connected, or a scene, reward, person or file is missing, an imported action goes on with its next step, as in the other bot. The history then shows \"Carried on\".";
        var report = _profile.Report;
        if (report.MinutesWatched is { } minutes and >= 60)
            yield return $"Watch time of all viewers: {Many(minutes / 60, "hour")}, as the other bot estimated them.";
        foreach (var lost in report.Sums.Where(s => !s.IsKnown).GroupBy(s => s.Section))
            yield return $"{MoveTexts.Title(lost.Key)}: viewers still have amounts of {N(lost.Count())} that no longer exist in the other bot. They stay in your original backup.";
        foreach (var problem in report.Problems.GroupBy(p => (p.Section, Text: ProblemText(p.Code))).Where(g => g.Key.Text.Length > 0))
            yield return $"{MoveTexts.Title(problem.Key.Section)}: {N(problem.Sum(p => p.Count))} {problem.Key.Text}";
        if (report.Problems.Where(p => p.Code == SourceProblemCode.NamelessAccount).Sum(p => p.Count) is > 0 and var nameless)
            yield return $"{Many(nameless, "account")} without ID or name could not be used.";
        if (report.LeftOut.Count > 0)
            yield return $"Cuebot left out {Many(report.LeftOut.Sum(l => l.Count), "detail")} from older records or other services. Check your original backup for these.";
        if (report.RedactionCount > 0)
            yield return $"{N(report.RedactionCount)} pieces of text looked like a key, password or private address and were taken out."
                + (report.RedactionCount > report.Redactions.Count ? $" Only the first {N(report.Redactions.Count)} are matched to their items." : "");
    }

    private static string ProblemText(SourceProblemCode code) => code switch
    {
        SourceProblemCode.BadNumber => "numbers could not be read and were left out.",
        SourceProblemCode.BadDate => "dates could not be read and were left out.",
        SourceProblemCode.BadText or SourceProblemCode.BadValue => "details were damaged or unexpected and were left out.",
        SourceProblemCode.TooDeep => "steps were nested too deep and were left out.",
        SourceProblemCode.DuplicateId => "items shared an ID with another one. Check their individual results.",
        SourceProblemCode.DuplicateField => "details were saved twice. The last one counts.",
        SourceProblemCode.SumTooLarge => "totals are too large to add up exactly.",
        SourceProblemCode.LookupMismatch => "viewers had two different account IDs. The viewer's own data counts.",
        _ => "",
    };

    private static string Compact(string name) => string.Concat(name.Where(char.IsAsciiLetterOrDigit));
}
