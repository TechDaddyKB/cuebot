using System.Globalization;
using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Users.YouTube;

/// <summary>YouTube as a test sees it: which channels exist, and what goes wrong.</summary>
internal sealed class FakeYouTube(TimeProvider time) : IYouTubeChannelLookup
{
    public const string Owner = "UCownerownerownerowner01";
    public HashSet<string> Gone { get; } = [];
    public Dictionary<string, string> Titles { get; } = [];
    public List<string[]> Calls { get; } = [];
    public int QuotaLeft { get; set; } = int.MaxValue;
    public string AccountId { get; set; } = Owner;
    public bool IsSignedIn { get; set; } = true;

    /// <summary>Runs before each answer (sign out, crash, clock...).</summary>
    public Action<int>? OnCall { get; set; }

    /// <summary>Replaces the right answer.</summary>
    public Func<string[], YouTubeChannelAnswer, YouTubeChannelAnswer>? Answer { get; set; }

    public string? WhyNot() => !IsSignedIn ? "Cuebot is not signed in to YouTube." : QuotaLeft <= 0 ? "YouTube's daily quota is used up." : null;

    public DateTimeOffset QuotaResetsAt => new DateTimeOffset(time.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero).AddDays(1);

    public Task<YouTubeChannelAnswer> AskAsync(IReadOnlyList<string> channelIds, CancellationToken ct)
    {
        var ids = channelIds.ToArray();
        Calls.Add(ids);
        QuotaLeft--;
        OnCall?.Invoke(Calls.Count);
        var right = new YouTubeChannelAnswer(ids.Where(id => !Gone.Contains(id))
            .ToDictionary(id => id, id => new ViewerName(Titles.GetValueOrDefault(id, "name " + id[^6..]), "")), true);
        return Task.FromResult(Answer?.Invoke(ids, right) ?? right);
    }
}

internal sealed class KeeperHarness : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cuebot-keeper-" + Guid.NewGuid().ToString("N"));
    private readonly bool _onDisk;
    private JsonFile<YouTubeViewersFile> _file = null!;
    private JsonFile<AccountLinksData> _linksFile = null!;

    /// <param name="onDisk">False for very many viewers: writing the files hundreds of times is not what those tests are about.</param>
    public KeeperHarness(bool onDisk = true)
    {
        _onDisk = onDisk;
        Directory.CreateDirectory(_dir);
        YouTube = new FakeYouTube(Clock);
        Open();
    }

    public TestClock Clock { get; } = new() { Now = Start };
    public AppLog Log { get; } = new();
    public FakeYouTube YouTube { get; }
    public EventBus Bus { get; private set; } = null!;
    public UserRegistry Users { get; private set; } = null!;
    public UserVariables Variables { get; private set; } = null!;
    public GroupStore Groups { get; private set; } = null!;
    public AccountLinks Links { get; private set; } = null!;
    public PointsService Points { get; private set; } = null!;
    public YouTubeViewerKeeper Keeper { get; private set; } = null!;
    public ViewerData Viewers { get; private set; } = null!;
    public List<IViewerDataStore> More { get; } = [];
    public List<IPersonDataStore> Persons { get; } = [];
    public string PathOf(string file) => Path.Combine(_dir, file);
    public AppPaths Paths => new(_dir);

    /// <summary>A valid channel id for a number.</summary>
    public static string Id(int n) => "UC" + n.ToString("D22", CultureInfo.InvariantCulture);

    private void Open()
    {
        Bus = new EventBus(Log);
        Users = new UserRegistry(_onDisk ? Paths : null, Bus, Log, Clock);
        Variables = new UserVariables(_onDisk ? Paths : null, Log, Clock);
        Groups = new GroupStore(Paths, Log, Bus);
        _linksFile = new JsonFile<AccountLinksData>(PathOf("account-links.json"), Log);
        Links = new AccountLinks(_linksFile, Log, Clock);
        Points = new PointsService(Variables, null, Bus, Log, Users, time: Clock, links: Links);
        _file = new JsonFile<YouTubeViewersFile>(PathOf("youtube-viewers.json"), Log);
        Keeper = new YouTubeViewerKeeper(_onDisk ? _file : null, () => YouTube, Log, Clock);
        Rebuild();
    }

    /// <summary>After adding to <see cref="More"/> or <see cref="Persons"/>.</summary>
    public void Rebuild() =>
        Viewers = new ViewerData([Users, Variables, Groups, Links, Points, Keeper, .. More], Users, Log, Clock, Persons, Links, Keeper);

    /// <summary>Closes Cuebot and starts it again from the files.</summary>
    public void Restart()
    {
        Close();
        Open();
    }

    /// <summary>Reads youtube-viewers.json again, as a start after a crash would.</summary>
    public void RestartFromDisk()
    {
        _file = new JsonFile<YouTubeViewersFile>(PathOf("youtube-viewers.json"), Log);
        Keeper = new YouTubeViewerKeeper(_file, () => YouTube, Log, Clock);
        Rebuild();
    }

    private void Close()
    {
        Viewers.Dispose();
        Points.Dispose();
        Users.Dispose();
        Variables.Dispose();
        Groups.Dispose();
        _file.Dispose();
        _linksFile.Dispose();
    }

    public void See(string id, string name = "Viewer", string platform = "youtube") => Users.Handle(Commands.Chat.Message("hi", name, id, platform));

    public void Give(string id, long points = 100, string platform = "youtube", string name = "Viewer") =>
        Variables.Set(platform, id, name, "points", points, persist: true);

    public long PointsOf(string id, string platform = "youtube") => Convert.ToInt64(Variables.Get(platform, id, "points") ?? 0L, CultureInfo.InvariantCulture);

    public Task<YouTubeKeepStatus> Run() => Keeper.RunAsync(Viewers);

    /// <summary>One run a day, as if Cuebot stayed open.</summary>
    public async Task Days(int days)
    {
        for (var i = 0; i < days; i++)
        {
            Clock.Now += TimeSpan.FromDays(1);
            await Run();
        }
    }

    public string[] Warnings => Log.Recent().Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToArray();

    public void Dispose()
    {
        Close();
        SecretStore.ResetCache(_dir);
        Directory.Delete(_dir, recursive: true);
    }
}
