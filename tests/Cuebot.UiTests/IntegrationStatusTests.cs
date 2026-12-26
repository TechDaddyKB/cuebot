using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.Donations;
using Cuebot.App.Views;
using Cuebot.Assistant;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Status;
using Cuebot.Scripting.Tests;
using Cuebot.Speech;

namespace Cuebot.UiTests;

/// <summary>
/// integrations-status.json names only what the app really has and leaves nothing out, the app's badges follow it, and
/// the docs build's tables (website/hooks/integrations_status.py) carry every row of the What's experimental page.
/// </summary>
public sealed class IntegrationStatusTests : IAsyncDisposable
{
    // Cuebot's own parts: nothing outside Cuebot to try them with, or (Steam games) never listed on the page.
    private static readonly string[] OwnTypes =
    [
        "audio", "chat", "code", "command", "commands", "core", "credits", "cuebot", "custom", "decks", "desktop", "giveaways", "goals",
        "groups", "hotkeys", "input", "media", "overlays", "points", "polls", "pronouns", "quotes", "requests", "speech", "spending",
        "steam", "store", "streamTotals", "subathon", "timers", "users", "variables", "websocket",
    ];

    private static readonly string[] OwnPages =
    [
        "Dashboard", "Chat", "Actions", "Chat Commands", "History", "Queues", "Timers", "Users & Groups", "Variables", "Watchers",
        "Game categories", "Quotes", "Credits", "Top Spenders", "Totals & Corrections", "Subathon & Goals", "Points", "Games & Commands",
        "Giveaways & Store", "Phone & Web Decks", "Hotkeys", "Media Requests", "Scripting", "Settings",
    ];

    // "StreamFog" explains that StreamFog cannot be supported; the others hold settings, not integrations.
    private static readonly string[] OwnSubPages = ["StreamFog"];

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-status-").FullName;
    private readonly AppHost _host;

    public IntegrationStatusTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private IEnumerable<string> TypeIds =>
        _host.Get<Registry>().Triggers.Select(t => t.TypeId).Concat(_host.Get<Registry>().SubActions.Select(h => h.TypeId));

    private (Window Window, MainWindowViewModel ViewModel) Open()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static void Pump() => Speech.UiPump.Pump();

