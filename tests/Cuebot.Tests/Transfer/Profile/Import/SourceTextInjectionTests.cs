using System.Net;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What a viewer types, is called or gets somebody to save is only ever text, wherever it travels.</summary>
public sealed class SourceTextInjectionTests : IDisposable
{
    private static readonly string[] Hostile =
    [
        "$username", "$targetusername $arg1text", "%user% %userName%", "~secret~", "$math(1+1)$", "$parse(user)$ $upper(a)$", "$count(aa,a)$",
        "$urldecode(%7Esecret%7E)$ $urldecode(%24username)$", @"\%user\% \$username \~secret\~ \\", "$randomnumber9 $dateyear $quote1 $top3coins $usercoins",
        "%$username% ~$username~ $%user%", ")$ $username $math(", "a\r\n~secret~\nx=%user%", "$unicode36username", "🎉$username🎉", "$", "%", "~", "\\",
    ];

    private readonly SourceTextBench _bench = new(new LateStep());

    public SourceTextInjectionTests()
    {
        _bench.Globals.Set("secret", "LEAK", false);
        _bench.Points.Set("Twitch", "11", "ada", 77, "Coins");
    }

    public void Dispose() => _bench.Dispose();

    /// <summary>Fills in its text itself, like a webhook that puts each value in quotes.</summary>
    private sealed class LateStep : ISubActionHandler
    {
        public string TypeId => "test.late";
        public string Category => "Test";
        public string DisplayName => "Late";
        public IReadOnlyList<ParameterDescriptor> Parameters => [new("content", "Content", ParameterKind.Multiline) { ResolveVariables = false }];
        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
        {
            context.Args["answer"] = context.Resolve(p["content"]);
            return Task.FromResult(SubActionResult.Next);
        }
    }

    public static TheoryData<string> Values => [.. Hostile];

    [Theory]
    [MemberData(nameof(Values))]
    public async Task From_every_place_a_viewer_can_write(string value)
    {
        foreach (var key in (string[])["message", "userInput", "input0", "input1", "userName", "user", "targetUser", "httpResponse", "rewardTitle", "own", "ünï"])
            _bench.Args[key] = value;
        _bench.Args["inputCount"] = 2;
        _bench.Globals.Set("note", value, false);
        _bench.Quotes.Add(value, game: value);
        _bench.Twitch.Data[SourceTextQuery.Channel] = new() { ["channelTitle"] = value, ["channelGame"] = value, ["channelTags"] = value };
        // Written by the import, or left for the action to fill in.
        foreach (var text in (string[])["$message", "$username", "$userdisplayname", "$targetuserdisplayname", "$arg1text", "$webrequestresult", "$rewardname",
            "%own%", "%ünï%", "~note~", "$streamtitle", "$streamgame", "$streamtwitchtags"])
            Assert.Equal("<" + value + ">", await _bench.Text("<" + text + ">"));
        Assert.Equal(value + " " + value, await _bench.Text("$arg1:2text"));
        Assert.Equal($"Quote #1: \"{value}\" [{value}] [03/04/2026]", await _bench.Text("$quotelatest"));
    }

