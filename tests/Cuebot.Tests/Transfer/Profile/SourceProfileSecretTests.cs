using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class SourceProfileSecretTests : IDisposable
{
    private const string Token = "made7up3token9value2abc", Password = "Gar7enGate", Address = "10.77.88.99", StreamKey = "live-made-up-key-55", Webhook = "abcdef01-2345-4678-9abc-def012345678";

    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    [Fact]
    public async Task No_login_reaches_the_model_the_report_the_log_or_the_private_copy()
    {
        _f.Json["StreamingPlatformAuthentications"] = new JsonObject
        {
            ["Twitch"] = new JsonObject { ["Type"] = 1, ["UserID"] = "4455", ["UserOAuthToken"] = new JsonObject { ["accessToken"] = Token, ["refreshToken"] = Token + "r", ["expiresIn"] = 5 }, ["BotOAuthToken"] = null },
        };
        _f.Json["OBSStudioServerPassword"] = Password;
        _f.Json["OBSStudioServerIP"] = Address;
        _f.Json["PatreonOAuthToken"] = new JsonObject { ["accessToken"] = Token + "p" };
        _f.Json["Counters"] = new JsonObject { [Token] = new JsonObject { ["Name"] = Token, ["Amount"] = 1 } };
        _f.AddCommand("WebhookCommandModel", 10, id: Webhook);
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = $"my {Password} command" }, steps:
        [
            Step("ChatActionModel", 1, new() { ["ChatText"] = $"token is {Token}, basic {Convert.ToBase64String(Encoding.UTF8.GetBytes(Token))}" }),
            Step("CommandActionModel", 20, new() { ["CommandID"] = Webhook }),
            Step("WebRequestActionModel", 11, new() { ["Url"] = $"https://example.test/hook/{Webhook}?p={Uri.EscapeDataString(Password)}", ["CustomHeaders"] = new JsonObject { ["Authorization"] = "Bearer " + Token, ["Accept"] = "text/plain" } }),
            Step("ScriptActionModel", 38, new() { ["Script"] = $"var t = '{Token}';" }),
            Step("AitumActionModel", 53, new() { ["ActionType"] = 20, ["Value"] = StreamKey }),
            Step("ChatActionModel", 1, new() { ["ChatText"] = $"key {StreamKey}" }),
            Step("SerialActionModel", 21, new() { ["PortName"] = "COM77", ["Message"] = "on" }),
            Step("BrandNewActionModel", 99, new() { ["Thing"] = Token }),
        ]);
        _f.Quotes.Add((1, $"he said {Password}", Token, null));
        _f.AddViewer("9", "eve", 1, new() { ["Notes"] = $"knows {Password}", ["CustomTitle"] = Token });
        _f.Write();
        using (var db = _f.Connect()) Run(db, "INSERT INTO SettingsBackupHistory VALUES ('1', $0)", Token);

        using var p = await _f.Reader().ReadAsync(_f.SettingsPath);
        var texts = new List<string>();
        Collect(p, texts, []);
        texts.AddRange(p.Viewers.SelectMany(v => new[] { v.Notes, v.CustomTitle, v.Accounts[0].Username }).OfType<string>());
        texts.AddRange(_f.Log.Recent().Select(e => e.ToString()));
        texts.AddRange(Directory.EnumerateFiles(_f.WorkRoot, "*.bin", SearchOption.AllDirectories).Select(f => Encoding.Latin1.GetString(File.ReadAllBytes(f))));
        Assert.True(texts.Count > 200);
        foreach (var secret in new[] { Token, Password, Address, StreamKey, "COM77", Webhook, Webhook.Replace("-", "", StringComparison.Ordinal), Convert.ToBase64String(Encoding.UTF8.GetBytes(Token)).TrimEnd('=') })
            Assert.DoesNotContain(texts, t => t.Contains(secret, StringComparison.OrdinalIgnoreCase));

        // The rest is still there, and links to the webhook command still work.
        var webhook = p.Commands.Single(c => c.IsWebhook);
        Assert.NotEqual(Guid.Parse(Webhook), webhook.OwnId);
        Assert.Equal(webhook.OwnId, p.Commands[1].Steps[1].Fields.Id("CommandID"));
        Assert.Equal("text/plain", p.Commands[1].Steps[2].Fields.Map("CustomHeaders").Text("Accept"));
        Assert.StartsWith("var t = '[[redacted:", p.Commands[1].Steps[3].Fields.Text("Script"), StringComparison.Ordinal);
        Assert.Equal(SourceValueKind.Removed, p.Settings["OBSStudioServerPassword"]!.Kind);
        Assert.Equal(["AitumActionModel.Value", "OBSStudioServerIP", "OBSStudioServerPassword", "PatreonOAuthToken", "PortName", "StreamingPlatformAuthentications"], p.Report.RemovedLogins);
        Assert.Equal(("Twitch", true, false), (p.Connections[0].Platform.Name, p.Connections[0].Streamer, p.Connections[0].Bot));
        Assert.Contains(p.Report.Redactions, r => r is { Reason: SecretReason.WebhookLink, Place: "Url" });
        Assert.Equal(p.Report.RedactionCount, p.Report.Redactions.Count);
    }

    [Fact]
    public async Task Errors_have_no_contents_in_them()
    {
        _f.Json["OBSStudioServerPassword"] = Password;
        _f.Write();
        File.WriteAllText(_f.SettingsPath, File.ReadAllText(_f.SettingsPath).Replace("\"Name\"", Password, StringComparison.Ordinal));
        var ex = await Assert.ThrowsAsync<SourceProfileException>(() => _f.Reader().ReadAsync(_f.SettingsPath));
        Assert.DoesNotContain(Password, ex + string.Concat(_f.Log.Recent()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_of_the_models_never_shows_contents()
    {
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "visible" }, [Step("ChatActionModel", 1, new() { ["ChatText"] = "visible" })]);
        _f.Quotes.Add((1, "visible", "visible", null));
        _f.AddViewer("1", "visible");
        _f.Json["Name"] = "visible";
        _f.Json["Counters"] = new JsonObject { ["visible"] = new JsonObject { ["Name"] = "visible", ["Amount"] = 1 } };
        using var p = await _f.ReadAsync();
        object[] all = [p, p.Info, p.Report, p.Commands[0], p.Commands[0].Id, p.Commands[0].Steps[0], p.Commands[0].Steps[0].Fields, p.Commands[0].Steps[0].Fields["ChatText"]!, p.Quotes[0], p.Counters[0], p.Counters[0].Id, p.Viewers, p.Viewers.First(), p.Viewers.First().Accounts[0]];
        Assert.All(all, o => Assert.DoesNotContain("visible", o.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void A_profile_where_a_streamer_bot_export_belongs_gets_a_pointer_and_exports_stay_as_they_were()
    {
        using var env = new TransferTestEnv();
        _f.Write();
        var json = Assert.Throws<TransferFormatException>(() => env.Service.Preview(File.ReadAllText(_f.SettingsPath)));
        var backup = Assert.Throws<TransferFormatException>(() => env.Service.Preview(File.ReadAllText(_f.Backup())));
        Assert.Contains("another bot", json.Message, StringComparison.Ordinal);
        Assert.Equal(json.Message, backup.Message);

        const string export = """{"meta":{"name":"x"},"data":{"actions":[{"id":"0b7f1c1e-0000-4000-8000-000000000001","name":"\"StreamingPlatformAuthentications\"","subActions":[]}]},"version":23}""";
        Assert.Single(env.Service.Preview(export).Items);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode(File.ReadAllText(_f.SettingsPath)).Kind);   // the classifier itself is unchanged
    }

    /// <summary>Every text reachable from the public and private state of the model, texts of objects included.</summary>
    private static void Collect(object? value, List<string> texts, HashSet<object> seen)
    {
        if (value is null or Delegate or Type or Stream or Microsoft.Win32.SafeHandles.SafeFileHandle) return;
        if (value is string text)
        {
            texts.Add(text);
            return;
        }
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum) return;
        if (!type.IsValueType && !seen.Add(value)) return;
        texts.Add(value.ToString() ?? "");
        if (value is IEnumerable items && value is not SourceViewers)
            foreach (var item in items) Collect(item, texts, seen);
        if (type.Namespace?.StartsWith("Cuebot", StringComparison.Ordinal) != true && !type.IsGenericType) return;
        for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!field.FieldType.IsPointer && !field.FieldType.IsByRefLike) Collect(field.GetValue(value), texts, seen);
    }
}