    [Fact]
    public void Every_entry_is_complete_and_dates_come_from_the_repository()
    {
        var problems = new List<string>();
        foreach (var s in IntegrationStatuses.All)
        {
            if (s.Maturity != Maturity.Tested && s.Note.Length == 0) problems.Add($"{s.Id}: no note");
            if (s.Note.Length > 260) problems.Add($"{s.Id}: the note is too long for a tooltip");
            if (s.Platforms.Any(p => p is not ("windows" or "linux" or "macos"))) problems.Add($"{s.Id}: unknown platform");
            if (s.LastVerified is null != (s.Evidence is null)) problems.Add($"{s.Id}: lastVerified and evidence go together");
            if (s is { LastVerified: { } date, Evidence: { } file }
                && !File.ReadAllText(Path.Combine(RepoRoot(), file)).Contains($"{date:yyyy-MM-dd}", StringComparison.Ordinal))
                problems.Add($"{s.Id}: {file} does not name {date:yyyy-MM-dd}");
            foreach (var c in s.Capabilities.Where(c => !c.Id.StartsWith(s.Id + ".", StringComparison.Ordinal)))
                problems.Add($"{c.Id}: a capability's id starts with {s.Id}.");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Types_engines_and_providers_match_the_app_both_ways()
    {
        var types = TypeIds.ToArray();
        var problems = new List<string>();
        foreach (var s in IntegrationStatuses.All)
            foreach (var type in s.Types.Where(type => !types.Any(id => id == type || id.StartsWith(type.TrimEnd('.') + ".", StringComparison.Ordinal))))
                problems.Add($"{s.Id}: no trigger or sub-action is {type}");
        problems.AddRange(types.Where(id => IntegrationStatuses.ForType(id) is null && !OwnTypes.Contains(id.Split('.')[0]))
            .Select(id => $"{id} has no status"));

        var engines = _host.Get<SpeechService>().Engines.Select(e => e.Id).ToHashSet();
        var noStatus = IntegrationStatuses.NoStatus.Select(n => n.Engine).ToArray();
        problems.AddRange(IntegrationStatuses.All.SelectMany(s => s.Engines).Concat(noStatus).Where(e => !engines.Contains(e)).Where(e => e != "windows")
            .Select(e => $"no speech engine {e}"));
        problems.AddRange(engines.Where(e => IntegrationStatuses.ForEngine(e) is null && !noStatus.Contains(e)).Select(e => $"engine {e} has no status"));

        var providers = _host.Get<AssistantService>().Providers.Select(p => p.Id).ToHashSet();
        problems.AddRange(IntegrationStatuses.All.SelectMany(s => s.Providers).Where(p => !providers.Contains(p)).Select(p => $"no provider {p}"));
        problems.AddRange(providers.Where(p => IntegrationStatuses.ForProvider(p) is null).Select(p => $"provider {p} has no status"));
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [AvaloniaFact]
    public void Pages_match_the_app_both_ways_and_every_affected_page_shows_its_badge()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        vm.ShowsEverything = true;
        var problems = new List<string>();
        var shown = new Dictionary<string, HashSet<string>>();
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            for (var i = 0; i < Math.Max(1, page.SubPages.Count); i++)
            {
                if (page.HasSubPages) page.SubPageIndex = i;
                Pump();
                var host = window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "PageHost");
                var ids = host.GetVisualDescendants().OfType<MaturityBadge>().Concat(host.GetLogicalDescendants().OfType<MaturityBadge>())
                    .Where(b => b.IsVisible).Select(b => b.Status!).ToHashSet();
                shown[page.HasSubPages ? $"{page.Title} > {page.SubPages[i]}" : page.Title] = ids;
                if (page.HasSubPages) shown.TryAdd(page.Title, []);
            }
        }
        foreach (var s in IntegrationStatuses.All)
            foreach (var page in s.Pages)
            {
                if (!shown.TryGetValue(page, out var ids)) problems.Add($"{s.Id}: no page {page}");
                else if (s.Maturity == Maturity.Tested && ids.Contains(s.Id)) problems.Add($"{page} shows a badge for {s.Id}, which is tested");
                else if (s.Maturity != Maturity.Tested && s.Providers.Count == 0 && s.AppliesTo(IntegrationStatuses.CurrentPlatform)
                         && !Covered(s, ids)) problems.Add($"{page} shows no badge for {s.Id}");
            }
        var known = shown.Values.SelectMany(i => i).ToArray();
        problems.AddRange(known.Where(i => IntegrationStatuses.Find(i) is null).Select(i => $"unknown id {i} on a page"));
        var mapped = IntegrationStatuses.All.SelectMany(s => s.Pages).ToArray();
        foreach (var page in vm.Pages)
        {
            if (!mapped.Any(m => m == page.Title || m.StartsWith(page.Title + " > ", StringComparison.Ordinal)) && !OwnPages.Contains(page.Title))
                problems.Add($"page {page.Title} has no status");
            // Sub-pages of the two integration hosts and Input are integrations each.
            if (page.Title is "OBS & Stream Apps" or "Apps & devices" or "MIDI & Controllers")
                problems.AddRange(page.SubPages.Where(p => !mapped.Contains($"{page.Title} > {p}") && !OwnSubPages.Contains(p))
                    .Select(p => $"sub-page {p} has no status"));
        }
        window.Close();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

        // "Stream Deck" shows the badges of its ways to connect; "Now playing" stands in for its Windows and Linux halves.
        static bool Covered(IntegrationStatus s, HashSet<string> ids) =>
            ids.Contains(s.Id) || s.Capabilities.Any(c => ids.Contains(c.Id))
            || IntegrationStatuses.All.Any(p => p.Capabilities.Contains(s) && ids.Contains(p.Id) && IntegrationStatuses.FindHere(p.Id) == s)
            || IntegrationStatuses.FindHere(s.Id)?.Maturity == Maturity.Tested;
    }

