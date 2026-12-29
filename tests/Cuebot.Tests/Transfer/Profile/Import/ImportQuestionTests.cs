using System.Text.Json.Nodes;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;
using Cuebot.Core.Users.WatchTime;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What an import asks, only when the source needs it, and what the answers do.</summary>
public sealed class ImportQuestionTests
{
    private sealed class Audio : IImportAudio
    {
        public ImportVoiceList List { get; set; } = new() { Local = [new("espeak", "en-gb", "British", "en-gb", "Male", true), new("espeak", "en-us", "American", "en-us", "Male", false)] };
        public ImportVoiceList Voices() => List;
        public IReadOnlyList<(string Id, string Name)> Devices() => [];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
    }

    private static JsonObject Speak(int service, string voice) =>
        Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = service, ["Voice"] = voice, ["Text"] = "hello" });

    private static async Task<ProfileImportPlan> PlanAsync(ImportWorld w, ProfileImportOptions? options = null) =>
        w.Host.Import.Planner.Plan(await w.ReadAsync(), options: options);

    [Fact]
    public async Task A_simple_source_asks_nothing()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()));
        w.AddChat("Hello", "hello", [Say("Welcome")]);
        var q = (await PlanAsync(w)).Questions;
        Assert.Empty(q.VoicesWithoutKey);
        Assert.Empty(q.UnclearSpeech);
        Assert.Equal((0, 0, 0, ImportSourceAge.Newer), (q.ViewerNotes, q.UnclearQuoteDates, q.CounterFiles, q.Age));
    }

    [Fact]
    public async Task Everything_unclear_is_asked_once_and_still_known_after_the_answer()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()));
        w.AddChat("Say", "say", [Speak(3, "Joanna"), Speak(3, "Matthew"), Speak(6, ""), Speak(6, "")]);
        w.Source.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 1, ["SaveToFile"] = true } };
        w.Source.Quotes.Add((1, "Never again", null, "03/04/2024 10:00:00 +00:00"));
        w.Source.AddViewer("1", "ada", 5, new() { ["Notes"] = "nice" });
        var source = await w.ReadAsync();
        var plan = w.Host.Import.Planner.Plan(source);
        Check(plan.Questions);
        var unclear = Assert.Single(plan.Questions.UnclearSpeech);
        Assert.Equal((6L, 2), (unclear.Number, unclear.Steps));
        Assert.Equal(["Edge voices", "Uberduck"], unclear.Meanings.Select(m => m.Title).Order());

        // The page closes the source after the first plan.
        source.Dispose();
        var answers = new ProfileImportOptions
        {
            Speech = new(true, new Dictionary<long, string> { [6] = unclear.Meanings[0].Value }),
            LeaveViewerNotes = true, QuoteDates = SourceDateOrder.DayFirst,
        };
        var again = await w.Host.Import.Planner.PlanAgainAsync(plan, answers);
        Check(again.Questions);
        Assert.Single(again.Questions.UnclearSpeech);
        Assert.NotEqual(plan.Signature, again.Signature);
        await w.Host.Import.ApplyAsync(again);
        Assert.Equal(new DateTime(2024, 4, 3), w.Host.Get<QuoteStore>().Get(1)!.CreatedAt.Date);
        Assert.Null(w.Host.Get<Cuebot.Core.Users.ViewerNotes>().Get("twitch", "1"));

        static void Check(ImportQuestions q)
        {
            Assert.Single(q.VoicesWithoutKey);
            Assert.NotEmpty(q.LocalVoice);
            Assert.Equal((1, 1, 1), (q.ViewerNotes, q.UnclearQuoteDates, q.CounterFiles));
            Assert.Equal("03/04/2024 10:00:00 +00:00", q.QuoteDateSample);
        }
    }

    [Fact]
    public async Task An_older_backup_needs_a_yes_and_never_replaces_an_edit()
    {
        await using var w = new ImportWorld();
        var ids = new[] { w.AddChat("Hello", "hello", [Say("New")]), w.AddChat("Other", "other", [Say("New")]) };
        using (var newer = await Backup(20)) await w.Host.ImportAsync(newer);
        w.Host.Edit(p => p.Actions.Single(a => a.Name == "Other").Group = "Edited");
        foreach (var id in ids) w.Change(id, c => c["Actions"] = new JsonArray(Say("Old")));
        using var old = await Backup(10);
        var plan = w.Host.Import.Planner.Plan(old);
        Assert.Equal((ImportSourceAge.Older, false), (plan.Questions.Age, plan.HasChanges));
        Assert.Equal(ProfileImportStatus.Skipped, plan.Items.Single(i => i.Name == "Hello").Status);
        var yes = await w.Host.Import.Planner.PlanAgainAsync(plan, new() { UseOlderBackup = true });
        Assert.Equal((ImportSourceAge.Older, true), (yes.Questions.Age, yes.HasChanges));
        Assert.Equal((ProfileImportStatus.Changed, ProfileImportStatus.YouChanged), (yes.Items.Single(i => i.Name == "Hello").Status, yes.Items.Single(i => i.Name == "Other").Status));

        async Task<SourceProfile> Backup(int day)
        {
            w.Source.Write();
            var path = w.Source.Backup();
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
            return await w.Source.Reader().ReadAsync(path);
        }
    }

    [Fact]
    public async Task The_hours_of_a_regular_come_over_and_go_back()
    {
        await using var w = new ImportWorld();
        w.Source.Json["RegularUserMinimumHours"] = 12;
        await w.ImportAsync();
        Assert.Equal(12, w.Host.Get<WatchTimeService>().Settings.RegularHours);
        await w.Host.Import.UndoAsync();
        Assert.Equal(0, w.Host.Get<WatchTimeService>().Settings.RegularHours);
        w.Host.Get<WatchTimeService>().UpdateSettings(s => s.RegularHours = 3);
        await w.ImportAsync();
        Assert.Equal(3, w.Host.Get<WatchTimeService>().Settings.RegularHours);
    }
}
