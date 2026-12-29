using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>One account in a Streamer.bot folder, with everything there that says when it was last active.</summary>
internal sealed class SbViewer(string platform, string id)
{
    /// <summary>"twitch", "youtube" or "kick".</summary>
    public string Platform { get; } = platform;
    public string Id { get; } = id;
    public string Login { get; set; } = "";
    public string Display { get; set; } = "";

    /// <summary>It is in the list of viewers. Others are only known from a variable, a command or a quote.</summary>
    public bool Listed { get; set; }

    public DateTimeOffset? First { get; set; }

    /// <summary>The first message ever, when Streamer.bot has its date.</summary>
    public bool Wrote { get; set; }

    public DateTimeOffset? Active { get; set; }

    /// <summary>When something about them was last saved; only used when nothing says when they were active.</summary>
    public DateTimeOffset? Written { get; set; }

    public int Role { get; set; }
    public bool Subscribed { get; set; }
    public bool Exempt { get; set; }

    /// <summary>They have a variable that is not empty or 0, a group or a quote. Cuebot does not keep a YouTube viewer long for less.</summary>
    public bool HasThings { get; set; }

    public string Name => Login.Length > 0 && !Display.Equals(Login, StringComparison.OrdinalIgnoreCase) ? Login : Display.Length > 0 ? Display : Login;
}

internal sealed record SbGroup(string Name, IReadOnlyList<SbViewer> Members);

/// <summary>What the folder says about viewers, read once.</summary>
internal sealed class SbViewerFile
{
    private static readonly string[] MemberLists = ["users", "members", "userIds"];
    private readonly Dictionary<string, SbViewer> _all = new(StringComparer.Ordinal);

    public IEnumerable<SbViewer> Listed => _all.Values.Where(v => v.Listed);
    public List<SbGroup> Groups { get; } = [];

    /// <summary>Viewers without a usable account.</summary>
    public int Unreadable { get; private set; }

    /// <summary>Viewers on a platform Cuebot does not have.</summary>
    public int OtherPlatform { get; private set; }

    public int UnreadableGroups { get; private set; }
    public int MembersOut { get; private set; }
    public int BotGroups { get; private set; }

