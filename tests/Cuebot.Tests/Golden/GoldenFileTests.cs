using System.Text.Json.Nodes;

namespace Cuebot.Tests.Golden;

public sealed class GoldenFileTests
{
    [Fact]
    public void Only_object_order_and_real_line_endings_are_ignored()
    {
        var first = new Dictionary<string, string> { ["b"] = "line 1\r\nline 2", ["a"] = "same" };
        var second = new Dictionary<string, string> { ["a"] = "same", ["b"] = "line 1\nline 2" };
        Assert.Equal(GoldenFile.Format(first), GoldenFile.Format(second));

        second["b"] = @"line 1\r\nline 2";
        Assert.NotEqual(GoldenFile.Format(first), GoldenFile.Format(second));
        Assert.NotEqual(GoldenFile.Format(new[] { 1, 2 }), GoldenFile.Format(new[] { 2, 1 }));
    }

    [Fact]
    public void Empty_values_false_and_zero_are_kept_in_snapshots()
    {
        var empty = JsonNode.Parse("""{"array":[],"flag":false,"number":0,"object":{},"text":"","value":null}""")!;
        var snapshot = GoldenFile.Format(empty);
        Assert.True(JsonNode.DeepEquals(empty, JsonNode.Parse(snapshot)));
        Assert.NotEqual(snapshot, GoldenFile.Format(JsonNode.Parse("{}")));

        var filled = JsonNode.Parse("""{"array":[1],"flag":false,"number":0,"object":{"x":1},"text":"set","value":1}""")!;
        foreach (var key in new[] { "array", "object", "text", "value" })
        {
            var cleared = filled.DeepClone();
            cleared[key] = empty[key]?.DeepClone();
            Assert.NotEqual(GoldenFile.Format(filled), GoldenFile.Format(cleared));
        }
    }
}
