using System.Text.Json.Nodes;
using Cuebot.Server.Api;

namespace Cuebot.Server.Tests;

/// <summary>
/// The events that keep the companion apps' lists current while they are open: actions.changed, profiles.changed,
/// approvals.changed and chat.capabilitiesChanged, each with the revision its GET also returns.
/// </summary>
public sealed class CompanionChangeEventsTests : IAsyncLifetime
{
    private ApiHost _host = null!;
    private TestBot Bot => _host.Bot;

    public async Task InitializeAsync() => _host = await ApiHost.StartAsync();
    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Renaming_or_deleting_an_action_sends_actions_changed()
    {
        var (_, created) = await _host.PostAsync("/api/v1/actions", new JsonObject { ["name"] = "Hype" });
        var id = created!["action"]!["id"]!.GetValue<string>();

        var renamed = await NextEventAsync("actions.changed", () =>
            _host.SendAsync(HttpMethod.Patch, $"/api/v1/actions/{id}", new JsonObject { ["name"] = "Big hype" }));
        Assert.Equal(await RevisionAsync("/api/v1/actions"), renamed);

        var deleted = await NextEventAsync("actions.changed", () => _host.SendAsync(HttpMethod.Delete, $"/api/v1/actions/{id}"));
        Assert.True(deleted > renamed, $"revision {deleted} should be past {renamed}");
        Assert.Equal(await RevisionAsync("/api/v1/actions"), deleted);
    }

    [Fact]
    public async Task Only_changes_to_the_action_list_count()
    {
        var (_, created) = await _host.PostAsync("/api/v1/actions", new JsonObject { ["name"] = "Hype" });
        var id = created!["action"]!["id"]!.GetValue<string>();
        var changes = new ActionListChanges(Bot.Services);

        await _host.SendAsync(HttpMethod.Patch, $"/api/v1/actions/{id}", new JsonObject { ["queue"] = "Alerts" });   // not shown in the app's list
        Assert.Equal(0, changes.Revision);

        await _host.SendAsync(HttpMethod.Patch, $"/api/v1/actions/{id}", new JsonObject { ["group"] = "Stream" });
        await _host.SendAsync(HttpMethod.Patch, $"/api/v1/actions/{id}", new JsonObject { ["enabled"] = false });
        await _host.PostAsync("/api/v1/actions", new JsonObject { ["name"] = "Raid" });
        Assert.Equal(3, changes.Revision);
    }

    [Fact]
    public async Task Adding_or_renaming_a_profile_sends_profiles_changed()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-api-profiles-").FullName;
        try
        {
            var catalog = Cuebot.Core.Profiles.ProfileCatalog.Open(dir);
            Bot.Profiles.Attach(catalog, catalog.Find("main")!, null, _ => { });
            var changes = new ProfileListChanges(Bot.Services);

            var added = await NextEventAsync("profiles.changed", () => Task.FromResult(catalog.Create("Night Owl")));
            var list = (await _host.GetAsync("/api/v1/profiles")).Body!;
            Assert.Equal(added, list["revision"]!.GetValue<long>());
            Assert.Contains(list["profiles"]!.AsArray(), p => p!["name"]!.GetValue<string>() == "Night Owl");

            var renamed = await NextEventAsync("profiles.changed", () =>
            {
                catalog.Rename("night-owl", "Early Bird");
                return Task.CompletedTask;
            });
            Assert.True(renamed > added, $"revision {renamed} should be past {added}");

            catalog.SetActive("main");   // opens on the next start: the list looks the same
            Assert.Equal(2, changes.Revision);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task A_change_waiting_or_decided_sends_approvals_changed()
    {
        Guid id = default;
        var waiting = await NextEventAsync("approvals.changed", () => Task.FromResult(id = Bot.Approvals.Add()));
        var queue = (await _host.GetAsync("/api/v1/portal/changes")).Body!;
        Assert.Equal(waiting, queue["revision"]!.GetValue<long>());
        Assert.Single(queue["changes"]!.AsArray());

        var decided = await NextEventAsync("approvals.changed", () => _host.PostAsync($"/api/v1/portal/changes/{id}/approve"));
        Assert.True(decided > waiting, $"revision {decided} should be past {waiting}");
        Assert.Equal(decided, (await _host.GetAsync("/api/v1/portal/changes")).Body!["revision"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_bot_account_signing_in_sends_chat_capabilities_changed()
    {
        var before = (await _host.GetAsync("/api/v1/chat/capabilities")).Body!["revision"]!.GetValue<long>();

        Bot.Twitch.RaiseStatusChanged();   // nothing the Chat tab shows changed
        Assert.Equal(before, (await _host.GetAsync("/api/v1/chat/capabilities")).Body!["revision"]!.GetValue<long>());

        var after = await NextEventAsync("chat.capabilitiesChanged", () =>
        {
            Bot.Sender.CanSendAsBot = true;
            Bot.Twitch.RaiseStatusChanged();
            return Task.CompletedTask;
        });
        Assert.True(after > before, $"revision {after} should be past {before}");
        var capabilities = (await _host.GetAsync("/api/v1/chat/capabilities")).Body!;
        Assert.Equal(after, capabilities["revision"]!.GetValue<long>());
        Assert.True(capabilities["platforms"]!.AsArray().Single(p => p!["platform"]!.GetValue<string>() == "Twitch")!["canSendAsBot"]!.GetValue<bool>());
        Assert.Equal(after, (await _host.GetAsync("/api/v1/chat")).Body!["capabilitiesRevision"]!.GetValue<long>());
    }

    /// <summary>Opens the event stream for <paramref name="type"/>, runs <paramref name="change"/> and returns the revision the event carries.</summary>
    private async Task<long> NextEventAsync<T>(string type, Func<Task<T>> change)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/events?types={type}");
        using var response = await _host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        Assert.Equal(": connected", await reader.ReadLineAsync());

        await change();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string? line;
        do line = await reader.ReadLineAsync(timeout.Token); while (line is not null && !line.StartsWith("data: ", StringComparison.Ordinal));
        var data = JsonNode.Parse(line![6..])!;
        Assert.Equal(type, data["type"]!.GetValue<string>());
        return data["args"]!["revision"]!.GetValue<long>();
    }

    private Task<long> NextEventAsync(string type, Func<Task> change) => NextEventAsync(type, async () =>
    {
        await change();
        return true;
    });

    private async Task<long> RevisionAsync(string path) => (await _host.GetAsync(path)).Body!["revision"]!.GetValue<long>();
}
