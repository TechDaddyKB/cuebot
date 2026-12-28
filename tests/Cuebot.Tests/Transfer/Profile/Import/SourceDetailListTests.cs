using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>TestData/source-details.txt has a decision for every field that Cuebot reads.</summary>
public sealed class SourceDetailListTests
{
    private static IEnumerable<(SourceType Type, SourceFieldRule Field)> Fields => SourceSchema.Records.SelectMany(t => t.Fields.Values.Select(f => (t, f)));

    [Fact]
    public void Every_field_has_a_decision()
    {
        var used = Fields.Select(f => SourceDetailRow.Of(f.Type, f.Field.Name)).ToHashSet();
        // Viewer rows are streamed separately and never appear in SourceSchema.Records.
        CheckViewerFields(SourceViewerReader.ViewerFields, "UserV2Model", "UserImportModel");
        CheckViewerFields(SourceViewerReader.PlatformFields, "UserPlatformV2ModelBase", "TwitchUserPlatformV2Model");

        void CheckViewerFields(IEnumerable<string> fields, string common, string other)
        {
            foreach (var field in fields.Where(f => f != "$type"))
            {
                var entry = ProfileDestinationCatalog.Default.LookupField(common, field);
                if (!entry.IsKnown) entry = ProfileDestinationCatalog.Default.LookupField(other, field);
                var row = SourceDetailRow.All[entry.Key];
                Assert.Equal(entry.Status == DestinationStatus.LeftOut ? "told" : "moved", row.Decision);
                used.Add(row);
            }
        }

        Assert.Equal([], SourceDetailRow.All.Values.Where(r => !used.Contains(r)).Select(r => $"{r.Type}.{r.Field} is not read any more."));
        Assert.Equal([], used.Where(r => r.Decision is not ("moved" or "told" or "behind" or "parts" or "kind" or "internal")).Select(r => $"{r.Type}.{r.Field} needs a decision."));
        Assert.All(used.Where(r => r.Decision == "parts"), r => Assert.True(r.Kind is "record" or "records", r.Field));
    }

    [Fact]
    public void The_report_knows_the_same_defaults()
    {
        Assert.Equal([], SourceDetailRow.All.Values.Where(r => r.Kind is not ("record" or "records") && r.Decision != "internal" && r.Default != (SourceDetails.Default(r.Type, r.Field) ?? "")).Select(r => $"{r.Type}.{r.Field}"));
        Assert.Equal([], SourceDetailRow.All.Values.Where(r => (r.Decision == "internal") != SourceDetails.IsInternal(r.Type, r.Field)).Select(r => $"{r.Type}.{r.Field}"));
    }

    [Fact]
    public void Details_have_names_that_a_streamer_understands()
    {
        string[] technical = ["ID", "IDs", "ds", "x", "y", "string", "expression", "span", "type", "JSON", "CSS", "HTML", "http", "v3", "template", "identifier", "identifiers", "specialty"];
        var odd = Fields.Where(f => SourceDetailRow.Of(f.Type, f.Field.Name).Decision is not ("internal" or "kind" or "behind") && f.Type.Name != "SettingsV3Model")
            .Select(f => SourceDetails.Label(f.Type.Name, f.Field.Name)).Distinct()
            .Where(l => l.Length is 0 or > 60 || l.Split(' ').Intersect(technical).Any() || l.Any(char.IsDigit) || l.Contains("you tube", StringComparison.OrdinalIgnoreCase) || l.StartsWith("dont", StringComparison.Ordinal)).ToList();
        Assert.True(odd.Count == 0, string.Join(", ", odd));
    }
}
