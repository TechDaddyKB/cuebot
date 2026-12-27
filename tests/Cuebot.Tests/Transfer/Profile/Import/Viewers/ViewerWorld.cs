using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Users.YouTube;
using Cuebot.Core.Variables;
using Cuebot.Tests.Users.YouTube;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Made-up viewers of the other bot, and what Cuebot has about them.</summary>
internal sealed class ViewerWorld : IAsyncDisposable
{
    public const string Marker = "secret-note-text", MarkerName = "private-viewer-name";

    public ViewerWorld()
    {
        YouTube = new FakeYouTube(TimeProvider.System);
        World = new ImportWorld(s => s.AddSingleton<IYouTubeChannelLookup>(YouTube));
        World.Source.Viewers.Clear();
    }

    public FakeYouTube YouTube { get; }
    public ImportWorld World { get; }
    public ImportHost Host => World.Host;
    public SourceFixture Source => World.Source;
    public ImportedViewers Viewers => Host.Get<ImportedViewers>();
    public WatchTimeService Watch => Host.Get<WatchTimeService>();
    public UserVariables Variables => Host.Get<UserVariables>();
    public AccountLinks Links => Host.Get<AccountLinks>();
    public ViewerNotes Notes => Host.Get<ViewerNotes>();
    public PointsCurrency Coins => Host.Points.Currencies.Single(c => c.Imported?.Code == "coins");

    public static string Channel(int n) => KeeperHarness.Id(n);
    public static string Ago(int days) => DateTimeOffset.UtcNow.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    /// <param name="accounts">"Twitch:12", "YouTube:UC…", "Trovo:5", or "Twitch:" for a name without an id.</param>
    public string Add(string accounts, long coins = 0, long minutes = 0, string? note = null, string? title = null, bool excluded = false, int active = 1, string? id = null, string name = "viewer")
    {
        var platforms = new JsonObject();
        foreach (var account in accounts.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var (platform, key) = (account[..account.IndexOf(':')], account[(account.IndexOf(':') + 1)..]);
            platforms[platform] = new JsonObject { ["Platform"] = platform switch { "Twitch" => 2, "YouTube" => 3, "Trovo" => 5, _ => 7 }, ["ID"] = key, ["Username"] = name, ["DisplayName"] = name };
        }
        return Source.AddViewer("", name, coins, new()
        {
            ["PlatformData"] = platforms, ["OnlineViewingMinutes"] = minutes, ["Notes"] = note, ["CustomTitle"] = title, ["IsSpecialtyExcluded"] = excluded, ["LastActivity"] = Ago(active),
        }, id);
    }

    /// <summary>Another number in the source, as after some more streams with the other bot.</summary>
    public void Change(string id, long coins, long? minutes = null)
    {
        var at = Source.Viewers.FindIndex(v => v.Id == id);
        var json = JsonNode.Parse((string)Source.Viewers[at].Data!)!.AsObject();
        json["CurrencyAmounts"] = new JsonObject { [SourceFixture.Coins] = coins };
        if (minutes is { } m) json["OnlineViewingMinutes"] = m;
        Source.Viewers[at] = Source.Viewers[at] with { Data = json.ToJsonString() };
    }

    public async Task<ProfileImportPlan> PlanAsync(ProfileImportOptions? options = null) => Host.Import.Planner.Plan(await World.ReadAsync(), options: options);
    public Task<ProfileImportResult> ImportAsync(ProfileImportOptions? options = null) => World.ImportAsync(options);

    /// <summary>Points of one account alone, without the linked ones.</summary>
    public long Own(string platform, string id) => PointsService.ToLong(Variables.Get(platform, id, Coins.VariableName));
    public long Wallet(string platform, string id) => Host.Points.Get(platform, id, Coins.Name);
    public long Minutes(string platform, string id) => Watch.SavedFor(platform, id)?.Minutes ?? 0;
    public void Earn(string platform, string id, long amount) => Host.Points.Add(platform, id, "viewer", amount, currency: Coins.Name);

    /// <summary>Everything about viewers, to compare.</summary>
    public string State(ImportHost? host = null)
    {
        host ??= Host;
        var variables = host.Get<UserVariables>();
        return string.Join('\n', new object[]
        {
            host.Points.Currencies.SelectMany(c => variables.ExactValues(c.VariableName).OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{c.VariableName} {v.Key} {v.Value}")),
            host.Get<WatchTimeService>().ExactMinutes().OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Value.ToString()),
            host.Get<AccountLinks>().Groups.Select(g => string.Join('+', g.Accounts.Select(a => a.Platform + a.UserId))),
            host.Get<GroupStore>().All().Select(g => g.Name + ":" + string.Join('+', g.Users.Select(u => u.Platform + u.UserId))),
            host.Get<ViewerNotes>().All().OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => $"{n.Key} {n.Value.Title} {n.Value.Note}"),
            host.Get<WatchTimeService>().Settings.IgnoredGroups,
        }.Select(o => string.Join('\n', (IEnumerable<string>)o)));
    }

    public string[] Files => [.. Directory.GetFiles(Host.Folder).Select(Path.GetFileName).Where(f => f!.StartsWith("import-viewers", StringComparison.Ordinal)).Order(StringComparer.Ordinal)!];
    public ValueTask DisposeAsync() => World.DisposeAsync();
}
