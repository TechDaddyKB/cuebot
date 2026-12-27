using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;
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
    [InlineData("ExternalProgram", 3, """{"FilePath":"Z:\\tools\\run.exe","Arguments":"--who $username","SaveOutput":true}""", "core.runProgram", "waitSeconds", "30", "1,000 lines")]
    [InlineData("Script", 38, """{"ActionType":0,"Script":"return true;"}""", "code.csharp", "code", "return true;", "entry point")]
    [InlineData("Script", 38, """{"ActionType":1,"Script":"print('$username')"}""", "code.python", "code", "print('$username')", "entry point")]
    [InlineData("WebRequest", 11, """{"ResponseType":0,"HttpMethod":1,"Url":"https://example.invalid/","RequestBody":"$username"}""", "core.httpRequest", "body", "%userName%", "&amp;")]
    [InlineData("WebRequest", 11, """{"ResponseType":1,"HttpMethod":0,"Url":"https://example.invalid/","JSONToSpecialIdentifiers":{"user":"name"}}""", "core.jsonGetValue", "variable", "name", "")]
    [InlineData("Input", 4, """{"ActionType":0,"Control":true,"Shift":true,"VirtualKey":112}""", "input.keyboardPress", "keys", "Ctrl+Shift+F1", "")]
    [InlineData("Input", 4, """{"ActionType":1,"VirtualKey":65}""", "input.keyboardPress", "hold", "250", "quarter")]
    [InlineData("File", 13, """{"ActionType":0,"FilePath":"x.txt","TransferText":"$username"}""", "core.writeFile", "content", "%userName%", "")]
    [InlineData("File", 13, """{"ActionType":1,"FilePath":"x.txt","TransferText":"ok"}""", "core.writeFile", "mode", "Append on a new line", "")]
    [InlineData("File", 13, """{"ActionType":2,"FilePath":"x.txt","TransferText":"my result"}""", "core.readFile", "variable", "myresult", "")]
    [InlineData("File", 13, """{"ActionType":3,"FilePath":"x.txt","TransferText":"line","LineIndex":"3"}""", "core.readSpecificLine", "lineNumber", "3", "")]
    [InlineData("File", 13, """{"ActionType":4,"FilePath":"x.txt","TransferText":"line"}""", "core.readRandomLine", "skipEmpty", "false", "")]
    [InlineData("File", 13, """{"ActionType":5,"FilePath":"x.txt","TransferText":"line","LineIndex":"3"}""", "core.editFileLines", "lineNumber", "3", "")]
    [InlineData("File", 13, """{"ActionType":6,"FilePath":"x.txt","TransferText":"line"}""", "core.editFileLines", "where", "Random line", "")]
    [InlineData("File", 13, """{"ActionType":7,"FilePath":"x.txt","TransferText":"$username","LineIndex":"2"}""", "core.editFileLines", "content", "%userName%", "")]
    [InlineData("File", 13, """{"ActionType":8,"FilePath":"x.txt","TransferText":"hello"}""", "core.editFileLines", "action", "Insert a line", "")]
    [InlineData("File", 13, """{"ActionType":9,"FilePath":"x.txt","TransferText":"ok"}""", "core.editFileLines", "find", "ok", "")]
    [InlineData("File", 13, """{"ActionType":10,"FilePath":"x.txt","TransferText":"rows"}""", "core.setArgument", "name", "rows", "")]
    [InlineData("File", 13, """{"ActionType":11,"FilePath":"x.txt","TransferText":"row"}""", "core.while", "maxIterations", "10000", "10,000")]
    [InlineData("File", 13, """{"ActionType":12,"FilePath":"x.txt","TransferText":"row","SearchText":"hi"}""", "core.if", "operator", "contains", "10,000")]
    [InlineData("File", 13, """{"ActionType":13,"FilePath":"x.txt","TransferText":"row","SearchText":"hi","CaseSensitive":true}""", "core.if", "caseSensitive", "true", "10,000")]
    [InlineData("Moderation", 22, """{"ActionType":0,"TargetUsername":"$username","TimeoutAmount":"42"}""", "chat.moderate", "duration", "42", "moderators and VIPs")]
    [InlineData("Moderation", 22, """{"ActionType":1}""", "chat.moderate", "duration", "1", "moderators and VIPs")]
    [InlineData("Moderation", 22, """{"ActionType":2}""", "chat.moderate", "action", "Clear chat", "")]
    [InlineData("Moderation", 22, """{"ActionType":3,"ModerationReason":"$message"}""", "chat.moderate", "reason", "$message", "moderators and VIPs")]
    [InlineData("Moderation", 22, """{"ActionType":4}""", "chat.moderate", "action", "Unban", "")]
    [InlineData("Moderation", 22, """{"ActionType":5}""", "twitch.addModerator", "user", "%userId%", "")]
    [InlineData("Moderation", 22, """{"ActionType":6}""", "youtube.removeModerator", "user", "%userId%", "")]
    [InlineData("UserLookup", 48, """{"Platform":2,"UsernameOrID":"$username"}""", "twitch.getUserInfo", "user", "%userName%", "")]
    [InlineData("UserLookup", 48, """{"Platform":3,"UsernameOrID":"demo"}""", "youtube.getChannelInfo", "user", "demo", "")]
    [InlineData("UserLookup", 48, """{"Platform":7,"UsernameOrID":"demo"}""", "kick.getUserInfo", "user", "demo", "")]
    [InlineData("UserLookup", 48, """{"Platform":99999,"UsernameOrID":"demo"}""", "core.switch", "input", "%platform%", "")]
    [InlineData("Consumables", 2, """{"ActionType":0,"Amount":"4.8"}""", "points.add", "amount", "4", "")]
    [InlineData("Consumables", 2, """{"ActionType":1,"Amount":"5"}""", "points.spend", "currency", "Stars", "")]
    [InlineData("Consumables", 2, """{"ActionType":2,"Amount":"1"}""", "points.add", "userName", "$targetusername", "")]
    [InlineData("Consumables", 2, """{"ActionType":4,"Amount":"1","UsersMustBePresent":true}""", "points.remove", "onlyIfPresent", "false", "")]
    [InlineData("Consumables", 2, """{"ActionType":2,"Amount":"1","DeductFromUser":true}""", "points.transfer", "toUserName", "$targetusername", "")]
    [InlineData("Consumables", 2, """{"ActionType":2,"Amount":"1","Username":"lee"}""", "points.add", "onlyIfPresent", "true", "short while ago")]
    [InlineData("Consumables", 2, """{"ActionType":2,"Amount":"1","Username":"lee","DeductFromUser":true,"UsersMustBePresent":false}""", "points.transfer", "toUserName", "lee", "")]
    [InlineData("Consumables", 2, """{"ActionType":3,"Amount":"2","UserRoleToApplyTo":800}""", "points.changeMany", "role", "Moderators", "short while ago")]
    [InlineData("Consumables", 2, """{"ActionType":4,"Amount":"3","Username":"lee"}""", "points.remove", "userName", "lee", "short while ago")]
    [InlineData("Consumables", 2, """{"ActionType":5,"Amount":"4"}""", "points.changeMany", "change", "Remove", "short while ago")]
    [InlineData("Consumables", 2, """{"ActionType":6}""", "points.resetAll", "currency", "Stars", "")]
    [InlineData("Consumables", 2, """{"ActionType":7}""", "points.resetUser", "currency", "Stars", "")]
    [InlineData("Sound", 6, """{"ActionType":0,"VolumeScale":37,"FilePath":"x.wav"}""", "audio.playSound", "volume", "37", "")]
    [InlineData("Sound", 6, """{"FilePath":"x.wav"}""", "audio.playSound", "wait", "false", "")]
    [InlineData("Sound", 6, """{"ActionType":1}""", "audio.stopSounds", "tag", "", "")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":0,"Voice":"Local","Text":"$username"}""", "speech.speak", "text", "%userName%", "")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":2,"Voice":"Demo","Text":"hey"}""", "speech.speak", "wait", "false", "voice")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":3,"Voice":"Example:neural","WaitForFinish":true}""", "speech.speak", "wait", "true", "voice")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":4,"Text":"example"}""", "speech.speak", "badWordFilter", "false", "voice")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":10,"Voice":"Demo","Text":"hi"}""", "speech.speak", "text", "hi", "voice")]
    public async Task Local_step_and_report_agree(string kind, int number, string json, string type, string key, string expected, string difference)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, Links>().AddSingleton<IImportAudio>(new Audio()));
        var fields = JsonNode.Parse(json)!.AsObject();
        if (kind == "Consumables") fields["CurrencyID"] = Coins;
        w.AddChat("Local", "local", [Step(kind + "ActionModel", number, fields)]);
        var plan = (await w.ImportAsync()).Plan;
        var action = w.Host.Action("Local");
        Assert.False(action.Enabled);
        var made = TransferReferences.Walk(action.SubActions).First(s => s.Type == type);
        Assert.Equal(expected, made.Parameters[key]);
        if (kind == "UserLookup" && type != "core.switch")
            Assert.Equal(type == "twitch.getUserInfo" ? AfterMiss.NextStep : AfterMiss.EndList, made.AfterMiss);
        if (type is "points.add" or "points.remove" or "points.transfer" or "chat.moderate" or "twitch.addModerator" or "youtube.removeModerator" or "speech.speak")
            Assert.Equal(AfterMiss.NextStep, made.AfterMiss);
        var item = plan.Items.Single(i => i.Name == "Local");
        var report = plan.Report.Items.Single(i => i.Name == "Local");
        Assert.Equal(report.Outcome, item.Outcome);
        Assert.Empty(item.Placeholders);
        // A warning that says nothing new teaches people to skip the ones that matter.
        var differences = report.Reasons.Where(r => r.Outcome == MoveOutcome.Differs).ToArray();
        if (difference.Length > 0) Assert.Contains(difference, Assert.Single(differences).Text);
        else Assert.Empty(differences);
        Assert.Equal(differences.Select(r => r.Text), item.Notes);
        if (kind is "File" or "ExternalProgram" or "Script" or "Input" or "WebRequest" || type == "audio.playSound")
        {
            Assert.Equal(MoveOutcome.NeedsYou, item.Outcome);
            Assert.NotEmpty(StepApproval.Pending(action));
        }
    }

    [Theory]
    [InlineData("StreamingSoftwareActionModel", 18, "Streaming Software", false)]
    [InlineData("VTSPogActionModel", 40, "VTS P.O.G.", false)]
    [InlineData("AitumActionModel", 53, "Aitum Vertical + Multistream", false)]
    [InlineData("MusicPlayerActionModel", 51, "Music Player", false)]
    [InlineData("ChatActionModel", 1, "Give the wheel time", true)]
    public async Task Only_a_name_the_streamer_gave_a_step_is_kept_as_a_note(string kind, int type, string name, bool kept)
    {
        await using var w = new ImportWorld();
        var step = Step(kind, type, kind == "ChatActionModel" ? new() { ["ChatText"] = "hi" } : null);
        step["Name"] = name;
        w.AddChat("Named", "named", [step]);
        await w.ImportAsync();
        var made = Assert.Single(w.Host.Action("Named").SubActions);
        Assert.Equal(kept, TransferReferences.Walk([made]).Any(s => s.Type == "core.comment" && s.Parameters["text"] == name));
        Assert.Equal(kept, made.Type == "core.group");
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

    private static async Task<bool> RunFilesAsync(ImportWorld w, Dictionary<string, object?>? args, params JsonObject[] steps)
    {
        w.AddChat("Files", "files", [.. steps]);
        await w.ImportAsync();
        w.Host.Edit(p => p.Actions.ForEach(a => StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash))));
        return await w.Host.Get<ActionEngine>().RunAsync(w.Host.Action("Files"), args ?? []);
    }

    private static JsonObject FileStep(int mode, string path, string text, string line = "") =>
        Step("FileActionModel", 13, new() { ["ActionType"] = mode, ["FilePath"] = path, ["TransferText"] = text, ["LineIndex"] = line });

    [Fact]
    public async Task Text_added_to_a_file_starts_on_a_new_line_and_a_line_past_the_end_becomes_the_last()
    {
        await using var w = new ImportWorld();
        var path = Path.Combine(w.Host.Folder, "log.txt");
        Assert.True(await RunFilesAsync(w, null, FileStep(1, path, "one"), FileStep(1, path, "two"), FileStep(7, path, "three", "99")));
        Assert.Equal(["one", "two", "three"], await File.ReadAllLinesAsync(path));
    }

    [Fact]
    public async Task A_missing_file_reads_as_empty_and_the_next_steps_run()
    {
        await using var w = new ImportWorld();
        var path = Path.Combine(w.Host.Folder, "new.txt");
        Assert.True(await RunFilesAsync(w, null, FileStep(2, path, "old"), FileStep(0, path, "first")));
        Assert.Equal("first", await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("a?b", "a_b.txt")]
    [InlineData("../out", null)]
    [InlineData("..", null)]
    [InlineData("%PATH%", "%PATH%.txt")]
    public async Task What_a_viewer_types_cannot_leave_the_folder_of_a_file(string typed, string? expected)
    {
        await using var w = new ImportWorld();
        var folder = Path.Combine(w.Host.Folder, "notes");
        var ok = await RunFilesAsync(w, new() { ["input0"] = typed, ["userInput"] = typed }, FileStep(0, folder + (typed == ".." ? "/$arg1text/x.txt" : "/$arg1text.txt"), "note"));
        Assert.Equal(expected is not null, ok);
        Assert.Equal(expected is null ? [] : new[] { expected }, Directory.Exists(folder) ? Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!) : []);
        Assert.Empty(Directory.GetFiles(w.Host.Folder, "*.txt"));
    }

    [Fact]
    public async Task A_path_can_start_with_a_place_that_windows_knows()
    {
        await using var w = new ImportWorld();
        Environment.SetEnvironmentVariable("CUEBOT_TEST_NOTES", w.Host.Folder);
        Assert.True(await RunFilesAsync(w, null, FileStep(0, "%CUEBOT_TEST_NOTES%/here.txt", "yes")));
        Assert.True(File.Exists(Path.Combine(w.Host.Folder, "here.txt")));
    }

    [Theory]
    [InlineData("File", 13, """{"ActionType":0,"FilePath":"/nowhere/new.txt","TransferText":"x"}""", false)]
    [InlineData("File", 13, """{"ActionType":2,"FilePath":"/nowhere/old.txt","TransferText":"x"}""", true)]
    [InlineData("ExternalProgram", 3, """{"FilePath":"notepad"}""", false)]
    [InlineData("ExternalProgram", 3, """{"FilePath":"C:\\nowhere\\tool.exe"}""", true)]
    public async Task Only_a_file_that_has_to_be_there_is_missing(string kind, int number, string json, bool missing)
    {
        await using var w = new ImportWorld();
        w.AddChat("Local", "local", [Step(kind + "ActionModel", number, JsonNode.Parse(json)!.AsObject())]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Equal(missing, plan.Items.Single(i => i.Name == "Local").KeptOff.Any(r => r.Contains("could not find")));
        Assert.Equal(missing, plan.Report.Items.Single(i => i.Name == "Local").Reasons.Any(r => r.Text.Contains("could not find")));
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

    [Fact]
    public async Task The_report_uses_the_same_currency_choices_as_this_plan()
    {
        await using var w = new ImportWorld();
        w.AddChat("Spend", "spend", [Step("ConsumablesActionModel", 2, new() { ["CurrencyID"] = Coins, ["ActionType"] = 1, ["Amount"] = "2" })]);
        var source = await w.ReadAsync();
        var plan = w.Host.Import.Planner.Plan(source);
        Assert.DoesNotContain(plan.Report.Items.Single(i => i.Name == "Spend").Reasons, r => r.Text.Contains("Link this currency"));
        var omit = w.Host.Import.Planner.Plan(source, options: new() { Leave = new HashSet<SourceId> { source.Currencies.Single().Id } });
        Assert.Contains(omit.Report.Items.Single(i => i.Name == "Spend").Reasons, r => r.Text.Contains("Link this currency"));
    }

    [Fact]
    public async Task Missing_currency_never_falls_back_to_default_points()
    {
        await using var w = new ImportWorld();
        w.Source.Json["Currency"] = new JsonObject();
        w.AddChat("Spend", "spend", [Step("ConsumablesActionModel", 2, new() { ["CurrencyID"] = Coins, ["ActionType"] = 1, ["Amount"] = "2" })]);
        var plan = (await w.ImportAsync()).Plan;
        var line = plan.Items.Single(i => i.Name == "Spend");
        Assert.Contains(line.KeptOff, r => r.Contains("currency"));
        Assert.Single(line.Placeholders);
        Assert.Contains(plan.Report.Items.Single(i => i.Name == "Spend").Reasons, r => r.Text.Contains("Link this currency"));
        Assert.DoesNotContain(TransferReferences.Walk(w.Host.Action("Spend").SubActions), s => s.Type.StartsWith("points."));
    }

    [Fact]
    public async Task A_points_expression_rounds_down_after_substitution()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, Links>());
        w.AddChat("Add", "add", [Step("ConsumablesActionModel", 2, new() { ["CurrencyID"] = Coins, ["ActionType"] = 0, ["Amount"] = "$arg1text / 2" })]);
        await w.ImportAsync();
        var action = w.Host.Action("Add");
        var set = TransferReferences.Walk(action.SubActions).Single(s => s.Type == "core.setArgument");
        var context = new ActionRunContext(action, new() { ["input0"] = "5", ["userInput"] = "5" }, w.Host.Get<ActionEngine>(), w.Host.Globals, w.Host.Log, 0);
        var handler = w.Host.Get<IEnumerable<ISubActionHandler>>().Single(h => h.TypeId == set.Type);
        Assert.Equal("2", ActionEngine.ResolveParameters(handler, set, context)["value"]);
    }

    private sealed class Audio : IImportAudio
    {
        public int Reads { get; private set; }
        public Dictionary<string, ImportedVoice> Aliases { get; } = [];
        public ImportVoiceList Voices() => new()
        {
            Local = [new("windows", "Local", "Local", "en-US"), new("windows", "Test", "Test", "en-US")],
            Ready = ["azure", "polly", "ttsmonster"],
        };
        public IReadOnlyList<(string Id, string Name)> Devices()
        {
            Reads++;
            return [("id1", "Output"), ("id2", "Long output name cut at thirty one characters"), ("id3", "Other"), ("id4", "Other")];
        }
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) => Aliases[name] = voice;
    }

    [Fact]
    public async Task Sound_and_speech_share_the_device_list_and_equal_voices_share_one_alias()
    {
        var audio = new Audio();
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(audio));
        w.Source.Json["DefaultAudioOutput"] = "Output";
        JsonObject Say() => Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = 0, ["Text"] = "hi", ["Voice"] = "Test", ["Volume"] = 35, ["Pitch"] = -3, ["Rate"] = 10 });
        w.AddChat("Play", "play", [Say(), Say(), Step("SoundActionModel", 6, new() { ["FilePath"] = "first.wav|second.wav", ["OutputDevice"] = "Long output name cut at thirty one characters"[..31], ["WaitForFinish"] = true }),
            Step("SoundActionModel", 6, new() { ["ActionType"] = 1 })]);
        var plan = w.Host.Import.Planner.Plan(await w.ReadAsync());
        Assert.Equal(1, audio.Reads);
        await w.Host.Import.ApplyAsync(plan);
        var voice = Assert.Single(audio.Aliases);
        // Windows voices had no pitch in the other bot, so a saved one did nothing.
        Assert.Equal(new ImportedVoice("windows", "Test", 35, 10, 0, "id1"), voice.Value with { ImportId = null });
        var steps = TransferReferences.Walk(w.Host.Action("Play").SubActions).ToList();
        Assert.Equal([voice.Key, voice.Key], steps.Where(s => s.Type == "speech.speak").Select(s => s.Parameters["alias"]));
        Assert.Equal(["first.wav", "second.wav"], steps.Where(s => s.Type == "audio.playSound").Select(s => s.Parameters["file"]));
        Assert.All(steps.Where(s => s.Type == "audio.playSound"), s =>
        {
            Assert.Equal("true", s.Parameters["wait"]);
            Assert.Equal("id2", s.Parameters["device"]);
        });
        Assert.Contains(steps, s => s.Type == "speech.skip");
        Assert.Contains(steps, s => s.Type == "speech.clearQueue");
    }

    [Theory]
    [InlineData("TextToSpeech", 10, "ProviderType", 6)]
    [InlineData("TextToSpeech", 10, "ProviderType", 7)]
    [InlineData("Voicemod", 28, "ActionType", 2)]
    [InlineData("Voicemod", 28, "ActionType", 3)]
    [InlineData("Voicemod", 28, "ActionType", 4)]
    [InlineData("Voicemod", 28, "ActionType", 5)]
    [InlineData("Voicemod", 28, "ActionType", 6)]
    [InlineData("Voicemod", 28, "ActionType", 7)]
    [InlineData("Input", 4, "Mouse", 1)]
    [InlineData("Input", 4, "ActionType", 2)]
    [InlineData("Script", 38, "ActionType", 2)]
    [InlineData("Moderation", 22, "ActionType", 7)]
    [InlineData("Moderation", 22, "ActionType", 8)]
    [InlineData("Moderation", 22, "ActionType", 9)]
    [InlineData("Moderation", 22, "ActionType", 10)]
    [InlineData("Moderation", 22, "ActionType", 11)]
    public async Task Unsupported_or_ambiguous_choice_only_makes_a_disabled_note(string kind, int number, string field, int choice)
    {
        var audio = new Audio();
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(audio));
        var settings = new JsonObject { [field] = choice };
        if (field == "Mouse") settings["ActionType"] = 0;
        w.AddChat("Check", "check", [Step(kind + "ActionModel", number, settings)]);
        var plan = (await w.ImportAsync()).Plan;
        var item = plan.Items.Single(i => i.Name == "Check");
        var report = plan.Report.Items.Single(i => i.Name == "Check");
        Assert.Equal(report.Outcome, item.Outcome);
        Assert.True(report.Outcome >= MoveOutcome.NeedsYou);
        Assert.Single(item.Placeholders);
        Assert.False(Assert.Single(w.Host.Action("Check").SubActions).Enabled);
        Assert.Empty(audio.Aliases);
    }

    [Theory]
    [InlineData("Sound", 6, """{"ActionType":0,"FilePath":"https://example.invalid/sample.wav"}""", "web address")]
    [InlineData("Sound", 6, """{"ActionType":0,"FilePath":"file.wav","VolumeScale":101}""", "volume")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":0,"SSML":true}""", "plain text")]
    [InlineData("TextToSpeech", 10, """{"ProviderType":0,"Voice":"__ANY_RANDOM_VOICE__"}""", "random")]
    public async Task Audio_settings_that_cannot_be_kept_get_the_same_explanation(string kind, int number, string json, string reason)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()));
        w.AddChat("Audio", "audio", [Step(kind + "ActionModel", number, JsonNode.Parse(json)!.AsObject())]);
        var plan = (await w.ImportAsync()).Plan;
        var note = Assert.Single(plan.Items.Single(i => i.Name == "Audio").Placeholders);
        var report = plan.Report.Items.Single(i => i.Name == "Audio");
        Assert.Contains(report.Reasons, r => r.Text.Contains(reason) && note.Contains(r.Text));
    }

    [Fact]
    public async Task Two_devices_with_the_same_name_need_a_choice()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()));
        w.AddChat("Audio", "audio", [Step("SoundActionModel", 6, new() { ["FilePath"] = "file.wav", ["OutputDevice"] = "Other" })]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Contains(plan.Items.Single(i => i.Name == "Audio").KeptOff, r => r.Contains("one device"));
        Assert.Equal("", Assert.Single(w.Host.Action("Audio").SubActions).Parameters["device"]);
    }

    [Theory]
    [InlineData("InventoryID", Bag)]
    [InlineData("StreamPassID", Pass)]
    public async Task Inventory_and_pass_are_never_treated_as_currency(string field, string id)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, Links>());
        w.AddChat("Item", "item", [Step("ConsumablesActionModel", 2, new() { [field] = id, ["ActionType"] = 0, ["Amount"] = "1" })]);
        var plan = (await w.ImportAsync()).Plan;
        var item = plan.Items.Single(i => i.Name == "Item");
        Assert.Single(item.Placeholders);
        Assert.Equal(plan.Report.Items.Single(i => i.Name == "Item").Outcome, item.Outcome);
        Assert.Equal(MoveOutcome.StaysOff, item.Outcome);
        Assert.Equal("core.comment", Assert.Single(w.Host.Action("Item").SubActions).Type);
    }

    [Fact]
    public async Task A_custom_label_is_a_literal_note_and_cannot_win_a_random_pick()
    {
        await using var w = new ImportWorld();
        var named = Step("ChatActionModel", 1, new() { ["Name"] = "Greeting $note", ["ChatText"] = "Hello!" });
        w.AddChat("Notes", "notes", [Step("RandomActionModel", 37, new() { ["Amount"] = "1", ["Actions"] = new JsonArray(named) })]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Empty(plan.Items.Single(i => i.Name == "Notes").KeptOff);
        var pick = Assert.Single(w.Host.Action("Notes").SubActions);
        var chain = Assert.Single(pick.Branches["Steps"]).Branches["Steps"];
        Assert.Equal(["core.comment", "chat.send"], chain.Select(s => s.Type));
        Assert.False(chain[0].Enabled);
        Assert.Equal("Greeting $note", chain[0].Parameters["text"]);
        Assert.True(chain[1].Enabled);
    }
}