    public SbViewerFile(StreamerBotSource source)
    {
        var file = source.Json(StreamerBotSource.Users);
        foreach (var node in SbJson.Arr(file, "users") ?? [])
        {
            var user = node as JsonObject;
            if (Account(Platform(user), SbJson.Str(user, "id", "userId"), out var other) is not { } viewer)
            {
                if (other) OtherPlatform++;
                else Unreadable++;
                continue;
            }
            Add(viewer, user!);
        }
        foreach (var row in source.Table(StreamerBotSource.CommandsDb, "commandUsage"))
            if (Of(row.Text("platform"), row.Text("userId")) is { } viewer) viewer.Active = Newest(viewer.Active, SbTime.Of(row.Time("usedAt")));
        foreach (var row in source.Table(StreamerBotSource.GlobalsDb, "user_globals"))
        {
            if (row["value"] is not { } value || Of(row.Text("platform"), row.Text("userId")) is not { } viewer) continue;
            viewer.HasThings |= value is not (false or "" or 0L or 0d or 0m);
            viewer.Written = Newest(viewer.Written, SbTime.Of(row.Time("lastWrite")));
        }
        foreach (var quote in SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Quotes), "quotes")))
        {
            if (Of(Platform(quote), SbJson.Str(quote, "userId")) is not { } viewer) continue;
            viewer.HasThings = true;
            viewer.Written = Newest(viewer.Written, SbTime.Of(SbJson.Str(quote, SbTime.QuoteNames)));
        }
        ReadGroups(file);
    }

    /// <summary>The viewer with this account; null when it is not one Cuebot can have.</summary>
    public SbViewer? Of(string? platform, string? id) => Account(platform, id, out _);

    private static string? Platform(JsonObject? node) => SbJson.Str(node, "type", "platform", "userType");

    private SbViewer? Account(string? platform, string? id, out bool otherPlatform)
    {
        platform = platform?.Trim().ToLowerInvariant() ?? "";
        id = id?.Trim() ?? "";
        otherPlatform = platform.Length > 0 && !SbViewers.Platforms.ContainsKey(platform);
        if (otherPlatform || !ViewerPeople.IsId(platform, id)) return null;
        var key = ViewerMove.Key(platform, id);
        return _all.TryGetValue(key, out var viewer) ? viewer : _all[key] = new SbViewer(platform, id);
    }

    private static void Add(SbViewer viewer, JsonObject user)
    {
        var active = SbTime.Of(SbJson.Str(user, "lastActive")) ?? SbTime.Of(SbJson.Str(user, "previousActive"));
        // The same account twice: the newest one says who they are.
        if (!viewer.Listed || active >= viewer.Active)
        {
            viewer.Login = SbJson.Str(user, "name", "login", "userName")?.Trim() ?? "";
            viewer.Display = SbJson.Str(user, "display", "displayName")?.Trim() ?? "";
            viewer.Role = SbJson.Int(user, "role") ?? 0;
            viewer.Subscribed = SbJson.Bool(user, "subscribed") == true;
        }
        viewer.Listed = true;
        viewer.Exempt |= SbJson.Bool(user, "exempt") == true;
        viewer.Active = Newest(viewer.Active, active);
        var first = SbTime.Of(SbJson.Str(user, "firstMessage"));
        viewer.Wrote |= first is not null;
        foreach (var time in new[] { first, active })
            if (time is not null && !(viewer.First <= time)) viewer.First = time;
    }

    // The layout of a group is not documented, so the likely names are read.
    private void ReadGroups(JsonObject? file)
    {
        ILookup<string, SbViewer>? byId = null;
        foreach (var node in SbJson.Arr(file, "groups") ?? [])
        {
            var group = node as JsonObject;
            if ((SbJson.AsString(node) ?? SbJson.Str(group, "name", "group", "groupName"))?.Trim() is not { Length: > 0 } name)
            {
                UnreadableGroups++;
                continue;
            }
            if (SbJson.Bool(group, "bots", "isBots", "bot") == true) BotGroups++;
            var members = new Dictionary<string, SbViewer>(StringComparer.Ordinal);
            foreach (var entry in SbJson.Arr(group, MemberLists) ?? [])
            {
                var member = entry as JsonObject;
                var id = SbJson.AsString(entry) ?? SbJson.Str(member, "id", "userId");
                var viewer = Of(Platform(member), id);
                if (viewer is null && Platform(member) is null && id is not null)
                {
                    // Only an id: the list of viewers says on which platform, unless two platforms use it.
                    byId ??= Listed.ToLookup(v => v.Id, StringComparer.Ordinal);
                    var found = byId[id.Trim()].Take(2).ToArray();
                    viewer = found.Length == 1 ? found[0] : null;
                }
                if (viewer is null)
                {
                    MembersOut++;
                    continue;
                }
                if (viewer.Name.Length == 0)
                {
                    viewer.Login = SbJson.Str(member, "login", "name", "userName", "user")?.Trim() ?? "";
                    viewer.Display = SbJson.Str(member, "display", "displayName", "userName")?.Trim() ?? "";
                }
                viewer.HasThings = true;
                members[ViewerMove.Key(viewer.Platform, viewer.Id)] = viewer;
            }
            Groups.Add(new(name, [.. members.Values]));
        }
    }

    internal static DateTimeOffset? Newest(DateTimeOffset? a, DateTimeOffset? b) => a is null || b > a ? b : a;
}

internal static class SbTime
{
    public static readonly string[] QuoteNames = ["timestamp", "createdAt", "date"];

    /// <summary>Null for no date. .NET writes "no date" as the year 1, and no viewer was active before Twitch or YouTube existed.</summary>
    public static DateTimeOffset? Of(DateTimeOffset? time) => time is { Year: >= 2005 } ? time : null;

    public static DateTimeOffset? Of(string? text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? Of(time) : null;
}

internal enum SbFate { Comes, TooOld, OnlyAName, Erased }

/// <summary>
/// Decides which viewers of a Streamer.bot folder may come over. One rule for their names, variables, groups, quotes and counters:
/// YouTube viewers who stayed away longer than Cuebot keeps them do not, and neither does anybody the streamer had erased.
/// </summary>
internal sealed class SbViewers(UserRegistry users, YouTubeViewerKeeper keeper, TimeProvider? clock = null)
{
    /// <summary>The platforms Cuebot can match, with the name it gives them.</summary>
    public static readonly IReadOnlyDictionary<string, string> Platforms =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["twitch"] = "Twitch", ["youtube"] = "YouTube", ["kick"] = "Kick" };

