using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class ProfilePrivacyTests
{
    [Fact]
    public async Task Connections_keep_only_clean_account_ids_for_matching()
    {
        using var f = new SourceFixture();
        const string key = "private_orchard_sample";
        f.Json["StreamingPlatformAuthentications"] = new JsonObject
        {
            ["Twitch"] = new JsonObject
            {
                ["UserID"] = "00110011", ["BotID"] = "00220022", ["ChannelID"] = "00330033",
                ["UserOAuthToken"] = new JsonObject { ["access_token"] = key },
            },
            ["YouTube"] = new JsonObject { ["UserID"] = key, ["ChannelID"] = "UC0000000000000000000011" },
        };
        using var p = await f.ReadAsync();
        var twitch = p.Connections.Single(c => c.Platform.Name == "Twitch");
        var video = p.Connections.Single(c => c.Platform.Name == "YouTube");
        Assert.Equal(("00110011", "00220022", "00330033"), (twitch.UserId, twitch.BotId, twitch.ChannelId));
        Assert.Null(video.UserId);
        Assert.Equal("UC0000000000000000000011", video.ChannelId);
        Assert.Equal("Twitch", twitch.ToString());
        ProfileIntegrationTests.CheckPrivacy(f, p, new() { ["access"] = key }, ["00110011", "00220022", "00330033", "UC0000000000000000000011"]);
    }

    [Fact]
    public async Task Keys_are_removed_even_before_the_row_that_identifies_them()
    {
        using var f = new SourceFixture();
        const string known = "OrchardSampleKey", other = "MangoFieldSample", damaged = "DamagedRowSample", shortKey = "q3!";
        const string header = "a8f3Kd92Lm4xQ7pzT1", address = "private-server.invalid", name = "private_viewer";
        f.Json["OBSStudioServerPassword"] = shortKey;
        f.Json["SAMMIAPIPassword"] = known;
        f.Json["OBSStudioServerIP"] = address;
        f.Json[known] = "unknown value";
        f.Json["Counters"] = new JsonObject { [name] = new JsonObject { ["Name"] = known } };
        f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = $"send {other} and {damaged}" }, [
            Step("CommandActionModel", 20, new() { ["Arguments"] = $"--password={shortKey} {address}", ["PreMadeType"] = "Test." + known }),
            Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(Step("ScriptActionModel", 38,
                new() { ["Script"] = $"var password = '{shortKey}';" })) }),
            Step("WebRequestActionModel", 11, new() {
                ["Url"] = "https://login:private@domain.invalid/path?sig=abc&code=xyz",
                ["CustomHeaders"] = new JsonObject { [header] = "test", ["X-" + known] = "test", ["Authorization"] = "Bearer " + other },
                ["JSONToSpecialIdentifiers"] = new JsonObject { [known] = "safe" },
            }),
        ]);
        f.AddCommand("ChatCommandModel", 1, new() { ["Future"] = new JsonObject { ["apiKey"] = other } });
        f.Commands.Add((Guid.NewGuid().ToString(), 1, "{\"password\":\"" + damaged + "\","));
        f.AddViewer("42", shortKey, fields: new() { [name] = known, ["Notes"] = "private_note " + known });
        using var p = await f.ReadAsync();
        ProfileIntegrationTests.CheckPrivacy(f, p, new()
        {
            ["known"] = known, ["second command"] = other, ["broken row"] = damaged, ["short"] = shortKey,
            ["header"] = header, ["address"] = address, ["URL"] = "login:private", ["signature"] = "sig=abc", ["code"] = "code=xyz",
        }, [name, "private_note"]);
        Assert.Equal(1, p.Report[SourceSection.Commands].Skipped);
        Assert.Contains("short passwords", p.Report.PrivacyNotice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escaped_webhook_labels_override_a_mismatched_row_type()
    {
        using var f = new SourceFixture();
        const string hook = "87654321-4321-4ffe-9abc-222233334444";
        var parent = f.AddCommand("ChatCommandModel", 1, steps: [Step("CommandActionModel", 20, new() { ["CommandID"] = hook })]);
        f.AddCommand("WebhookCommandModel", 10, id: hook);
        f.Commands[1] = (hook, 1, ((string)f.Commands[1].Data!).Replace("Webhook", @"Web\u0068ook", StringComparison.Ordinal));
        f.AddViewer("42", "person", fields: new() { ["EntranceCommandID"] = hook });
        using var p = await f.ReadAsync();
        Assert.Equal(Guid.Parse(parent), p.Commands[0].OwnId);
        var id = p.Commands[1].OwnId;
        Assert.NotEqual(Guid.Parse(hook), id);
        Assert.Equal(id, p.Commands[0].Steps[0].Fields.Id("CommandID"));
        Assert.Equal(id, p.Viewers.Single().EntranceCommandId);
    }

    [Fact]
    public async Task Header_placeholders_are_not_logins_and_passwords_starting_with_a_dollar_are()
    {
        using var f = new SourceFixture();
        f.Json["SAMMIAPIPassword"] = "$actualKey";
        f.AddCommand("ChatCommandModel", 1, steps: [
            Step("WebRequestActionModel", 11, new() { ["CustomHeaders"] = new JsonObject
                { ["Authorization"] = "Bearer $session", ["X-Token"] = "$secret" } }),
            Step("ChatActionModel", 1, new() { ["ChatText"] = "Welcome $session and $secret" }),
        ]);
        f.Quotes.Add((1, "$actualKey", null, null));
        using var p = await f.ReadAsync();
        var steps = p.Commands.Single().Steps;
        Assert.Equal("Bearer $session", steps[0].Fields.Map("CustomHeaders").Text("Authorization"));
        Assert.Equal("Welcome $session and $secret", steps[1].Fields.Text("ChatText"));
        Assert.Equal("[[redacted:1]]", p.Quotes.Single().Text);
    }

    [Theory]
    [InlineData("pwd=x")]
    [InlineData("https://host.invalid/?pass=abc")]
    [InlineData("https://host.invalid/?api%5Fkey=abc")]
    public void Short_assigned_passwords_are_removed(string text) =>
        Assert.Contains("[[redacted:", new SecretScanner().Clean(text, SecretTextKind.Plain, _ => 1), StringComparison.Ordinal);

    [Fact]
    public void Encoded_values_are_checked_also_inside_scripts()
    {
        const string key = "OrchardSampleKey";
        var scanner = new SecretScanner([key]);
        var json = "{\"nested\":{\"value\":\"" + key + "\"}}";
        foreach (var text in new[] { Convert.ToBase64String(Encoding.UTF8.GetBytes(json)), @"{""value"":""Orch\u0061rdSampleKey""}",
            @"{\""password\"":\""abc\""}", @"{""\u0074oken"":""little""}", @"{""password"":""abcd\""tail""}" })
        {
            var cleaned = scanner.Clean("call('" + text + "')", SecretTextKind.Code, _ => 1);
            Assert.Contains("[[redacted:", cleaned, StringComparison.Ordinal);
            Assert.DoesNotContain("tail", cleaned, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("!socials https://discord.gg/a8f3Kd92Lm4xQ7pzT1 https://discord.com/invite/a8f3Kd92Lm4xQ7pzT1")]
    [InlineData("!follow https://www.instagram.com/a8f3Kd92Lm4xQ7pzT1 https://x.com/username https://bsky.app/profile/garden.test")]
    [InlineData("!color #05ccff #ab0123ff 18446744073709551615 12345678-0000-4ffd-8ffe-222233334444")]
    [InlineData("!raffle $username $arg1text https://youtu.be/kW1bq3fL9BM")]
    public void Ordinary_stream_text_survives(string text) =>
        Assert.Equal(text, new SecretScanner().Clean(text, SecretTextKind.Plain, _ => 1));
}
