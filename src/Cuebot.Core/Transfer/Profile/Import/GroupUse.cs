namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Which command groups and shared cooldowns something uses. The report and the import ask the same question.</summary>
internal sealed class GroupUse
{
    public const string EmptyGroup = "No command coming over is in this group, so it stays behind.";
    public const string UnusedTime = "Its own time stays behind, because no timer is in it.";
    public const string EmptyCooldown = "No command coming over uses this shared cooldown, so it stays behind.";
    public const string GroupComes = "Its commands carry the name of the group.";
    public const string CooldownComes = "Its time is written into every command that shares it.";

    private const string SameName = "These shared waits have the same name in Cuebot. Only the first time in the backup is used. Check the commands before switching them on.";
    private readonly Dictionary<string, SourceCooldownGroup> _first = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _duplicates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _groups = new(StringComparer.OrdinalIgnoreCase), _timers = new(StringComparer.OrdinalIgnoreCase), _cooldowns = new(StringComparer.OrdinalIgnoreCase);

    public static GroupUse Of(SourceProfile profile, IReadOnlySet<SourceId>? planned = null)
    {
        var use = new GroupUse();
        foreach (var group in profile.CooldownGroups)
            if (!use._first.TryAdd(group.Name.Trim(), group)) use._duplicates.Add(group.Name.Trim());
        var welcomes = ViewerPeople.Of(profile).Welcomes;
        var linked = CommandImport.LinkedCommands(profile, c => c.OwnId is { } id && welcomes.Contains(id));
        var seen = new HashSet<Guid>();
        foreach (var command in profile.Commands)
        {
            if (command.OwnId is { } id && !seen.Add(id)) continue;
            if (planned is not null && !planned.Contains(command.Id)) continue;
            if (!CommandImport.HasAction(command, profile) && !linked(command)) continue;
            Add(use._groups, command.Group);
            if (CommandImport.IsTimer(command)) Add(use._timers, command.Group);
            foreach (var rule in command.Requirements)
                if (rule.Kind == "CooldownRequirementModel" && rule.Fields.Choice("Type")?.Number is 2 or 3) Add(use._cooldowns, rule.Fields.Text("GroupName"));
        }
        return use;

        static void Add(HashSet<string> names, string? name)
        {
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name.Trim());
        }
    }

    /// <summary>Groups without their own timer travel inside the commands that survived the final choices.</summary>
    public void Describe(ProfileImportBuilder builder, IReadOnlyDictionary<SourceId, ProfileImportDraft> drafts)
    {
        foreach (var group in builder.Source.CommandGroups)
        {
            if (drafts.ContainsKey(group.Id)) continue;
            if (!IsUsed(group)) builder.Item(group.Id).Skip(EmptyGroup);
            else builder.Item(group.Id).ComesInside(HasUnusedTime(group) ? $"{GroupComes} {UnusedTime}" : GroupComes);
        }
        foreach (var cooldown in builder.Source.CooldownGroups)
            if (LeftOut(cooldown) is { } why) builder.Item(cooldown.Id).Skip(why);
            else builder.Item(cooldown.Id).ComesInside(CooldownComes);
    }

    public bool IsUsed(SourceCommandGroup group) => _groups.Contains(group.Name.Trim());
    public string? LeftOut(SourceCooldownGroup group)
    {
        var name = group.Name.Trim();
        if (!_cooldowns.Contains(name)) return EmptyCooldown;
        if (_first[name] != group) return SameName;
        return group.Seconds <= 0 ? "The shared wait has no positive duration, so it stays behind." : null;
    }

    public string? WaitProblem(SourceFields fields)
    {
        var type = fields.Choice("Type")?.Number;
        if (type is 0 or 1 && fields.Integer("IndividualAmount") < 0) return "There is no wait because the time in the backup is below zero.";
        if (type is not (2 or 3) || fields.Text("GroupName")?.Trim() is not { Length: > 0 } name) return null;
        if (_duplicates.Contains(name)) return SameName;
        return _first.TryGetValue(name, out var group) && group.Seconds > 0 ? null : "There is no shared wait for this command. The backup has no time set for its group.";
    }

    /// <summary>It has a time that no timer follows.</summary>
    public bool HasUnusedTime(SourceCommandGroup group) => group.TimerInterval > 0 && !_timers.Contains(group.Name.Trim());
}