    private static readonly TimeSpan Retention = TimeSpan.FromDays(ViewerData.YouTubeRetentionDays);
    private readonly ConditionalWeakTable<StreamerBotSource, SbViewerFile> _files = [];

    public Func<string, string, bool> WasErased { get; init; } = (_, _) => false;

    public DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    public SbViewerFile Read(StreamerBotSource source) => _files.GetValue(source, s => new SbViewerFile(s));

    /// <summary>When they were last active, as far as Streamer.bot or Cuebot know. Never in the future.</summary>
    public DateTimeOffset? LastActive(SbViewer viewer)
    {
        var active = SbViewerFile.Newest(viewer.Active, SbTime.Of(users.LastSeen(UserRecord.KeyOf(viewer.Platform, viewer.Id, "")))) ?? viewer.Written;
        return active > Now ? Now : active;
    }

    public SbFate FateOf(SbViewer viewer)
    {
        try
        {
            if (WasErased(viewer.Platform, viewer.Id)) return SbFate.Erased;
        }
        catch (IOException ex)
        {
            throw new StreamerBotFolderException(ex.Message, ex);   // the list of erased viewers cannot be read
        }
        if (viewer.Platform != ViewerData.YouTube || LastActive(viewer) is not { } active) return SbFate.Comes;
        if ((keeper.KeepInactive ? active.AddMonths(keeper.Months) : active + Retention) <= Now) return SbFate.TooOld;
        // The keeper would erase them within the hour.
        return !viewer.HasThings && active + Retention <= Now ? SbFate.OnlyAName : SbFate.Comes;
    }

    /// <summary>Which of these come over, with a sentence about the others. <paramref name="with"/>: ", with their variables".</summary>
    public HashSet<SbViewer> Choose(IEnumerable<SbViewer> viewers, SbNotes notes, string with = "")
    {
        var fates = viewers.Distinct().ToLookup(FateOf);
        var time = !keeper.KeepInactive ? "30 days" : keeper.Months == 1 ? "a month" : FormattableString.Invariant($"{keeper.Months} months");
        notes.Say(fates[SbFate.TooOld].Count(), $"1 YouTube viewer was not active for {time} and stays out{with}. YouTube's rules do not let Cuebot keep them longer.",
            $"{{0}} YouTube viewers were not active for {time} and stay out{with}. YouTube's rules do not let Cuebot keep them longer.");
        notes.Say(fates[SbFate.OnlyAName].Count(), $"1 YouTube viewer was away for 30 days and stays out{with}. They have no values, groups or quotes, and Cuebot forgets such viewers.",
            $"{{0}} YouTube viewers were away for 30 days and stay out{with}. They have no values, groups or quotes, and Cuebot forgets such viewers.");
        notes.Say(fates[SbFate.Erased].Count(), $"1 viewer was erased in Cuebot and stays out{with}.", $"{{0}} viewers were erased in Cuebot and stay out{with}.");
        return [.. fates[SbFate.Comes]];
    }

    /// <summary>
    /// Notes when the YouTube viewers among them were last active, so their time counts from there and not from today. Returns the way back.
    /// </summary>
    public Action Record(IEnumerable<SbViewer> viewers, List<string> toDo)
    {
        var youTube = viewers.Where(v => v.Platform == ViewerData.YouTube).Select(v => (v.Id, LastActive: LastActive(v))).ToList();
        if (youTube.Count == 0) return () => { };
        if (youTube.Any(v => v.LastActive + Retention - TimeSpan.FromDays(YouTubeViewerKeeper.LeadDays) <= Now) && keeper.KeepInactive)
            toDo.Add($"Sign in to YouTube in Cuebot within {YouTubeViewerKeeper.GraceDays} days. YouTube's rules say that Cuebot has to check older YouTube viewers there, or erase them with everything they have.");
        var before = keeper.RecordUnchecked(youTube);
        void Undo()
        {
            keeper.PutBack(before);
            SbWriting.Check(keeper.TrySave());
        }
        SbWriting.Carry(() => SbWriting.Check(keeper.TrySave()), Undo);
        return Undo;
    }
}
