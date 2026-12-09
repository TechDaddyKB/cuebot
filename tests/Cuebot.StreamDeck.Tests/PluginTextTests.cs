namespace Cuebot.StreamDeck.Tests;

/// <summary>The plugin's own texts (manifest, property inspector) name Cuebot triggers and sub-actions as Cuebot shows them.</summary>
public class PluginTextTests
{
    private static string PluginFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, "plugins", "streamdeck", "io.github.cuebot.streamdeck.sdPlugin", relative));
    }

    [Theory]
    [InlineData("manifest.json")]
    [InlineData("ui/cuebot.html")]
    public void Plugin_text_uses_the_real_trigger_and_sub_action_names(string file)
    {
        var text = PluginFile(file);
        var trigger = new StreamDeckTriggers().GetTriggers().Single(t => t.TypeId == StreamDeckHub.ActionEvent).DisplayName;
        Assert.Contains(trigger, text);
        // Names that never existed in Cuebot.
        Assert.DoesNotContain("Stream Deck Action trigger", text);
        Assert.DoesNotContain("<b>Stream Deck Action</b>", text);
        Assert.DoesNotContain("Set Background", text);
    }

    [Fact]
    public async Task Property_inspector_names_existing_sub_actions()
    {
        var text = PluginFile("ui/cuebot.html");
        await using var harness = new Harness();
        var names = StreamDeckSubAction.Create(harness.Hub).Select(h => h.DisplayName).ToHashSet();
        foreach (var quoted in new[] { "Set Title", "Set State", "Set key picture" })
        {
            Assert.Contains(quoted, text);
            Assert.Contains(quoted, names);
        }
    }
}
