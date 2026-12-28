using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class SourceDetailStepTests : SourceDetailRun
{
    [Fact]
    public async Task Every_detail_of_a_step() => Check(await InPartsAsync(async (w, isMine) =>
    {
        var steps = (await ImportCatalogTests.StepsAsync(w.World)).Select(s => (s.Row.Key, s.Step)).Concat(ServiceStepWorld.All.Select(r => (Key: r.Name, Step: r.Step()))).ToList();
        // Kinds of steps that Cuebot has no place for.
        foreach (var type in SourceSchema.Choices(SourceSchema.StepTypes).Where(t => SourceSchema.Find(t.Name + "ActionModel") is not null && !steps.Any(s => s.Step["$type"]!.ToString().Contains($".{t.Name}ActionModel", StringComparison.Ordinal))))
            steps.Add((type.Name!, SourceFixture.Step(type.Name + "ActionModel", type.Number, [])));
        var cases = new List<SourceDetailCase>();
        foreach (var (key, step) in steps.Where((_, i) => isMine(i)))
        {
            if (step["Clauses"] is JsonArray clauses) clauses.Add(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "b", ["Value2"] = "c" });
            var kind = SourceSchema.ShortName((string)step["$type"]!)!;
            // Another kind of step is another step, which the list has too.
            cases.AddRange(SourceDetailBench.Vary(kind, step, w.Ids, f => f is "ActionType" or "ProviderType" or "ResponseType" or "StreamingSoftwareType").Select(c => c with { Name = $"{key} {c.Name}" }));
        }
        return await w.RunAsync(cases, (name, step) => w.World.AddChat(name, name, [step]), w.Actions);
    }), "RoleRequirementModel", "OverlayItemV3ModelBase", "OverlayOutputV3Model");
}