public sealed class SecretScannerTests
{
    private static string Clean(string text, SecretTextKind kind = SecretTextKind.Plain, params string[] known)
    {
        var n = 0;
        return new SecretScanner(known).Clean(text, kind, _ => ++n);
    }

    // Put together here, so that no whole key-like text stands in the repository.
    private static readonly string Random = "a8f3" + "Kd92" + "Lm4x" + "Q7pz" + "T1";

    [Fact]
    public void Finds_the_known_forms_of_keys()
    {
        Assert.Equal("send [[redacted:1]] now", Clean("send https://discord.com/api/web" + "hooks/123/abcDEF now"));
        Assert.Equal("x [[redacted:1]]", Clean("x eyJ" + "hbGciOiJI.eyJzdWIiOiIx.c2lnbmF0dXJl"));
        Assert.Equal("[[redacted:1]] ok", Clean("gh" + "p_" + "abcdefghij0123456789ABCD ok"));
        Assert.Equal("Bearer [[redacted:1]]", Clean("Bearer " + Random));
    }

    [Fact]
    public void Finds_secrets_in_addresses()
    {
        Assert.Equal("https://[[redacted:1]]@host.test/a", Clean("https://me:pw@host.test/a"));
        Assert.Equal("https://host.test/a?api_key=[[redacted:1]]&b=2", Clean("https://host.test/a?api_key=abc&b=2"));
        Assert.Equal("https://host.test/[[redacted:1]]/go", Clean($"https://host.test/{Random}/go"));
        Assert.Equal("host.test/x?token=[[redacted:1]]", Clean("host.test/x?token=abc", SecretTextKind.Address));
    }

