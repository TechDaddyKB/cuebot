using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Groups of viewers with their members. Imported commands and conditions find them by name.</summary>
internal sealed class GroupsPart(SbViewers viewers, GroupStore groups) : IStreamerBotPart
{
    public string Id => "groups";
    public int Order => 24;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var file = viewers.Read(source);
        if (file.Groups.Count + file.UnreadableGroups == 0) return null;
        var notes = new SbNotes();
        var coming = Coming(file, notes);
        notes.Say(file.UnreadableGroups, "1 group has no name and stays out.", "{0} groups have no name and stay out.");
        notes.Say(file.MembersOut, "1 group member stays out: they have no account that Cuebot can find.", "{0} group members stay out: they have no account that Cuebot can find.");
        notes.Say(file.BotGroups, "1 group is marked as a group of bots. Cuebot has no such mark: the group comes over like any other.",
            "{0} groups are marked as groups of bots. Cuebot has no such mark: the groups come over like any other.");
        return new StreamerBotPartPlan
        {
            Title = "Groups",
            Text = SbNotes.Text(coming.Count, "1 group with ", "{0} groups with ") + SbNotes.Text(coming.Values.Sum(g => g.Count), "1 member.", "{0} members."),
            Clashes = Changes(coming, replace: true).Clashes,
            Notes = notes,
            Write = write =>
            {
                var now = Coming(file, []);
                List<string> toDo = [];
                var (changes, clashes) = Changes(now, write.Replace);
                var there = groups.All().ToLookup(g => g.Name, StringComparer.OrdinalIgnoreCase);
                var undoDates = () => { };
                var undo = SbWriting.Carry(() =>
                {
                    undoDates = viewers.Record(changes.SelectMany(c => now[c.Name]).Distinct(), toDo);
                    foreach (var group in changes) groups.Replace(group.Name, group);
                    SbWriting.Check(groups.TrySave());
                }, () =>
                {
                    foreach (var group in changes) groups.Replace(group.Name, there[group.Name].FirstOrDefault());
                    undoDates();
                    SbWriting.Check(groups.TrySave());
                });
                var lines = new SbNotes();
                lines.Say(changes.Count, "1 group was saved.", "{0} groups were saved.");
                if (!write.Replace) lines.Say(clashes, "1 group kept the members it had in Cuebot.", "{0} groups kept the members they had in Cuebot.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo, toDo));
            },
        };
    }

    /// <summary>By name, with the members that may come. Two groups whose names only differ in capitals are one in Cuebot.</summary>
    private Dictionary<string, HashSet<SbViewer>> Coming(SbViewerFile file, SbNotes notes)
    {
        var chosen = viewers.Choose(file.Groups.SelectMany(g => g.Members), notes, " of their groups");
        var coming = new Dictionary<string, HashSet<SbViewer>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in file.Groups)
        {
            if (!coming.TryGetValue(group.Name, out var members)) coming[group.Name] = members = [];
            members.UnionWith(group.Members.Where(chosen.Contains));
        }
        return coming;
    }

    private (List<GroupDefinition> Changes, int Clashes) Changes(Dictionary<string, HashSet<SbViewer>> coming, bool replace)
    {
        var there = groups.All().ToLookup(g => g.Name, StringComparer.OrdinalIgnoreCase);
        var changes = new List<GroupDefinition>();
        var clashes = 0;
        foreach (var (name, members) in coming)
        {
            var now = there[name].FirstOrDefault();
            // A group nobody is in says nothing yet.
            var differs = now is { Users.Count: > 0 } && !Same(now, members);
            if (differs) clashes++;
            if (now is null || (differs ? replace : now.Users.Count == 0 && members.Count > 0))
                changes.Add(new GroupDefinition
                {
                    Name = now?.Name ?? name,
                    Users = [.. members.Select(m => new GroupMember { Platform = SbViewers.Platforms[m.Platform], UserId = m.Id, UserName = m.Name })],
                });
        }
        return (changes, clashes);
    }

    private static bool Same(GroupDefinition group, HashSet<SbViewer> members) =>
        group.Users.Select(u => u.UserId.Length > 0 ? ViewerMove.Key(u.Platform, u.UserId) : "").ToHashSet(StringComparer.Ordinal)
            .SetEquals(members.Select(m => ViewerMove.Key(m.Platform, m.Id)));
}
