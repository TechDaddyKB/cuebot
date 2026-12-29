using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed class ModerationImport(ImportedViewers viewers) : IProfileImportPart
{
    internal static readonly SourceId Source = new(SourceSection.Settings, "autoModeration");
    internal const string Watch = "Check the rules and strike actions in Auto-moderation. Cuebot only watches until you turn it on.";
    internal const string Name = "Auto-moderation";
    public int Order => 25;

    internal static bool Mapped(string name) => name is "FilteredWords" or "BannedWords" ||
        name.StartsWith("Moderation", StringComparison.Ordinal) && name is not ("ModerationFollowEvent" or "ModerationFollowEventMaxInQueue"
            or "ModerationUseCommunityFilteredWords" or "ModerationFilteredWordsTimeout1MinuteOffenseCount" or "ModerationFilteredWordsTimeout5MinuteOffenseCount");

    internal static IEnumerable<Guid> Commands(SourceFields fields) =>
        Enumerable.Range(1, 3).Select(i => fields.Id("ModerationStrike" + ChatArgs.Invariant(i) + "CommandID")).OfType<Guid>();

    public void Plan(ProfileImportBuilder builder)
    {
        var people = ViewerPeople.Of(builder.Source, cancel: builder.Cancel);
        var moving = !builder.Options.Leave.Contains(ViewerImport.All) && viewers.Switched is null;
        if (!builder.Source.Settings.Any(f => Mapped(f.Key)) && !(moving && people.Strikes > 0)) return;
        var item = builder.Item(Source, Name, MoveGroup.Settings, "Settings");
        if (!builder.IsKnown(Source, ModerationStore.Id) && builder.Store(ModerationStore.Id).Read([ModerationStore.Id]).Count != 0)
        {
            item.Clash("You already have auto-moderation rules in Cuebot. They stay as they are.");
            return;
        }
        var excluded = moving && people.People.Any(p => p.Excluded) ? viewers.GroupName() : viewers.State.Group;
        var rules = Read(builder.Source.Settings, excluded, id =>
            builder.FindCommand(id) is { } c && !builder.Options.Leave.Contains(c.Id) && CommandImport.CanLink(c)
                ? builder.IdOf(c.Id, CommandImport.ActionRole) : null, item.Note);
        item.Note(Watch);
        item.Put(ModerationStore.Id, ModerationStore.Id, rules, ModerationStore.Id);
    }

    internal static AutoModSettings Read(SourceFields fields, string? excluded, Func<Guid, Guid?> action, Action<string> note)
    {
        var settings = new AutoModSettings
        {
            Mode = AutoModMode.WatchOnly, HasWatched = true, StrikeDays = 0, ResetStrikesAtStart = fields.Flag("ModerationResetStrikesOnLaunch"),
            Strikes = [new(), new(), new()],
        };
        for (var i = 0; i < settings.Strikes.Count; i++)
        {
            var field = "ModerationStrike" + ChatArgs.Invariant(i + 1) + "CommandID";
            if (fields.Id(field) is { } id) settings.Strikes[i].ActionId = action(id);
            if (fields.Text(field) is { Length: > 0 } && fields.PageId(field) != Guid.Empty && settings.Strikes[i].ActionId is null)
                note($"Choose the action for strike {ChatArgs.Invariant(i + 1)}. Its command could not be linked.");
        }

        Words(settings.Words, "FilteredWords");
        Words(settings.SevereWords, "BannedWords");
        // AutoModService.Import strips bans. The preview and the saved print must agree with it.
        settings.SevereWords.Action = AutoModAction.HideOnly;
        if (settings.SevereWords.Words.Count > 0) note("Banned words come over as severe words. Choose the consequence yourself. Cuebot never imports a ban.");
        Roles("FilteredWords", settings.Words, settings.SevereWords);
        settings.Links.Enabled = fields.Flag("ModerationBlockLinks");
        Roles("BlockLinks", settings.Links);
        Limit(settings.Capitals, "Caps");
        Limit(settings.Symbols, "Punctuation");
        if (!settings.Symbols.IsPercent) (settings.Emotes.Enabled, settings.Emotes.Limit) = (settings.Symbols.Enabled, settings.Symbols.Limit);
        if (settings.Capitals.Enabled || settings.Symbols.Enabled) note("Check capitals, symbols and emotes on sample messages. Cuebot counts them differently.");
        Roles("ChatText", settings.Capitals, settings.Symbols, settings.Emotes);
        var who = settings.WhoMayChat;
        const string participation = "ChatInteractiveParticipation";
        switch (fields["Moderation" + participation]?.Integer ?? (fields["Moderation" + participation] is null ? 0 : -1))
        {
            case 0: break;
            case >= 1 and <= 6 and var age: who.AccountHours = new[] { 1, 24, 168, 720, 4320, 8760 }[age - 1]; break;
            case >= 10 and <= 14 and var watch: who.WatchMinutes = new[] { 10, 30, 60, 120, 600 }[watch - 10]; break;
            case 19: who.FollowersOnly = true; break;
            case 20: who.SubscribersOnly = true; break;
            default: note("Cuebot cannot check this condition for joining chat. Who may chat stays off."); break;
        }
        // Regulars, VIPs and subscribers stood above followers there, so this never held them back.
        string[] above = who.FollowersOnly && !fields.Flag("ExplicitUserRoleRequirements") ? [BuiltInGroups.Regulars, BuiltInGroups.Vips, BuiltInGroups.Subscribers] : [];
        who.Enabled = who.AccountHours > 0 || who.WatchMinutes > 0 || who.FollowersOnly || who.SubscribersOnly;
        Roles(participation, who);
        who.Exempt = [.. who.Exempt.Union(above, StringComparer.OrdinalIgnoreCase)];
        settings.Normalize();
        return settings;

        void Words(WordsRule rule, string name)
        {
            var words = fields.List(name);
            rule.Words = AutoModSettings.Lines([.. words.Select(w => w.Text?.Replace(@"\S*", "*", StringComparison.Ordinal) ?? "")]);
            rule.Enabled = rule.Words.Count > 0;
            if (words.Count != rule.Words.Count || fields[name] is { Kind: not (SourceValueKind.List or SourceValueKind.None) })
                note($"Check {MoveTexts.Words(name)}. Some entries were repeated, unreadable or over the limit.");
        }

        void Limit(CountRule rule, string part)
        {
            var name = "Moderation" + part + "Block";
            rule.IsPercent = fields.Flag(name + "IsPercentage", true);
            // It never took a share of messages under five characters.
            rule.MinLength = rule.IsPercent ? 5 : 0;
            var value = fields[name + "Count"];
            var limit = value?.Integer ?? (value is null ? 0 : -1);
            if (limit < 0 || limit > (rule.IsPercent ? 100 : 500))
            {
                note($"Check the {part} limit. It is outside Cuebot’s range, so the rule stays off.");
                limit = 0;
            }
            // It stopped a message that reached the number. Cuebot stops one that goes over it.
            rule.Enabled = limit > 0;
            rule.Limit = Math.Max(0, (int)limit - 1);
        }

        void Roles(string part, params AutoModRule[] rules)
        {
            var name = "Moderation" + part;
            var role = fields[name + "ExcemptUserRole"];
            var number = role?.Integer ?? (role is null ? 800 : -1);
            // "This role and the ones above it", or with the other setting only this role. VIP was below subscriber.
            var only = fields.Flag("ExplicitUserRoleRequirements");
            string[]? groups = number switch
            {
                100 or >= 800 => [],
                300 when only => [BuiltInGroups.Followers],
                400 when only => [BuiltInGroups.Regulars],
                500 when only => [BuiltInGroups.Vips],
                300 => [BuiltInGroups.Followers, BuiltInGroups.Regulars, BuiltInGroups.Vips, BuiltInGroups.Subscribers],
                400 => [BuiltInGroups.Regulars, BuiltInGroups.Vips, BuiltInGroups.Subscribers],
                500 => [BuiltInGroups.Vips, BuiltInGroups.Subscribers],
                600 or 601 => [BuiltInGroups.Subscribers],
                _ => null,
            };
            if (number > 800 && rules.Any(r => r.Enabled)) note($"Moderators were not exempt from {MoveTexts.Words(part)}. Cuebot never checks what moderators write.");
            if (groups is null) note($"Choose who is exempt from {MoveTexts.Words(part)}. The rule stays off until you check.");
            foreach (var rule in rules)
            {
                if (number == 100 || groups is null) rule.Enabled = false;
                rule.Strike = fields.Flag(name + "ApplyStrikes", rule.Strike);
                rule.Exempt = [.. groups ?? []];
                if (excluded is not null) rule.Exempt.Add(excluded);
            }
        }
    }
}

internal sealed class ModerationStore(AutoModService mod) : IImportStore
{
    internal const string Id = "autoModeration";
    private static readonly string Defaults = ImportJson.Write(new AutoModSettings());
    public string Kind => Id;
    public string Title => "auto-moderation";
    internal bool UsesAny(HashSet<string> gone) => mod.Settings.Strikes.Any(s => s.ActionId is { } id && gone.Contains(id.ToString("D")));
    public string Name(string key, string json) => ModerationImport.Name;
    public string Print(string json) => ImportJson.Hash(json);
    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var now = ImportJson.Write(mod.Settings);
        return now == Defaults ? new Dictionary<string, string>() : new Dictionary<string, string> { [Id] = now };
    }

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var write = writes.Single();
        mod.ExchangeSettings(s =>
        {
            var json = ImportJson.Write(s);
            if ((json == Defaults ? null : json) != write.Before) throw new ImportStaleException();
        },
            write.After is null ? new() : ImportJson.Read<AutoModSettings>(write.After), write.Restoring);
        return Task.CompletedTask;
    }

    public Exception? TrySave() => mod.TrySaveSettings();
}
