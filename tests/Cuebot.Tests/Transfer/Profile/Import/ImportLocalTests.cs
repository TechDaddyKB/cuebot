using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportLocalTests
{
    private sealed class Links : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => "Stars";
    }

    [Theory]
    [InlineData("ExternalProgram", 3, """{"FilePath":"Z:\\tools\\run.exe","Arguments":"--who $username","SaveOutput":true}""", "core.runProgram", "waitSeconds", "30", "arguments")]
    [InlineData("Script", 38, """{"ActionType":0,"Script":"return true;"}""", "code.csharp", "code", "return true;", "entry point")]
    [InlineData("Script", 38, """{"ActionType":1,"Script":"print('$username')"}""", "code.python", "code", "print('$username')", "entry point")]
    [InlineData("WebRequest", 11, """{"ResponseType":0,"HttpMethod":1,"Url":"https://example.invalid/","RequestBody":"$username"}""", "core.httpRequest", "body", "%userName%", "headers")]
    [InlineData("Input", 4, """{"ActionType":0,"Control":true,"Shift":true,"VirtualKey":112}""", "input.keyboardPress", "keys", "Ctrl+Shift+F1", "")]
    [InlineData("Input", 4, """{"ActionType":1,"VirtualKey":65}""", "input.keyboardPress", "hold", "250", "quarter")]
    [InlineData("File", 13, """{"ActionType":0,"FilePath":"x.txt","TransferText":"$username"}""", "core.writeFile", "content", "%userName%", "file")]
    [InlineData("File", 13, """{"ActionType":1,"FilePath":"x.txt","TransferText":"ok"}""", "core.writeFile", "mode", "Append", "line break")]
    [InlineData("File", 13, """{"ActionType":2,"FilePath":"x.txt","TransferText":"my result"}""", "core.readFile", "variable", "myresult", "file")]
    [InlineData("File", 13, """{"ActionType":3,"FilePath":"x.txt","TransferText":"line","LineIndex":"3"}""", "core.readSpecificLine", "lineNumber", "3", "file")]
    [InlineData("File", 13, """{"ActionType":4,"FilePath":"x.txt","TransferText":"line"}""", "core.readRandomLine", "skipEmpty", "false", "file")]
    [InlineData("File", 13, """{"ActionType":5,"FilePath":"x.txt","TransferText":"line","LineIndex":"3"}""", "core.editFileLines", "lineNumber", "3", "one line")]
    [InlineData("File", 13, """{"ActionType":6,"FilePath":"x.txt","TransferText":"line"}""", "core.editFileLines", "where", "Random line", "one line")]
    [InlineData("File", 13, """{"ActionType":7,"FilePath":"x.txt","TransferText":"$username","LineIndex":"2"}""", "core.editFileLines", "content", "%userName%", "one line")]
    [InlineData("File", 13, """{"ActionType":8,"FilePath":"x.txt","TransferText":"hello"}""", "core.editFileLines", "action", "Insert a line", "one line")]
    [InlineData("File", 13, """{"ActionType":9,"FilePath":"x.txt","TransferText":"ok"}""", "core.editFileLines", "find", "ok", "one line")]
    [InlineData("File", 13, """{"ActionType":10,"FilePath":"x.txt","TransferText":"rows"}""", "core.setArgument", "name", "rows", "10,000")]
    [InlineData("File", 13, """{"ActionType":11,"FilePath":"x.txt","TransferText":"row"}""", "core.while", "maxIterations", "10000", "10,000")]
    [InlineData("File", 13, """{"ActionType":12,"FilePath":"x.txt","TransferText":"row","SearchText":"hi"}""", "core.if", "operator", "contains", "10,000")]
    [InlineData("File", 13, """{"ActionType":13,"FilePath":"x.txt","TransferText":"row","SearchText":"hi","CaseSensitive":true}""", "core.if", "caseSensitive", "true", "10,000")]
    public async Task Local_step_and_report_agree(string kind, int number, string json, string type, string key, string expected, string difference)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, Links>());
        var fields = JsonNode.Parse(json)!.AsObject();
        if (kind == "Consumables") fields["CurrencyID"] = Coins;
        w.AddChat("Local", "local", [Step(kind + "ActionModel", number, fields)]);
        var plan = (await w.ImportAsync()).Plan;
        var action = w.Host.Action("Local");
        Assert.False(action.Enabled);
        var made = TransferReferences.Walk(action.SubActions).First(s => s.Type == type);
        Assert.Equal(expected, made.Parameters[key]);
        var item = plan.Items.Single(i => i.Name == "Local");
        var report = plan.Report.Items.Single(i => i.Name == "Local");
        Assert.Equal(report.Outcome, item.Outcome);
        Assert.Empty(item.Placeholders);
        if (difference.Length > 0) Assert.Contains(report.Reasons, r => r.Text.Contains(difference) && item.Notes.Contains(r.Text));
        if (kind is "File" or "ExternalProgram" or "Script" or "Input" or "WebRequest" or "Sound")
        {
            Assert.Equal(MoveOutcome.NeedsYou, item.Outcome);
            Assert.NotEmpty(StepApproval.Pending(action));
        }
    }

    [Fact]
    public async Task File_search_is_inert_until_review_then_returns_plain_text_and_a_one_based_number()
    {
        await using var w = new ImportWorld();
        var path = Path.Combine(w.Host.Folder, "input.txt");
        await File.WriteAllTextAsync(path, "no\nyes %user%\nyes again");
        w.AddChat("Search", "search", [
            Step("FileActionModel", 13, new() { ["FilePath"] = path, ["ActionType"] = 12, ["SearchText"] = "yes", ["TransferText"] = "hit" }),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "found", ["ReplacementText"] = "$hitlinenumber $hit", ["MakeGloballyUsable"] = true })]);
        await w.ImportAsync();
        var action = w.Host.Action("Search");
        var engine = w.Host.Get<ActionEngine>();
        Assert.False(await engine.RunAsync(action));
        Assert.False(w.Host.Globals.Contains("found"));
        w.Host.Edit(p => p.Actions.ForEach(a => StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash))));
        action = w.Host.Action("Search");
        Assert.True(await engine.RunAsync(action, new Dictionary<string, object?> { ["user"] = "private" }));
        Assert.Equal("2 yes %user%", w.Host.Globals.Get("found"));
    }

    [Fact]
    public async Task A_web_address_encodes_only_the_values_and_each_risky_step_needs_its_own_approval()
    {
        await using var w = new ImportWorld();
        w.AddChat("Review", "review", [
            Step("ScriptActionModel", 38, new() { ["ActionType"] = 1, ["Script"] = "print('hello')" }),
            Step("ExternalProgramActionModel", 3, new() { ["FilePath"] = "Z:\\demo.exe", ["Arguments"] = "name=$username" }),
            Step("WebRequestActionModel", 11, new()
            {
                ["Url"] = "https://example.invalid/?name=$message", ["HttpMethod"] = 2, ["ResponseType"] = 1,
                ["JSONToSpecialIdentifiers"] = new JsonObject { ["rows/0/item"] = "title" },
                ["CustomHeaders"] = new JsonObject { ["X-Name"] = "$username" },
            })]);
        await w.ImportAsync();
        var action = w.Host.Action("Review");
        Assert.Equal([StepApprovalKind.Script, StepApprovalKind.Program, StepApprovalKind.WebRequest], StepApproval.Pending(action).Select(p => p.Kind));
        var steps = TransferReferences.Walk(action.SubActions).ToList();
        Assert.Equal("name=%userName%", steps.Single(s => s.Type == "core.runProgram").Parameters["arguments"]);
        Assert.Equal("$['rows'][0]['item']", steps.Single(s => s.Type == "core.jsonGetValue").Parameters["path"]);
        var web = steps.Single(s => s.Type == "core.httpRequest");
        var context = new ActionRunContext(action, new() { ["message"] = "a & %user%", ["userName"] = "Guest" },
            w.Host.Get<ActionEngine>(), w.Host.Globals, w.Host.Log, 0);
        var handler = w.Host.Get<IEnumerable<ISubActionHandler>>().Single(h => h.TypeId == web.Type);
        var resolved = ActionEngine.ResolveParameters(handler, web, context);
        Assert.Equal("https://example.invalid/?name=a+%26+%25user%25", resolved["url"]);
        Assert.Equal("X-Name: Guest", resolved["headers"]);
        context.Args["userName"] = "A\nX-Test: 1";
        Assert.Throws<InvalidOperationException>(() => ActionEngine.ResolveParameters(handler, web, context));
    }
}
