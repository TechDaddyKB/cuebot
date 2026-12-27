using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportExtensionTests
{
    // A module can translate a step and a start, and bring a record of its own through the same transaction.
    private sealed class Example : ISourceStepTranslator, ISourceStartTranslator, IProfileImportPart, IImportStore
    {
        IReadOnlyCollection<string> ISourceStepTranslator.Kinds => ["WaitActionModel"];
        IReadOnlyCollection<string> ISourceStartTranslator.Kinds => ["EventCommandModel"];

        public StepTranslation Translate(SourceStep step, SourceStepContext context) =>
            StepTranslation.Of(context.Make("core.comment", ("text", "Example")));

        public void Start(SourceCommand command, ActionDefinition action, ProfileImportDraft item, ProfileImportBuilder builder) =>
            action.Triggers.Add(new() { Id = builder.IdOf(item.Source, "exampleStart"), Type = "example.start" });

        public int Order => 40;
        public void Plan(ProfileImportBuilder builder) =>
            builder.Item(new(SourceSection.Settings, "example"), "Example").Put(Kind, "setting", 42);

        public string Kind => "example";
        public string Title => "examples";
        public Dictionary<string, string> Values { get; } = [];
        public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) => Values.Where(p => keys.Contains(p.Key)).ToDictionary();
        public string Print(string json) => ImportJson.Hash(json);
        public string Name(string key, string json) => "Example";
        public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
        {
            ImportJson.ThrowIfStale(writes, Values);
            foreach (var write in writes)
                if (write.After is null) Values.Remove(write.Key);
                else Values[write.Key] = write.After;
            return Task.CompletedTask;
        }

        public Exception? TrySave() => null;
    }

    [Fact]
    public async Task One_module_can_extend_all_four_parts_and_undo_its_work()
    {
        var module = new Example();
        await using var w = new ImportWorld(s => s.AddSingleton<ISourceStepTranslator>(module).AddSingleton<ISourceStartTranslator>(module)
            .AddSingleton<IProfileImportPart>(module).AddSingleton<IImportStore>(module));
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Event", ["EventType"] = 1 }, [SourceFixture.Step("WaitActionModel", 7)]);
        await w.ImportAsync();
        var action = w.Host.Action("Event");
        Assert.True(StepApproval.IsLocked(action));
        Assert.False(action.Enabled);
        Assert.Equal("example.start", Assert.Single(action.Triggers).Type);
        Assert.Equal("Example", Assert.Single(action.SubActions).Parameters["text"]);
        Assert.Equal("42", Assert.Single(module.Values).Value);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
        await w.Host.Import.UndoAsync();
        Assert.Empty(module.Values);
        Assert.Empty(w.Host.Profile.Snapshot.Actions);
    }
}