    [Theory]
    [MemberData(nameof(Values))]
    public async Task On_its_way_through_variables_actions_and_loops(string value)
    {
        _bench.Args["message"] = value;
        var child = new ActionDefinition { Name = "Child", SubActions = [SourceTextBench.Step("core.setGlobal", ("name", "child"), ("value", "%passed%"))] };
        _bench.Profile.Profile.Actions.Add(child);
        _bench.Profile.NotifyChanged();
        foreach (bool? marked in (bool?[])[null, true])
        {
            child.SourceText = marked;
            foreach (bool? parent in (bool?[])[null, true])
            {
                var loop = SourceTextBench.Step("core.while", ("left", "%loopIteration%"), ("operator", "less than"), ("right", "3"));
                loop.Branches["Body"] = [SourceTextBench.Set("copy", "%copy%")];
                var pick = SourceTextBench.Step("core.switch", ("input", "%copy%"), ("cases", "%message%"));
                pick.Branches["%message%"] = [SourceTextBench.Set("answer", "%copy%")];
                Assert.True(await _bench.Engine.RunAsync(new ActionDefinition
                {
                    Name = "Imported", SourceText = parent,
                    SubActions =
                    [
                        SourceTextBench.Set("copy", "%message%"), loop, pick,
                        SourceTextBench.Step("core.setGlobal", ("name", "kept"), ("value", "%copy%")),
                        SourceTextBench.Step("core.runAction", ("action", "Child"), ("arguments", "passed=~kept~")),
                    ],
                }, _bench.Args));
                Assert.Equal(value, _bench.Final["answer"]);
                Assert.Equal(value, _bench.Globals.Get("kept"));
                Assert.Equal(value, _bench.Globals.Get("child"));
                foreach (bool? later in (bool?[])[null, true]) Assert.Equal(value + "|", await _bench.Text("~kept~|", later));
            }
        }
    }

    [Theory]
    [InlineData("$message$username", "$user", "name", "$username")]
    [InlineData("$$message", "username", "x", "$username")]
    [InlineData("%$message%", "user", "x", "%user%")]
    [InlineData("~$message~", "secret", "x", "~secret~")]
    [InlineData("$message$username", "%use", "r%", "%user%")]
    [InlineData("$message$username$message", "~", "secret", "~secret~")]
    [InlineData("$message(1+1)$", "$math", "x", "$math(1+1)$")]
    [InlineData("$message(1+1)$username", "$upper", "$", "$upper(1+1)$")]
    [InlineData("\\$message", "$username", "x", "\\$username")]
    [InlineData("$username$message", "username", "$", "$username")]
    public async Task Two_values_that_make_a_code_together(string source, string message, string name, string expected)
    {
        (_bench.Args["message"], _bench.Args["userName"]) = (message, name);
        var result = new SourceTextConverter().Convert(source);
        var once = await _bench.Text(result.Text);
        Assert.Equal(expected, once);
        if (!result.NeedsResolver) Assert.Equal(expected, await _bench.Text(result.Text, null));
        _bench.Args["message"] = once;
        foreach (bool? marked in (bool?[])[null, true]) Assert.Equal(expected, await _bench.Text("%message%", marked));
    }

    [Theory]
    [MemberData(nameof(Values))]
    public async Task Inside_a_function(string value)
    {
        _bench.Args["message"] = value;
        Assert.Equal(value.Length.ToString(), await _bench.Text(@"$count($message,[\s\S])$"));
        Assert.Equal("1", await _bench.Text("$count(<$message>,$message)$"));
        Assert.Equal(WebUtility.UrlDecode(value), await _bench.Text("$urldecode($message)$"));
        Assert.Equal("0", await _bench.Text("$math(5+$message)$"));
        Assert.Equal("Invalid date", await _bench.Text("$datefrom($message)$"));
    }

    [Fact]
    public async Task A_step_that_fills_in_its_own_text_gets_its_answers_too()
    {
        _bench.Twitch.Data[SourceTextQuery.Channel] = new() { ["channelTitle"] = "$username ~secret~" };
        Assert.True(await _bench.Engine.RunAsync(new ActionDefinition
        {
            Name = "Imported", SourceText = true, SubActions = [SourceTextBench.Step("test.late", ("content", "$streamtitle by $username"))],
        }, _bench.Args));
        Assert.Equal("$username ~secret~ by ada", _bench.Final["answer"]);
    }

    [Fact]
    public async Task A_pattern_a_viewer_writes_cannot_hold_up_the_action()
    {
        _bench.Args["message"] = new string('a', 5000) + "!";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("$count($message,^(a+)+$)$", await _bench.Text("$count($message,^(a+)+$)$"));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
        _bench.Args["message"] = "(a+)+$";
        Assert.Equal("0", await _bench.Text("$count(aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!,$message)$"));
    }
}
