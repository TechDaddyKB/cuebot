using System.Text.Json;
using System.Xml.Linq;

namespace Cuebot.UiTests.StreamDeck;

/// <summary>
/// The Stream Deck app ignores a plugin file with the version it already has, without a word (seen on Windows,
/// 2026-12-28). So the plugin has Cuebot's version, and every release brings a higher one.
/// </summary>
public sealed class PluginVersionTests
{
    [Fact]
    public void The_plugin_has_Cuebots_version()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
        var version = XDocument.Load(Path.Combine(dir!.FullName, "Directory.Build.props")).Descendants("Version").Single(v => v.Attribute("Condition") is null).Value;
        var plugin = Path.Combine(dir.FullName, "plugins", "streamdeck");
        string Read(params string[] path)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine([plugin, .. path])));
            return (json.RootElement.TryGetProperty("Version", out var v) ? v : json.RootElement.GetProperty("version")).GetString()!;
        }

        // Three numbers of Cuebot's, and a fourth for plugin changes between two releases.
        var numbers = version.Split('-')[0];
        Assert.StartsWith(numbers + ".", Read("io.github.cuebot.streamdeck.sdPlugin", "manifest.json"));
        Assert.Equal(numbers, Read("package.json"));
        Assert.Equal(numbers, Read("package-lock.json"));
    }
}
