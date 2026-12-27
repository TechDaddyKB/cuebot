using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Imported speech steps get a voice, chosen from made-up voice lists. Nothing is spoken.</summary>
public sealed class ImportSpeechTests
{
    private sealed class Audio(ImportVoiceList voices) : IImportAudio
    {
        public Dictionary<string, ImportedVoice> Aliases { get; } = [];
        public ImportVoiceList Voices() => voices;
        public IReadOnlyList<(string Id, string Name)> Devices() => [("id1", "Output")];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) => Aliases[name] = voice;
    }

    private static ImportSpeechVoice Voice(string engine, string id, string language, string gender = "", bool usual = false) =>
        new(engine, id, id, language, gender, usual);

    private static ImportVoiceList System(string system) => new()
    {
        Local = system switch
        {
            "windows" =>
            [
                Voice("windows", "Microsoft David Desktop", "en-US", "Male", usual: true), Voice("windows", "Microsoft Zira Desktop", "en-US", "Female"),
                Voice("windows", "Microsoft Hazel Desktop", "en-GB", "Female"), Voice("windows", "Microsoft Maria Desktop", "pt-BR", "Female"),
                Voice("windows", "Microsoft Huihui Desktop", "zh-CN", "Female"),
            ],
            "linux" =>
            [
                Voice("espeak", "en-gb", "en-gb", "Male", usual: true), Voice("espeak", "en-gb+f3", "en-gb", "Female"), Voice("espeak", "en-us", "en-us", "Male"),
                Voice("espeak", "en-us+f3", "en-us", "Female"), Voice("espeak", "pt-br", "pt-br", "Male"), Voice("espeak", "pt-br+f3", "pt-br", "Female"),
                Voice("espeak", "cmn", "cmn", "Male"), Voice("espeak", "cmn+f3", "cmn", "Female"),
            ],
            "macos" =>
            [
                Voice("kokoro", "k#af_bella", "en-US", "Female"), Voice("kokoro", "k#am_adam", "en-US", "Male"), Voice("kokoro", "k#bf_emma", "en-GB", "Female"),
                Voice("kokoro", "k#pf_dora", "pt-BR", "Female"), Voice("espeak", "en-gb", "en-gb", "Male", usual: true), Voice("espeak", "cmn+f3", "cmn", "Female"),
            ],
            _ => [],
        },
    };

    private static JsonObject Speak(int service, string voice, JsonObject? more = null)
    {
        var fields = more ?? [];
        fields["ProviderType"] = service;
        fields["Voice"] = voice;
        fields["Text"] = "hello";
        return Step("TextToSpeechActionModel", 10, fields);
    }

    private static ImportWorld World(Audio audio) => new(s => s.AddSingleton<IImportAudio>(audio));

    private static async Task<(ProfileImportPlan Plan, Audio Audio, ImportWorld World)> ImportAsync(ImportVoiceList voices, SpeechChoices? choices = null,
        params JsonObject[] steps)
    {
        var audio = new Audio(voices);
        var w = World(audio);
        w.AddChat("Say", "say", [.. steps]);
        var plan = (await w.ImportAsync(new ProfileImportOptions { Speech = choices ?? new() })).Plan;
        return (plan, audio, w);
    }

    private static List<SubActionDefinition> Spoken(ImportWorld w) =>
        [.. TransferReferences.Walk(w.Host.Action("Say").SubActions).Where(s => s.Type == "speech.speak")];

    [Fact]
    public async Task A_missing_provider_uses_the_browser_default_but_a_damaged_one_is_never_guessed()
    {
        var normal = Speak(1, "UK English Female");
        normal.Remove("ProviderType");
        var broken = Speak(1, "US English Male");
        broken["ProviderType"] = "broken";
        var (plan, audio, w) = await ImportAsync(System("linux"), steps: [normal, broken]);
        await using var _ = w;
        Assert.Equal("en-gb+f3", Assert.Single(audio.Aliases).Value.Voice);
        Assert.Single(plan.Items.Single(i => i.Name == "Say").Placeholders);
    }

    [Fact]
    public async Task A_local_voice_and_a_paid_voice_with_the_same_display_name_stay_separate()
    {
        var (plan, audio, w) = await ImportAsync(System("linux") with { Ready = ["polly"] },
            steps: [Speak(3, "Joanna"), Speak(1, "Polly Joanna")]);
        await using var _ = w;
        Assert.Equal(2, plan.Report.Voices.Count);
        Assert.Equal(["polly", "espeak"], Spoken(w).Select(s => audio.Aliases[s.Parameters["alias"]].Engine));
    }

    [Fact]
    public async Task A_previous_report_cannot_promise_a_voice_that_is_missing_now()
    {
        var audio = new Audio(ImportVoiceList.Empty);
        await using var w = World(audio);
        w.AddChat("Say", "say", [Speak(1, "UK English Female")]);
        var source = await w.ReadAsync();
        var old = MoveReportBuilder.Build(source, voices: System("linux"));
        var plan = w.Host.Import.Planner.Plan(source, old);
        Assert.Null(Assert.Single(plan.Report.Voices).Sample);
        Assert.Single(plan.Items.Single(i => i.Name == "Say").Placeholders);
    }

    [Fact]
    public async Task An_unknown_engine_and_online_Windows_voices_are_not_local_replacements()
    {
        var voices = new ImportVoiceList { Local = [Voice("new-service", "remote", "en-US"), Voice("windows", "Microsoft Ana Online (Natural)", "en-US")] };
        var (plan, audio, w) = await ImportAsync(voices, steps: Speak(1, "US English Male"));
        await using var _ = w;
        Assert.Empty(audio.Aliases);
        Assert.Null(plan.Report.Voices.Single().Sample);
    }

    [Fact]
    public async Task A_known_Google_Journey_voice_is_not_an_obsolete_service()
    {
        var (plan, audio, w) = await ImportAsync(System("linux"), steps: Speak(7, "en-US-Journey-D"));
        await using var _ = w;
        Assert.Equal("google", Assert.Single(audio.Aliases).Value.Engine);
        Assert.Contains(plan.Report.Tasks, t => t.Kind == MoveTaskKind.EnterKey);
    }

    [Fact]
    public async Task A_Windows_default_is_pinned_to_the_local_voice_and_needs_no_generic_warning()
    {
        var (plan, audio, w) = await ImportAsync(System("windows"), steps: Speak(0, ""));
        await using var _ = w;
        Assert.Equal("Microsoft David Desktop", Assert.Single(audio.Aliases).Value.Voice);
        Assert.DoesNotContain(plan.Report.Items.Single(i => i.Name == "Say").Reasons, r => r.Text.Contains("Check the voice"));
    }

    [Fact]
    public async Task A_missing_speech_output_is_explained_in_the_report_and_the_plan()
    {
        var voices = System("windows");
        var (plan, _, w) = await ImportAsync(voices, steps: Speak(0, "Microsoft Zira Desktop", new() { ["OutputDevice"] = "Old monitor" }));
        await using var _2 = w;
        var item = plan.Items.Single(i => i.Name == "Say");
        var reason = Assert.Single(item.KeptOff, r => r.Contains("output"));
        Assert.Contains(item.Reasons, r => r.Text == reason);
        Assert.Equal(MoveOutcome.NeedsYou, item.Outcome);
    }

    [Theory]
    // The browser voice service, the other bot's normal one.
    [InlineData("windows", 1, "UK English Female", "Microsoft Hazel Desktop")]
    [InlineData("linux", 1, "UK English Female", "en-gb+f3")]
    [InlineData("macos", 1, "UK English Female", "k#bf_emma")]
    [InlineData("windows", 1, "Brazilian Portuguese Female", "Microsoft Maria Desktop")]
    [InlineData("linux", 1, "Brazilian Portuguese Male", "pt-br")]
    [InlineData("macos", 1, "Brazilian Portuguese Female", "k#pf_dora")]
    [InlineData("windows", 1, "Chinese Female", "Microsoft Huihui Desktop")]
    [InlineData("linux", 1, "Chinese Female", "cmn+f3")]
    [InlineData("macos", 1, "Chinese Female", "cmn+f3")]
    [InlineData("windows", 1, "US English Male", "Microsoft David Desktop")]
    [InlineData("linux", 1, "", "en-gb")]
    [InlineData("windows", 1, "", "Microsoft David Desktop")]
    // Edge, Azure names and Google names carry their language.
    [InlineData("linux", 6, "pt-BR-FranciscaNeural", "pt-br+f3")]
    [InlineData("windows", 6, "zh-CN-XiaoxiaoNeural", "Microsoft Huihui Desktop")]
    [InlineData("macos", 6, "en-US-GuyNeural", "k#am_adam")]
    [InlineData("linux", 6, "zh-TW-HsiaoChenNeural", "cmn+f3")]
    // TikTok and Windows voices that are not here.
    [InlineData("linux", 5, "en_us_001", "en-us+f3")]
    [InlineData("windows", 5, "br_003", "Microsoft Maria Desktop")]
    [InlineData("linux", 0, "Microsoft Zira Desktop", "en-us+f3")]
    [InlineData("windows", 0, "Microsoft Zira Desktop", "Microsoft Zira Desktop")]
    [InlineData("windows", 0, "Microsoft Susan Desktop", "Microsoft Hazel Desktop")]
    public async Task A_voice_of_this_computer_takes_over_by_language_then_gender(string system, int service, string voice, string expected)
    {
        var (plan, audio, w) = await ImportAsync(System(system), steps: Speak(service, voice));
        await using var _ = w;
        var alias = Assert.Single(audio.Aliases);
        Assert.Equal(expected, alias.Value.Voice);
        Assert.Equal(alias.Key, Assert.Single(Spoken(w)).Parameters["alias"]);
        var line = Assert.Single(plan.Report.Voices);
        Assert.Equal((alias.Key, 1L), (line.Alias, line.Steps));
        Assert.Equal(expected, line.Sample!.Voice);
        Assert.Contains(expected == voice ? "the same Windows voice" : expected, line.Speaks);
        Assert.Equal(plan.Report.Items.Single(i => i.Name == "Say").Outcome, plan.Items.Single(i => i.Name == "Say").Outcome);
    }

    [Theory]
    [InlineData(0, """{"Rate":-10,"Volume":40}""", -10, 0, 40)]
    [InlineData(0, """{"Rate":11,"Pitch":5}""", 10, 0, 100)]
    [InlineData(1, """{"Rate":115,"Pitch":100}""", 2, 0, 100)]
    [InlineData(6, """{"Rate":15,"Pitch":-3}""", 2, -1, 100)]
    [InlineData(7, """{"Rate":145,"Pitch":3}""", 5, 2, 100)]
    [InlineData(1, """{"Rate":"1,5","Pitch":true,"Volume":-30}""", 0, 0, 0)]
    [InlineData(1, """{"Rate":100,"Pitch":100}""", 0, 0, 100)]
    [InlineData(1, """{"Rate":150,"Pitch":200}""", 5, 10, 100)]
    [InlineData(1, """{"Rate":50,"Pitch":0}""", -10, -10, 100)]
    [InlineData(6, """{"Rate":50,"Pitch":-50}""", 5, -10, 100)]
    [InlineData(6, """{"Rate":-25,"Pitch":25}""", -5, 5, 100)]
    [InlineData(7, """{"Rate":200,"Pitch":20}""", 10, 10, 100)]
    [InlineData(7, """{"Rate":25,"Pitch":-7}""", -10, -4, 100)]
    [InlineData(5, """{"Rate":7,"Pitch":7,"Volume":150}""", 0, 0, 100)]
    public async Task Speed_pitch_and_volume_move_to_Cuebots_scales(int service, string settings, int rate, int pitch, int volume)
    {
        var voice = service switch { 6 => "en-US-AriaNeural", 7 => "en-US-Wavenet-A", _ => "" };
        var (_, audio, w) = await ImportAsync(System("windows"), steps: Speak(service, voice, JsonNode.Parse(settings)!.AsObject()));
        await using var _2 = w;
        var alias = Assert.Single(audio.Aliases).Value;
        Assert.Equal((rate, pitch, volume), (alias.Rate, alias.Pitch, alias.Volume));
    }

    [Fact]
    public async Task A_value_that_had_to_be_limited_is_named()
    {
        var (plan, _, w) = await ImportAsync(System("windows"), steps: Speak(0, "", new() { ["Rate"] = 14 }));
        await using var _2 = w;
        Assert.Contains(plan.Report.Voices.Single().Notes, n => n.Contains("speed") && n.Contains("10"));
        Assert.Contains(plan.Report.Items.Single(i => i.Name == "Say").Reasons, r => r.Text.Contains("speed"));
    }

    [Fact]
    public async Task Steps_with_one_source_voice_share_an_alias_and_keep_their_own_settings()
    {
        var (plan, audio, w) = await ImportAsync(System("windows"), steps:
            [Speak(1, "UK English Female"), Speak(1, "UK English Female", new() { ["Rate"] = 150, ["Volume"] = 30 }), Speak(1, "US English Male")]);
        await using var _ = w;
        Assert.Equal(["Imported UK English Female", "Imported US English Male"], audio.Aliases.Keys.Order(StringComparer.Ordinal));
        var steps = Spoken(w);
        Assert.False(steps[0].Parameters.ContainsKey("rate"));
        Assert.Equal(("5", "30"), (steps[1].Parameters["rate"], steps[1].Parameters["volume"]));
        Assert.Equal([2L, 1L], plan.Report.Voices.Select(v => v.Steps));
    }

    // 6 and 7 meant other services before the other bot's version 1.6.
    [Theory]
    [InlineData(6, "en-US-AriaNeural", "Edge", true)]
    [InlineData(6, "Narrator voice", "Uberduck", false)]
    [InlineData(7, "en-US-Wavenet-A", "Google", true)]
    [InlineData(7, "Rachel", "ElevenLabs", false)]
    [InlineData(8, "Narrator voice", "Uberduck", false)]
    [InlineData(9, "Rachel", "ElevenLabs", false)]
    public async Task The_voice_name_settles_a_number_that_had_two_meanings(int number, string voice, string service, bool runs)
    {
        var (plan, audio, w) = await ImportAsync(System("windows"), steps: Speak(number, voice));
        await using var _ = w;
        Assert.DoesNotContain(plan.Report.Tasks, t => t.Kind == MoveTaskKind.Question);
        Assert.StartsWith("Imported " + service, Assert.Single(audio.Aliases).Key, StringComparison.Ordinal);
        Assert.Equal(runs, Assert.Single(Spoken(w)).Enabled);
        if (!runs) Assert.DoesNotContain(plan.Report.Tasks, t => t.Kind == MoveTaskKind.EnterKey);
    }

    [Fact]
    public async Task An_unsettled_number_is_asked_once_for_all_steps_and_the_answer_is_followed()
    {
        var audio = new Audio(System("windows"));
        await using var w = World(audio);
        w.AddChat("Say", "say", [Speak(6, ""), Speak(6, "")]);
        w.AddChat("Again", "again", [Speak(6, "")]);
        var source = await w.ReadAsync();

        var asked = w.Host.Import.Planner.Plan(source);
        var question = Assert.Single(asked.Report.Tasks, t => t.Kind == MoveTaskKind.Question);
        Assert.Contains("Uberduck", question.Text);
        Assert.Contains("Edge", question.Text);
        Assert.Equal(2, question.Items.Count);
        Assert.Empty(audio.Aliases);

        var answered = w.Host.Import.Planner.Plan(source, asked.Report, new ProfileImportOptions { Speech = new(Meanings: new Dictionary<long, string> { [6] = "EdgeTTS" }) });
        Assert.DoesNotContain(answered.Report.Tasks, t => t.Kind == MoveTaskKind.Question);
        await w.Host.Import.ApplyAsync(answered);
        Assert.StartsWith("Imported Edge", Assert.Single(audio.Aliases).Key, StringComparison.Ordinal);
        Assert.Equal(3, answered.Report.Voices.Single().Steps);
    }

    [Theory]
    [InlineData(2, "Demo", "ttsmonster", "TTS Monster")]
    [InlineData(10, "Demo", "ttsmonster", "TTS Monster")]
    [InlineData(3, "Joanna:neural", "polly", "Amazon Polly")]
    [InlineData(4, "en-US-AriaNeural", "azure", "Azure Speech")]
    [InlineData(7, "en-US-Wavenet-A", "google", "Google Cloud")]
    public async Task A_voice_with_an_account_waits_for_the_key_unless_the_streamer_accepts_a_local_one(int number, string voice, string engine, string title)
    {
        var (refused, without, first) = await ImportAsync(System("windows"), steps: Speak(number, voice));
        await using var _ = first;
        Assert.Equal((engine, voice, ""), (without.Aliases.Single().Value.Engine, without.Aliases.Single().Value.Voice, without.Aliases.Single().Value.StandInEngine));
        Assert.Contains(refused.Items.Single(i => i.Name == "Say").KeptOff, t => t.Contains(title) && t.Contains("key"));
        Assert.Contains(refused.Report.Tasks, t => t.Kind == MoveTaskKind.EnterKey && t.Text.Contains(title));

        var (_, agreed, second) = await ImportAsync(System("windows"), new SpeechChoices(LocalUntilKey: true), Speak(number, voice));
        await using var _2 = second;
        var alias = agreed.Aliases.Single().Value;
        Assert.Equal((engine, voice, "windows"), (alias.Engine, alias.Voice, alias.StandInEngine));

        var (ready, entered, third) = await ImportAsync(System("windows") with { Ready = [engine] }, new SpeechChoices(LocalUntilKey: true), Speak(number, voice));
        await using var _3 = third;
        Assert.Equal("", entered.Aliases.Single().Value.StandInEngine);
        Assert.DoesNotContain(ready.Report.Tasks, t => t.Kind == MoveTaskKind.EnterKey);
    }

    [Theory]
    [InlineData("linux", "cmn-CN-Wavenet-A", "cmn")]
    [InlineData("windows", "cmn-CN-Chirp3-HD-Kore", "Microsoft Huihui Desktop")]
    [InlineData("linux", "pt-BR-Chirp3-HD-Kore", "pt-br+f3")]
    public async Task The_stand_in_follows_the_language_of_the_account_voice(string system, string voice, string expected)
    {
        var (_, audio, w) = await ImportAsync(System(system), new SpeechChoices(LocalUntilKey: true), Speak(7, voice));
        await using var _2 = w;
        Assert.Equal(expected, audio.Aliases.Single().Value.StandInVoice);
    }

    [Fact]
    public async Task No_service_with_an_account_is_ever_picked_instead()
    {
        var voices = System("") with { Local = [Voice("openai", "alloy", "en-US"), Voice("polly", "Joanna", "en-US", "Female")], Ready = ["openai", "polly"] };
        var (plan, audio, w) = await ImportAsync(voices, steps: Speak(1, "US English Female"));
        await using var _ = w;
        Assert.Empty(audio.Aliases);
        Assert.Contains(plan.Report.Voices.Single().Notes, n => n.Contains("no voice") && n.Contains("Audio > Text to Speech > Engines"));
    }

    [Fact]
    public async Task Without_any_voice_the_step_stays_off_and_the_download_is_offered_with_its_size()
    {
        var voices = System("") with { Downloads = [new("the Kokoro voices", ["en-US", "pt-BR"], 190), new("the Piper voice zh_CN-x", ["zh_CN"], 120)] };
        var (plan, audio, w) = await ImportAsync(voices, steps: Speak(1, "Chinese Female"));
        await using var _ = w;
        Assert.Empty(audio.Aliases);
        Assert.False(Assert.Single(w.Host.Action("Say").SubActions).Enabled);
        var text = Assert.Single(plan.Items.Single(i => i.Name == "Say").Placeholders);
        Assert.Contains("the Piper voice zh_CN-x (about 120 MB)", text);
        Assert.Equal("", plan.Report.Voices.Single().Alias);
    }

    [Fact]
    public async Task A_better_voice_is_offered_when_only_the_plain_one_is_here()
    {
        var voices = System("linux") with { Downloads = [new("the Kokoro voices", ["en-US"], 190)] };
        var (plan, _, w) = await ImportAsync(voices, steps: Speak(1, "US English Female"));
        await using var _2 = w;
        Assert.Contains(plan.Report.Voices.Single().Notes, n => n.Contains("Audio > Text to Speech > Engines") && n.Contains("about 190 MB") && n.Contains("never downloads"));
    }

    [Fact]
    public async Task A_step_no_voice_can_help_promises_none()
    {
        var (plan, audio, w) = await ImportAsync(System("windows"), steps: Speak(1, "__ANY_RANDOM_VOICE__"));
        await using var _ = w;
        Assert.Empty(audio.Aliases);
        var reasons = plan.Report.Items.Single(i => i.Name == "Say").Reasons;
        Assert.Contains(reasons, r => r.Text.Contains("random"));
        Assert.DoesNotContain(reasons, r => r.Text.Contains("a voice on your computer"));
    }

    [Fact]
    public async Task The_saved_report_lists_each_voice_and_the_anonymous_summary_does_not()
    {
        var (plan, _, w) = await ImportAsync(System("windows"), steps: [Speak(1, "UK English Female"), Speak(1, "UK English Female")]);
        await using var _2 = w;
        foreach (var text in new[] { MoveReportText.Text(plan.Report), MoveReportText.Html(plan.Report) })
        {
            Assert.Contains("UK English Female", text);
            Assert.Contains("2 steps", text);
            Assert.Contains("Microsoft Hazel Desktop", text);
        }
        Assert.DoesNotContain("UK English", MoveReportText.Anonymous(plan.Report));
    }
}
