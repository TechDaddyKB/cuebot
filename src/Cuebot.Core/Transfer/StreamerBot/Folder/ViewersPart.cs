using Cuebot.Core.Chat;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// The list of viewers: names, first and last seen, roles. They are put together with the viewers Cuebot knows, so nothing clashes.
/// A role is only what Cuebot remembers from chat anyway: it is renewed with the next message, and no permission is given for it.
/// </summary>
internal sealed class ViewersPart(SbViewers viewers, UserRegistry users) : IStreamerBotPart
{
    public string Id => "viewers";
    public int Order => 20;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var file = viewers.Read(source);
        var notes = new SbNotes();
        var coming = viewers.Choose(file.Listed, notes);
        if (!file.Listed.Any() && file.Unreadable + file.OtherPlatform == 0) return null;
        notes.Say(file.OtherPlatform, "1 viewer is on a platform Cuebot does not have and stays out.", "{0} viewers are on a platform Cuebot does not have and stay out.");
        notes.Say(file.Unreadable, "1 viewer has no usable account and stays out.", "{0} viewers have no usable account and stay out.");
        notes.Say(coming.Count(v => v.Exempt), "1 viewer is marked \"exempt\" in Streamer.bot. Cuebot has no such mark. If it is a bot, add its name under Points.",
            "{0} viewers are marked \"exempt\" in Streamer.bot. Cuebot has no such mark. If they are bots, add their names under Points.");
        return new StreamerBotPartPlan
        {
            Title = "Viewers",
            Text = SbNotes.Text(coming.Count, "1 viewer: name, first and last time seen, role.", "{0} viewers: names, first and last time seen, roles."),
            Notes = notes,
            Write = _ =>
            {
                List<string> toDo = [];
                var now = viewers.Choose(file.Listed, []);
                IReadOnlyDictionary<string, UserRecord?> before = new Dictionary<string, UserRecord?>();
                var undoDates = () => { };
                var undo = SbWriting.Carry(() =>
                {
                    undoDates = viewers.Record(now, toDo);
                    before = users.Import(now.Select(Record));
                    SbWriting.Check(users.TrySave());
                }, () =>
                {
                    users.PutBack(before);
                    undoDates();
                    SbWriting.Check(users.TrySave());
                });
                var lines = new SbNotes();
                lines.Say(before.Values.Count(b => b is null), "1 new viewer came over.", "{0} new viewers came over.");
                lines.Say(before.Values.Count(b => b is not null), "1 viewer Cuebot knew already was put together with Streamer.bot's.", "{0} viewers Cuebot knew already were put together with Streamer.bot's.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo, toDo));
            },
        };
    }

    private UserRecord Record(SbViewer viewer)
    {
        var last = viewer.Active > viewers.Now ? viewers.Now : viewer.Active ?? viewer.First ?? default;
        // YouTube does not say again whether somebody who is away is still a member or moderator (see UserRegistry.Rename).
        var stale = viewer.Platform == ViewerData.YouTube && last < viewers.Now - TimeSpan.FromDays(ViewerData.YouTubeRetentionDays - YouTubeViewerKeeper.LeadDays);
        return new UserRecord
        {
            Platform = SbViewers.Platforms[viewer.Platform], UserId = viewer.Id,
            UserName = viewer.Login.Length > 0 ? viewer.Login : viewer.Display, DisplayName = viewer.Display.Length > 0 ? viewer.Display : viewer.Login,
            FirstSeen = viewer.First < last ? viewer.First.Value : last, LastSeen = last,
            MessageCount = viewer.Wrote ? 1 : 0,   // Streamer.bot has no number, but their next message is not their first
            Roles = stale ? ChatRoles.None : Roles(viewer),
        };
    }

    // The numbers Streamer.bot gives its triggers and code: 1 viewer, 2 VIP, 3 moderator, 4 broadcaster.
    private static ChatRoles Roles(SbViewer viewer) => (viewer.Subscribed ? ChatRoles.Subscriber : ChatRoles.None) | viewer.Role switch
    {
        2 => ChatRoles.Vip,
        3 => ChatRoles.Moderator,
        4 => ChatRoles.Broadcaster,
        _ => ChatRoles.None,
    };
}