    [AvaloniaFact]
    public void Every_status_id_in_the_views_is_in_the_file()
    {
        var views = Path.Combine(RepoRoot(), "src", "Cuebot.App", "Views");
        var ids = Directory.EnumerateFiles(views, "*.axaml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "<c(?:ontrols)?:Maturity(?:Badge|Tag)[^>]*? Status=\"([^{\"]+)\"|StatusHeader [^>]*?Maturity=\"([^\"]+)\""))
            .Select(m => m.Groups[1].Value + m.Groups[2].Value).ToArray();
        Assert.True(ids.Length > 25, $"{ids.Length} found");
        Assert.All(ids, id => Assert.NotNull(IntegrationStatuses.Find(id)));
    }

    [AvaloniaFact]
    public void Badge_has_words_a_tooltip_an_accessible_name_and_opens_the_docs()
    {
        var opened = new List<string>();
        var badge = new MaturityBadge { Status = "vrchat", OpenUrl = opened.Add };
        var partly = new MaturityBadge { Status = "streamloots" };
        var scoped = new MaturityBadge { Status = "streamlabs-desktop.extras" };
        var window = new Window { Content = new StackPanel { Children = { badge, partly, scoped } } };
        window.Show();
        Pump();

        Assert.Equal("Untested", badge.Content);
        Assert.Equal("Untested: VRChat", AutomationProperties.GetName(badge));
        var tip = (string)ToolTip.GetTip(badge)!;
        Assert.Contains("terms page", tip);
        Assert.Contains("https://techdaddykb.github.io/cuebot/guides/help/experimental/#not-tried-with-the-real-thing-yet", tip);
        Assert.Equal("Partly tested", partly.Content);
        Assert.Contains("2026-10-27", (string)ToolTip.GetTip(partly)!);
        Assert.Equal("Untested: newer extras", scoped.Content);

        badge.Focus();
        Avalonia.Headless.HeadlessWindowExtensions.KeyPressQwerty(window, Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
        Assert.Equal(["https://techdaddykb.github.io/cuebot/guides/help/experimental/#not-tried-with-the-real-thing-yet"], opened);
        window.Close();
    }

    [AvaloniaFact]
    public void Nothing_shows_for_tested_unknown_or_other_systems_parts()
    {
        Assert.False(new MaturityBadge { Status = "obs" }.IsVisible);
        Assert.False(new MaturityBadge { Status = "no-such-thing" }.IsVisible);
        Assert.False(new MaturityBadge().IsVisible);
        Assert.False(new MaturityBadge { Platform = "linux", Status = "cuebot-mac" }.IsVisible);
        Assert.True(new MaturityBadge { Platform = "macos", Status = "cuebot-mac" }.IsVisible);
        // Now playing: tried on Linux, not on Windows.
        Assert.False(new MaturityBadge { Platform = "linux", Status = "now-playing" }.IsVisible);
        Assert.Equal("Untested", new MaturityBadge { Platform = "windows", Status = "now-playing" }.Content);
        // Rows of pickers stay calm: only what nobody tried.
        Assert.False(new MaturityTag { Status = "streamloots" }.IsVisible);
        Assert.True(new MaturityTag { Status = "vrchat" }.IsVisible);

        // A row that is reused for another item follows it.
        var reused = new MaturityBadge { Status = "vrchat" };
        reused.Status = null;
        Assert.False(reused.IsVisible);
    }

    [AvaloniaFact]
    public void Rumble_marks_writing_and_moderation_but_not_reading()
    {
        var (window, vm) = Open();
        vm.SelectedPage = vm.Pages.First(p => p.Title == "Rumble");
        Pump();
        var badges = window.GetVisualDescendants().OfType<MaturityBadge>().Where(b => b.IsEffectivelyVisible).ToDictionary(b => b.Status!, b => b.Content);
        Assert.Equal("Partly tested", badges["rumble"]);
        Assert.Equal("Experimental", badges["rumble.writing"]);
        Assert.Equal("Experimental", badges["rumble.moderation"]);
        Assert.Equal(3, badges.Count);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Moderation (experimental)");
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Moderation");
        Speech.UiPump.Save(window, "maturity-rumble");
        window.Close();
    }

    [AvaloniaFact]
    public void Pickers_mark_what_nobody_tried()
    {
        var registry = _host.Get<Registry>();
        TypeOption Trigger(string id) => registry.GetTrigger(id) is { } t ? new TypeOption(t.Category, t.DisplayName, t) : throw new KeyNotFoundException(id);
        Assert.Equal("vrchat", Trigger("vrchat.avatarChanged").StatusId);
        Assert.Equal("streamlabs.undocumented", Trigger("streamlabs.merch").StatusId);
        Assert.Equal("streamlabs", Trigger("streamlabs.donation").StatusId);
        Assert.Null(Trigger("core.timer").StatusId);
        Assert.Equal("rumble.writing", IntegrationStatuses.ForType("rumble.sendMessage")!.Id);
        Assert.Equal("discord-webhook", IntegrationStatuses.ForType("discord.basicWebhook")!.Id);
        Assert.Equal("discord-bot", IntegrationStatuses.ForType("discord.sendMessage")!.Id);
        Assert.Equal("elgato-lights", IntegrationStatuses.ForType(TypeIds.First(i => i.StartsWith("elgato.controlCenter", StringComparison.Ordinal)))!.Id);

        var (window, vm) = Open();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;
        actions.Picker.Open("Add trigger", [Trigger("vrchat.avatarChanged"), Trigger("twitch.follow"), Trigger("streamloots.alert")], _ => { });
        Pump();
        var tag = Assert.Single(window.GetVisualDescendants().OfType<MaturityTag>(), t => t.IsEffectivelyVisible);
        var word = Assert.IsType<TextBlock>(tag.Child);
        Assert.Equal("Untested", word.Text);
        Assert.Equal("Untested: VRChat", AutomationProperties.GetName(word));
        Assert.Contains(window.GetVisualDescendants().OfType<MaturityBadge>(), b => b.IsEffectivelyVisible && b.Status == "vrchat");   // the selected one's details
        Speech.UiPump.Save(window, "maturity-picker");
        actions.Picker.CancelCommand.Execute(null);

        vm.SelectedPage = vm.Pages.OfType<DonationsViewModel>().Single();
        Pump();
        Assert.Equal(["pally", "tipeeestream", "treatstream"], window.GetVisualDescendants().OfType<MaturityTag>()
            .Where(t => t.IsEffectivelyVisible).Select(t => t.Status!).Order());
        Speech.UiPump.Save(window, "maturity-donations");
        window.Close();
    }

    [PythonFact]
    public void The_docs_tables_carry_every_row_of_the_page()
    {
        var root = RepoRoot();
        var json = TestPython.Run(Path.Combine(root, "website", "hooks"),
            "import sys, json\nsys.dont_write_bytecode = True\nsys.path.insert(0, '.')\nimport integrations_status as h\n" +
            "d = h.load()\npage = open('../docs/' + h.PAGE, encoding='utf-8').read()\n" +
            "print(json.dumps({'page': h.fill(page, d), **{n: h.render(d, n) for n in h.SECTIONS}}))");
        var built = JsonSerializer.Deserialize<Dictionary<string, string>>(json)!;
        Assert.All(new[] { "untested", "partly", "tested" }, n => Assert.Contains(built[n], built["page"]));
        Assert.DoesNotContain("integrations-status:", built["page"]);

        static string[] Rows(string text) => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !l.StartsWith("| Feature", StringComparison.Ordinal) && !l.StartsWith("| ---", StringComparison.Ordinal)).ToArray();
        static string[] Cells(string row) => row.StartsWith('|') ? row.Trim('|').Split(" | ").Select(c => c.Trim()).ToArray() : [row];

        var generated = new[] { "untested", "partly", "tested" }.SelectMany(n => Rows(built[n])).ToDictionary(r => Cells(r)[0]);
        var recorded = Rows(File.ReadAllText(Path.Combine(root, "tests", "Cuebot.UiTests", "TestData", "experimental-rows.md")).Replace("\r", ""));
        Assert.Equal(recorded.Select(r => Cells(r)[0]).Order(StringComparer.Ordinal), generated.Keys.Order(StringComparer.Ordinal));
        foreach (var row in recorded)
        {
            var now = Cells(generated[Cells(row)[0]]);
            foreach (var cell in Cells(row)) Assert.True(now.Any(c => c.StartsWith(cell, StringComparison.Ordinal)), $"{now[0]}: lost \"{cell}\"");
        }
    }

    [PythonFact]
    public void Every_docs_page_has_a_description_of_its_own()
    {
        var root = RepoRoot();
        var json = TestPython.Run(Path.Combine(root, "website", "hooks"),
            "import sys, json, pathlib\nsys.dont_write_bytecode = True\nsys.path.insert(0, '.')\nimport descriptions as h\n" +
            "docs = pathlib.Path('../docs')\nout = {}\n" +
            "for f in docs.rglob('*.md'):\n    t = f.read_text(encoding='utf-8')\n    p = f.relative_to(docs).as_posix()\n" +
            "    out[p] = t.split('description: \"')[1].split('\"\\n')[0] if t.startswith('---') else h.describe(t, p)\n" +
            "print(json.dumps(out))");
        var pages = JsonSerializer.Deserialize<Dictionary<string, string>>(json)!;
        Assert.True(pages.Count > 300);
        Assert.All(pages, p => Assert.InRange(p.Value.Length, 20, 160));
        Assert.Empty(pages.GroupBy(p => p.Value).Where(g => g.Count() > 1).Select(g => string.Join(", ", g.Select(p => p.Key))));
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Cuebot.slnx not found above the test folder");
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