    [Theory]
    [InlineData("https://host.test/a?key=$apikey&keyword=garden")]
    [InlineData("https://host.test/0b7f1c1e-0000-4000-8000-000000000001/1234567890123456789")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://clips.twitch.tv/BraveGardenCatDance-a8f3Kd92Lm4xQ7pz")]
    [InlineData("https://host.test/a8f3Kd92Lm4xQ7pzT1.png")]
    [InlineData("The password: please ask a mod")]
    [InlineData("My favourite keyboard = mechanical")]
    [InlineData("C:\\Users\\Public\\sound.mp3")]
    [InlineData("$username spent $arg1text coins")]
    public void Leaves_ordinary_text_alone(string text) => Assert.Same(text, Clean(text));

    [Fact]
    public void Finds_named_values_in_code()
    {
        Assert.Equal("const apiKey = \"[[redacted:1]]\"; run(apiKey);", Clean("const apiKey = \"hello-there\"; run(apiKey);", SecretTextKind.Code));
        Assert.Equal("token = getToken()", Clean("token = getToken()", SecretTextKind.Code));
        Assert.Equal("{\"password\":\"[[redacted:1]]\"}", Clean("{\"password\":\"garden\"}"));
    }

    [Fact]
    public void Known_secrets_are_found_in_every_form_but_short_ones_only_alone()
    {
        Assert.Equal("a [[redacted:1]] b [[redacted:2]]", Clean("a s3cr&t+value b s3cr%26t%2Bvalue", known: "s3cr&t+value"));
        Assert.Equal("gardener [[redacted:1]]", Clean("gardener garden", known: "garden"));
        Assert.Equal("the cat sat", Clean("the cat sat", known: "cat"));
        Assert.Equal("[[redacted:1]]", Clean("cat", known: "cat"));
    }

    [Fact]
    public void Hides_the_name_in_user_folders_and_does_not_trust_markers_in_the_text()
    {
        Assert.Equal("%USERPROFILE%\\Music\\a.mp3", Clean("C:\\Users\\Some One\\Music\\a.mp3"));
        Assert.Equal("[[redacted-text:7]]", Clean("[[redacted:7]]"));
    }

    [Fact]
    public void Long_hostile_text_is_searched_quickly()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var part in new[] { "a", "key=", "C:\\Users\\", "https://", "eyJ", "\"token\":", "x-" }) Clean(string.Concat(Enumerable.Repeat(part, 200_000 / part.Length)), known: "garden-gate-77");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }
}
