using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Speech.Tests.Fakes;
using Cuebot.Tests.Transfer.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cuebot.Speech.Tests;

/// <summary>Speech steps of another bot brought over with the real voice aliases, over fake engines. Nothing is heard.</summary>
public sealed class ProfileImportSpeechTests : IAsyncLifetime
{
    private readonly SourceFixture _source = new();
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly FakeTtsEngine _espeak = new("espeak") { IsLocal = true, VoiceInfos = [new("en-us", "English", "en-us")] };
    private readonly FakeAudioPlayer _player = new();
    private ServiceProvider _services = null!;
    private readonly List<IDisposable> _read = [];

    private ProfileImportService Import => _services.GetRequiredService<ProfileImportService>();
    private SpeechSettings Settings => _services.GetRequiredService<JsonFile<SpeechSettings>>().Value;

    public Task InitializeAsync()
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_folder.FullName)).AddSpeech();
        services.RemoveAll<ITtsEngine>();
        services.RemoveAll<IAudioInput>();
        services.AddSingleton<ITtsEngine>(_espeak);
        services.AddSingleton<IAudioPlayer>(_player);
        _services = services.BuildServiceProvider();
        Add("!say", "UK English Female");
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var profile in _read) profile.Dispose();
        await _services.DisposeAsync();
        _source.Dispose();
        _folder.Delete(true);
    }

    private void Add(string name, string voice) => _source.AddCommand("ChatCommandModel", 1,
        new JsonObject { ["Name"] = name, ["IncludeExclamation"] = true, ["Triggers"] = new JsonArray(name.TrimStart('!')) },
        [SourceFixture.Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = 1, ["Voice"] = voice, ["Text"] = "hello" })]);

    private async Task<ProfileImportPlan> PlanAsync()
    {
        var profile = await _source.ReadAsync();
        _read.Add(profile);
        return Import.Planner.Plan(profile);
    }

    private async Task<ProfileImportPlan> ImportAsync()
    {
        var plan = await PlanAsync();
        await Import.ApplyAsync(plan);
        return plan;
    }

    private VoiceAlias Alias => Assert.Single(Settings.Aliases);

    [Fact]
    public async Task A_second_import_keeps_the_voice_that_was_picked_even_when_a_better_one_is_there_now()
    {
        await ImportAsync();
        Assert.Equal(("Imported UK English Female", "espeak", "en-us+f3"), (Alias.Name, Alias.EngineId, Alias.VoiceId));

        _espeak.VoiceInfos = [new("en-us", "English", "en-us"), new("en-gb", "British", "en-gb")];
        var again = await PlanAsync();
        Assert.Equal(ProfileImportStatus.Unchanged, again.Items.Single(i => i.Name == Alias.Name).Status);
        await Import.ApplyAsync(again);
        Assert.Equal("en-us+f3", Alias.VoiceId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_voice_alias_the_streamer_changed_stays_as_they_made_it(bool anotherVoice)
    {
        await ImportAsync();
        if (anotherVoice) Alias.VoiceId = "en-us";
        else Alias.Rate = 4;

        await ImportAsync();
        Assert.Equal(anotherVoice ? ("en-us", 0) : ("en-us+f3", 4), (Alias.VoiceId, Alias.Rate));
    }

    [Fact]
    public async Task Undo_takes_the_voice_alias_away_again()
    {
        Settings.Aliases.Add(new VoiceAlias { Name = "Own", EngineId = "espeak", VoiceId = "en-us" });
        await ImportAsync();
        Assert.Equal(2, Settings.Aliases.Count);

        await Import.UndoAsync();
        Assert.Equal("Own", Alias.Name);
    }

    [Fact]
    public async Task The_voice_list_of_eSpeak_has_a_woman_beside_each_voice()
    {
        var voices = _services.GetRequiredService<IImportAudio>().Voices();
        Assert.Equal([("en-us", "Male"), ("en-us+f3", "Female")], voices.Local.Select(v => (v.Id, v.Gender)));
        Assert.Empty(voices.Ready);
        Assert.Empty(voices.Downloads);

        await _services.GetRequiredService<SpeechService>().StartAsync();
        await _services.GetRequiredService<IImportAudio>().ListenAsync(new("espeak", "en-us+f3", 100, 2, 0, ""), default);
        Assert.Equal(("en-us+f3", 2), (_espeak.History.Single().VoiceId, _espeak.History.Single().Rate));
    }

    [Theory]
    [InlineData("kokoro", "kokoro-multi#af_bella", null, "en-US", "Female")]
    [InlineData("kokoro", "kokoro-multi#pm_alex", null, "pt-BR", "Male")]
    [InlineData("kitten", "kitten-nano#expr-voice-2-f", "en_US", "en_US", "Female")]
    [InlineData("kitten", "kitten-nano#expr-voice-2-m", "en_US", "en_US", "Male")]
    [InlineData("matcha", "matcha-icefall-en_US-ljspeech", "en_US", "en_US", "Female")]
    [InlineData("piper", "en_US-lessac-medium", "en_US", "en_US", "")]
    public void The_voice_names_of_the_downloaded_engines_say_language_and_gender(string engine, string id, string? language, string expected, string gender)
    {
        var voice = Assert.Single(ProfileAudio.Describe(new FakeTtsEngine(engine), [new(id, id, language)], ""));
        Assert.Equal((expected, gender), (voice.Language, voice.Gender));
    }

    [Fact]
    public void The_Windows_default_voice_is_marked()
    {
        var voices = ProfileAudio.Describe(new FakeTtsEngine("windows"),
            [new("Microsoft Zira Desktop", "Zira", "en-US") { Gender = "Female" }, new("Microsoft David Desktop", "David", "en-US") { Gender = "Male" }],
            "Microsoft David Desktop").ToArray();
        Assert.Equal([false, true], voices.Select(v => v.SystemDefault));
        Assert.Equal(["Female", "Male"], voices.Select(v => v.Gender));
    }

    [Fact]
    public void A_stand_in_speaks_until_the_voice_with_the_key_can()
    {
        var alias = new VoiceAlias { Name = "Cloud", EngineId = "polly", VoiceId = "Joanna", Rate = 3, Volume = 60, StandIn = new() { EngineId = "espeak", VoiceId = "en-us" } };
        var without = new VoiceResolver([new FakeTtsEngine("polly", available: false), _espeak]).Resolve(alias);
        Assert.Equal(("espeak", "en-us", 3, 60), (without.Engine.Id, without.VoiceId, without.Rate, without.Volume));

        var with = new VoiceResolver([new FakeTtsEngine("polly"), _espeak]).Resolve(alias);
        Assert.Equal(("polly", "Joanna"), (with.Engine.Id, with.VoiceId));

        // A cloud engine never stands in.
        alias.StandIn = new() { EngineId = "openai", VoiceId = "alloy" };
        Assert.Throws<InvalidOperationException>(() => new VoiceResolver([new FakeTtsEngine("polly", available: false), new FakeTtsEngine("openai")]).Resolve(alias));
    }

    [Fact]
    public async Task An_imported_alias_never_becomes_the_default_voice_by_itself()
    {
        var resolver = new VoiceResolver([_espeak]);
        var imported = new VoiceAlias { Name = "Imported", EngineId = "espeak", VoiceId = "en-us+f3", Imported = true };
        Assert.Equal("en-us", (await resolver.ResolveAsync(null, [imported], default)).VoiceId);
        Assert.Equal("Own", (await resolver.ResolveAsync(null, [imported, new() { Name = "Own", EngineId = "espeak", VoiceId = "x" }], default)).AliasName);
        Assert.Equal("Imported", (await resolver.ResolveAsync(null, [imported], default, "imported")).AliasName);
    }

    [Fact]
    public void Aliases_made_by_hand_are_saved_as_before()
    {
        var json = JsonSerializer.Serialize(new VoiceAlias { Name = "Own" }, Json.Options);
        Assert.DoesNotContain("standIn", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("imported", json, StringComparison.OrdinalIgnoreCase);
    }
}
