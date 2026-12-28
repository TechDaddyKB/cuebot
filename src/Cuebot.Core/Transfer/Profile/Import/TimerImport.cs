using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Timers: the ones without a time of their own take turns in one shared timer group, and every command group with a time
/// becomes a timer group. Their actions come with the commands.
/// </summary>
internal sealed class TimerImport : IProfileImportPart
{
    private const string Role = "timerGroup";
    private const int DefaultMinutes = 10, DefaultMessages = 10;

    public int Order => 30;

    public void Plan(ProfileImportBuilder builder)
    {
        var settings = builder.Source.Settings;
        var groups = new Dictionary<string, SourceCommandGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in builder.Source.CommandGroups) groups.TryAdd(group.Name.Trim(), group);

        var timers = builder.Source.TimerCommands.Where(CommandImport.HasAction).DistinctBy(c => c.Id).ToList();
        var shared = new List<SourceCommand>();
        var own = new Dictionary<SourceCommandGroup, List<SourceCommand>>();
        foreach (var timer in timers)
        {
            if (string.IsNullOrWhiteSpace(timer.Group)) shared.Add(timer);
            else if (!groups.TryGetValue(timer.Group.Trim(), out var group))
            {
                builder.Item(timer.Id).KeepOff("Its timer group is no longer in this backup, so it is not in a timer group in Cuebot either.");
            }
            else if (group.TimerInterval <= 0) shared.Add(timer);
            else if (own.TryGetValue(group, out var list)) list.Add(timer);
            else own[group] = [timer];
        }

        if (shared.Count > 0)
        {
            var item = builder.Item(new SourceId(SourceSection.Settings, "timers"), "Timers that take turns", MoveGroup.Timers, "Timer group");
            Add(item, "Timers", settings.Integer("TimerCommandsInterval", DefaultMinutes), settings.Integer("TimerCommandsMinimumMessages", DefaultMessages), shared);
        }
        var used = GroupUse.Of(builder.Source);
        foreach (var group in builder.Source.CommandGroups)
            if (own.TryGetValue(group, out var members)) Add(builder.Item(group.Id), group.Name, group.TimerInterval, 0, members);
            else if (!used.IsUsed(group)) builder.Item(group.Id).Skip(GroupUse.EmptyGroup);
            else builder.Item(group.Id).ComesInside(used.HasUnusedTime(group) ? $"{GroupUse.GroupComes} {GroupUse.UnusedTime}" : GroupUse.GroupComes);
        foreach (var cooldown in builder.Source.CooldownGroups)
            if (used.IsUsed(cooldown)) builder.Item(cooldown.Id).ComesInside(GroupUse.CooldownComes);
            else builder.Item(cooldown.Id).Skip(GroupUse.EmptyCooldown);

        void Add(ProfileImportDraft item, string name, long minutes, long messages, List<SourceCommand> members)
        {
            var id = builder.IdOf(item.Source, Role);
            if (minutes < 1)
            {
                item.Note("Its time was 0 minutes. Cuebot uses 1 minute.");
                minutes = 1;
            }
            if (settings.Flag("DisableAllTimers")) item.Note("All timers were switched off in the other bot.");
            var group = new TimerGroupDefinition
            {
                Id = id, Name = builder.NameFor(TimerGroupStore.Id, id, name), Enabled = false,
                IntervalSeconds = (int)Math.Min(minutes, int.MaxValue / 60) * 60,
                MinChatLines = (int)Math.Clamp(messages, 0, int.MaxValue),
                Shuffle = settings.Flag("RandomizeTimers"), OnlyWhileLive = settings.Flag("RunTimersOnlyWhenLive", missing: true),
                Members = [.. members.Select(Member)],
            };
            item.Put(TimerGroupStore.Id, Role, group, wasOn: !settings.Flag("DisableAllTimers"));
        }

        TimerGroupMember Member(SourceCommand timer)
        {
            var member = new TimerGroupMember
            {
                Id = builder.IdOf(timer.Id, "member"), Enabled = timer.Enabled, ActionId = builder.IdOf(timer.Id, CommandImport.ActionRole),
            };
            using var reads = builder.Reads.Follow();
            if (timer.Platform is { } platform && platform.Number is not (0 or ViewerAccounts.EveryPlatform))
            {
                if (ViewerAccounts.Platforms.TryGetValue(platform.Number, out var name)) member.Platforms = [name];
                else
                {
                    member.Enabled = false;
                    builder.Item(timer.Id).KeepOff("It writes to a platform Cuebot does not have.");
                }
            }
            return member;
        }
    }
}
