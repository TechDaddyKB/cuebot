namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Which command groups and shared cooldowns something uses. The report and the import ask the same question.</summary>
internal sealed class GroupUse
{
    public const string EmptyGroup = "No command is in this group, so it stays behind.";
    public const string UnusedTime = "Its own time stays behind, because no timer is in it.";
    public const string EmptyCooldown = "No command uses this shared cooldown, so it stays behind.";
    public const string GroupComes = "Its commands carry the name of the group.";
    public const string CooldownComes = "Its time is written into every command that shares it.";

    private readonly HashSet<string> _groups = new(StringComparer.OrdinalIgnoreCase), _timers = new(StringComparer.OrdinalIgnoreCase), _cooldowns = new(StringComparer.OrdinalIgnoreCase);

    public static GroupUse Of(SourceProfile profile)
    {
        var use = new GroupUse();
        foreach (var command in profile.Commands)
        {
            Add(use._groups, command.Group);
            foreach (var rule in command.Requirements)
                if (rule.Kind == "CooldownRequirementModel" && rule.Fields.Choice("Type")?.Number is 2 or 3) Add(use._cooldowns, rule.Fields.Text("GroupName"));
        }
        foreach (var timer in profile.TimerCommands.Where(CommandImport.HasAction)) Add(use._timers, timer.Group);
        return use;

        static void Add(HashSet<string> names, string? name)
        {
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name.Trim());
        }
    }

    public bool IsUsed(SourceCommandGroup group) => _groups.Contains(group.Name.Trim());
    public bool IsUsed(SourceCooldownGroup group) => _cooldowns.Contains(group.Name.Trim());

    /// <summary>It has a time that no timer follows.</summary>
    public bool HasUnusedTime(SourceCommandGroup group) => group.TimerInterval > 0 && !_timers.Contains(group.Name.Trim());
}
