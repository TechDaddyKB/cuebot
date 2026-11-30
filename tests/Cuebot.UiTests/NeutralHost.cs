using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels.Servers;
using Cuebot.App.ViewModels.Support;
using Cuebot.Remote;
using Cuebot.Server.Api;

namespace Cuebot.UiTests;

/// <summary>
/// Made-up values in the place of those of the computer that takes the documentation pictures (its name, network
/// addresses, folders and system), so that no picture says anything about it.
/// </summary>
internal static class NeutralHost
{
    public const string Name = "Streaming PC";

    /// <summary>From the range kept for documentation (RFC 5737).</summary>
    public const string Address = "192.0.2.10";

    /// <summary>What the pairing picture's code holds: nothing of this computer, and a token that opens nothing.</summary>
    public static readonly string PairingLink = Cuebot.Server.Api.PairingLink.Build(Name, Address, 7475, 7474, "example-token", "example-deck-token",
        "00000000-0000-0000-0000-000000000000");

    public static void Seed(AppHost host) => host.Get<RemoteHub>().Settings.InstanceName = Name;

    /// <summary>Shows the pairing code, for the made-up address.</summary>
    public static void ShowPairing(ServersViewModel servers)
    {
        servers.ShowPairing = true;
        servers.PairingHosts.Clear();
        servers.PairingHosts.Add(Address);
        servers.SelectedPairingHost = Address;
        servers.PairingQr = PairingCode.Render(PairingLink);
    }

    private static readonly IReadOnlyList<(Regex Find, string Put)> Values =
    [
        // Folders first: they hold the user's name. The demo's data folder is a temporary one.
        (new(Regex.Escape(Path.TrimEndingDirectorySeparator(Path.GetTempPath())) + @"[\\/]cuebot-docs-[\w.-]+"), "/home/streamer/.config/Cuebot"),
        (Literal(Path.TrimEndingDirectorySeparator(Path.GetTempPath())), "/tmp"),
        (Literal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "/home/streamer"),
        (Word(Environment.MachineName), Name),
        (Word(RuntimeInformation.OSDescription), "Linux"),
        (Word(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? ""), "GNOME"),
        (Word(RuntimeInformation.RuntimeIdentifier), "linux-x64"),
        .. Cuebot.Server.Api.PairingLink.LanAddresses().Select(a => (Word(a), Address)),
    ];

    private static Regex Literal(string text) => new(text.Length > 1 ? Regex.Escape(text) : "(?!)");

    private static Regex Word(string text) => new(text.Length > 1 ? @"(?<!\w)" + Regex.Escape(text) + @"(?!\w)" : "(?!)");

    public static string Clean(string text) => Values.Aggregate(text, (t, v) => v.Find.Replace(t, v.Put));

    /// <summary>Puts the made-up values into everything the window shows. Every picture goes through this.</summary>
    public static void Apply(Visual window)
    {
        foreach (var (text, put) in Texts(window))
            if (Clean(text) is var clean && clean != text) put(clean);
        // The report's preview was not changed by the streamer.
        foreach (var report in window.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<ReportProblemViewModel>().Distinct().ToList())
            report.PreviewEdited = false;
    }

    /// <summary>Every text in the window, with a way to change it.</summary>
    public static IEnumerable<(string Text, Action<string> Put)> Texts(Visual window)
    {
        foreach (var control in window.GetVisualDescendants().ToList())
        {
            if (control is TextBlock { Inlines: { Count: > 0 } inlines })
            {
                foreach (var run in inlines.OfType<Run>().Where(r => r.Text is not null)) yield return (run.Text!, t => run.SetCurrentValue(Run.TextProperty, t));
            }
            else if (control is TextBlock { Text: { Length: > 0 } text } block) yield return (text, t => block.SetCurrentValue(TextBlock.TextProperty, t));
            if (control is not TextBox box) continue;
            if (box.Text is { Length: > 0 } typed) yield return (typed, t => box.SetCurrentValue(TextBox.TextProperty, t));
            if (box.PlaceholderText is { Length: > 0 } hint) yield return (hint, t => box.SetCurrentValue(TextBox.PlaceholderTextProperty, t));
        }
    }
}
