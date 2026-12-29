using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Tests.Golden;

namespace Cuebot.Tests.Transfer;

/// <summary>
/// Pins what importing a Streamer.bot export gives today: the whole bundle, the review items, the notes and the
/// placeholders for invented exports, compared with TestData/StreamerBotGolden/*.golden.json (see <see cref="GoldenFile"/>).
/// </summary>
public sealed partial class StreamerBotGoldenTests
{
    private const string Data = "StreamerBotGolden";

    private static readonly string[] Names =
    [
        "everyday", "old-format", "single-action", "odd-values",
        "every-sub-actions-default", "every-sub-actions-filled", "every-triggers-default", "every-triggers-filled",
    ];

    public static TheoryData<string> Documents => new(Names);

    private static string Input(string name) => GoldenFile.ReadInput(Data, name + ".input.json");

    private static object Import(string text)
    {
        using var env = new TransferTestEnv();
        var plan = env.Service.Preview(text);
        plan.Bundle.Header.CreatedAt = DateTimeOffset.UnixEpoch;
        return new { plan.Source, plan.Bundle, plan.Items, plan.Report };
    }

    private static bool Large(string name) => name.StartsWith("every-", StringComparison.Ordinal);

    [Theory]
    [MemberData(nameof(Documents))]
    public void Import_matches_the_golden_file(string name)
    {
        var json = Input(name);
        GoldenFile.Check(Import(json), Data, name + ".golden.json", json, compactRows: Large(name));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void Import_does_not_depend_on_the_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in Names.Reverse())
            {
                var json = Input(name);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var expected = GoldenFile.Format(Import(json), json, compactRows: Large(name));
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                Assert.Equal(expected, GoldenFile.Format(Import(json), json, compactRows: Large(name)));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_export_string_imports_like_its_json()
    {
        var json = Input("everyday");
        Assert.Equal(GoldenFile.Format(Import(json), json), GoldenFile.Format(Import(TransferTestEnv.SbString(json)), json));

        // A stored string: the wrapping itself must keep being read, also when a chat or mail broke it into lines.
        var stored = GoldenFile.ReadInput(Data, "single-action.sb").Trim();
        var single = Input("single-action");
        var expected = GoldenFile.Format(Import(single), single);
        Assert.Equal(expected, GoldenFile.Format(Import(stored), single));
        var wrapped = string.Join("\r\n", Lines().Matches(stored).Select(m => m.Value));
        Assert.Equal(expected, GoldenFile.Format(Import($"  {wrapped}\r\n"), single));
    }

    /// <summary>The list of rules itself: adding, removing or re-pointing one shows here.</summary>
    [Fact]
    public void The_mapping_rules_match_the_golden_file()
    {
        var table = StreamerBotMappingTable.Default;
        static string Text(SbRule r) =>
            $"{r.Name} → {r.TargetType} [{string.Join(", ", r.TypeKeys)}]"
            + (r.Signatures.Count > 0 ? " fields " + string.Join(" or ", r.Signatures.Select(s => string.Join("+", s))) : "")
            + (r.Excludes.Count > 0 ? " without " + string.Join(", ", r.Excludes) : "")
            + (r.Tentative ? " (tentative)" : "");
        static string[] Gaps(IReadOnlyDictionary<string, string> gaps) =>
            [.. gaps.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}: {g.Value}")];

        GoldenFile.Check(new
        {
            SubActions = table.SubActions.Select(Text).Order(StringComparer.Ordinal).ToArray(),
            Triggers = table.Triggers.Select(Text).Order(StringComparer.Ordinal).ToArray(),
            NoEquivalentSubActions = Gaps(StreamerBotMappingTable.NoEquivalentSubActions),
            NoEquivalentTriggers = Gaps(StreamerBotMappingTable.NoEquivalentTriggers),
        }, Data, "rules.golden.json");
    }

    /// <summary>A rule without a sample would leave what it produces unpinned.</summary>
    [Fact]
    public void Every_rule_is_used_by_at_least_one_document()
    {
        var mapped = Names
            .SelectMany(name => new StreamerBotImporter().Convert(Input(name)).Report.Mapped)
            .Select(line => line.Split(" (")[0].Split(" ×")[0])
            .ToHashSet(StringComparer.Ordinal);
        var table = StreamerBotMappingTable.Default;
        var missing = table.SubActions.Select(r => $"Sub-action {r.Name} → {r.TargetType}")
            .Concat(table.Triggers.Select(r => $"Trigger {r.Name} → {r.TargetType}"))
            .Where(line => !mapped.Contains(line))
            .ToList();
        Assert.True(missing.Count == 0, "Add a sample to the every-*.input.json files for: " + string.Join("; ", missing));
    }

    [Fact]
    public void Damaged_input_is_refused_with_these_messages()
    {
        var good = TransferTestEnv.SbString(Input("single-action"));
        // What a damaged compressed block unpacks to depends on the system's zlib; only the refusal is pinned.
        var corrupt = Convert.FromBase64String(good);
        for (var i = 14; i < corrupt.Length; i++) corrupt[i] = 0xAA;
        Assert.Throws<TransferFormatException>(() => Import(Convert.ToBase64String(corrupt)));
        static string Sb(string json) => TransferTestEnv.SbString(json);

        (string Name, string Text)[] cases =
        [
            ("nothing", ""), ("blank", " \r\n\t"), ("words", "hello there"), ("base64 of other bytes", Convert.ToBase64String("abcdef"u8.ToArray())),
            ("cut off string", good[..(good.Length / 2 / 4 * 4 + 1)]), ("marker only", Convert.ToBase64String("SBAE"u8.ToArray())),
            ("marker without gzip", Convert.ToBase64String("SBAEnot gzip at all"u8.ToArray())),
            ("cut off json", "{\"data\":{\"actions\":["), ("array", Sb("[1,2]")), ("number", Sb("5")), ("empty export", "{}"),
            ("empty lists", Sb("{\"data\":{\"actions\":[],\"commands\":[]}}")), ("only unread lists", Sb("{\"data\":{\"websocketServers\":[{}]}}")),
            ("too long", new string('A', TransferCodec.MaxInputChars + 1)),
        ];
        var results = cases.Select(c =>
        {
            try
            {
                Import(c.Text);
                return $"{c.Name}: imported";
            }
            catch (TransferFormatException ex)
            {
                // What follows "JSON:" is .NET's own wording.
                var at = ex.Message.IndexOf("JSON:", StringComparison.Ordinal);
                return $"{c.Name}: {(at < 0 ? ex.Message : ex.Message[..(at + 4)])}";
            }
            catch (Exception ex)
            {
                return $"{c.Name}: {ex.GetType().Name}";
            }
        }).ToArray();
        GoldenFile.Check(results, Data, "damaged.golden.json");
    }

    [Fact]
    public void Decode_tells_the_kinds_of_input_apart()
    {
        const string sb = """{"data":{"actions":[]}}""";
        var bundle = TransferCodec.Encode(new TransferBundle { Header = { Name = "x" } });
        var cuebotJson = TransferCodec.ToJson(new TransferBundle());
        string Gz(string json) => Convert.ToBase64String(TransferTestEnv.Gzip(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode(bundle).Kind);
        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode("cuebot1:" + bundle[TransferCodec.StringPrefix.Length..]).Kind);
        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode(cuebotJson).Kind);
        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode("\r\n \t" + cuebotJson + "\r\n").Kind);
        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode("\uFEFF" + cuebotJson).Kind);
        Assert.Equal(PayloadKind.Cuebot, TransferCodec.Decode(Gz(cuebotJson)).Kind);
        Assert.Equal(new DecodedPayload(PayloadKind.StreamerBot, sb), TransferCodec.Decode(TransferTestEnv.SbString(sb)));
        Assert.Equal(new DecodedPayload(PayloadKind.StreamerBot, sb), TransferCodec.Decode(sb));
        Assert.Equal(new DecodedPayload(PayloadKind.StreamerBot, sb), TransferCodec.Decode(Gz(sb)));
        // Any other JSON object counts as Streamer.bot, also one with a "format" of its own or another spelling.
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("{}").Kind);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("""{"format":"something.else"}""").Kind);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("""{"Format":"cuebot.bundle"}""").Kind);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("""{"format":"cuebot.bundle.extra"}""").Kind);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("""{"format":"CUEBOT.BUNDLE"}""").Kind);
        Assert.Equal(PayloadKind.StreamerBot, TransferCodec.Decode("""{"format":1}""").Kind);

        foreach (var junk in (string[])["junk!", "[1]", Gz("[1]"), "CUEBOT1:" + Gz(sb), "CUEBOT1:???", Convert.ToBase64String("plain"u8.ToArray())])
            Assert.Throws<TransferFormatException>(() => TransferCodec.Decode(junk));
    }

    /// <summary>Which DLL paths count as "full" is asked of the running system, so this is not in a golden file.</summary>
    [Fact]
    public void Full_dll_paths_are_kept_where_the_system_reads_them_as_full()
    {
        var own = Path.Combine(Path.GetTempPath(), "Invented.dll");
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            data = new { actions = new[] { new { name = "A", subActions = new[] { new { type = 99999, code = "//", references = new[] { own, @"C:\lib\Other.dll" } } } } } },
        });
        var step = new StreamerBotImporter().Convert(json).Bundle.Actions[0].SubActions[0];
        var lines = step.Parameters["references"].Split('\n');
        Assert.Equal(own, lines[0]);
        Assert.Equal(OperatingSystem.IsWindows()
            ? @"C:\lib\Other.dll"
            : @"# Other.dll (was C:\lib\Other.dll in Streamer.bot): replace this line with the full path to your copy", lines[1]);
    }

    [Fact]
    public void Long_original_settings_are_cut_off()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            data = new { actions = new[] { new { name = "A", subActions = new[] { new { type = "Nope", big = new string('x', 40_000) } } } } },
        });
        var (bundle, report) = new StreamerBotImporter().Convert(json);
        var source = bundle.Actions[0].SubActions[0].Parameters["sourceJson"];
        Assert.EndsWith("\n… (truncated)", source);
        Assert.Equal(32 * 1024 + "\n… (truncated)".Length, source.Length);
        Assert.Equal(source, Assert.Single(report.Placeholders).Json);
    }

    [GeneratedRegex(".{1,40}")]
    private static partial Regex Lines();
}
