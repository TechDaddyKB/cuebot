using Avalonia.Headless.XUnit;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;

namespace Cuebot.UiTests.Transfer;

/// <summary>What an import is checked for matches what the full app really has, and every kind can be answered.</summary>
public sealed class DependencyTablesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-needs-").FullName;

    [AvaloniaFact]
    public async Task The_tables_name_real_types_settings_accounts_and_connections()
    {
        await using var host = AppHost.Create(new AppPaths(_dir));
        var registry = host.Get<Registry>();
        foreach (var (type, keys) in DependencyBindings.Files)
            foreach (var (key, _) in keys)
                Assert.Contains(registry.GetSubAction(type)!.Parameters, p => p.Key == key);
        foreach (var (type, reference) in DependencyBindings.References)
            Assert.Contains(registry.GetSubAction(type)!.Parameters, p => p.Key == reference.Key);
        foreach (var type in DependencyBindings.Voices)
            Assert.Contains(registry.GetSubAction(type)?.Parameters ?? registry.GetTrigger(type)!.Parameters, p => p.Key == "alias");
        var accounts = host.GetAll<ImportAccount>().Select(a => a.Name).ToList();
        Assert.All(DependencyBindings.Accounts.Values, name => Assert.Contains(name, accounts));
        Assert.Contains("Twitch bot", accounts);
        Assert.Contains("YouTube bot", accounts);
        Assert.Contains("Kick bot", accounts);
        var connections = host.GetAll<IConnectionStatus>().Select(c => c.Name).ToList();
        Assert.All(DependencyBindings.Connections.Values, name => Assert.Contains(name, connections));
        var types = registry.SubActions.Select(s => s.TypeId).Concat(registry.Triggers.Select(t => t.TypeId)).ToList();
        foreach (var prefix in DependencyBindings.Accounts.Keys.Concat(DependencyBindings.Connections.Keys))
            Assert.Contains(types, t => t.StartsWith(prefix + ".", StringComparison.Ordinal));

        // A new step with a file, or a voice, belongs in the tables (or here, with why not).
        string[] notNeeded =
        [
            "core.deleteFile", "core.fileExists", "core.writeFile", "core.editFileLines",   // fine when it is not there
            "obs.screenshot",   // where it saves to
        ];
        var files = registry.SubActions.Where(s => !s.TypeId.StartsWith("core.json", StringComparison.Ordinal) && s.Parameters.Any(p =>
                p.Kind == ParameterKind.Text && p.Key is "file" or "path" or "folder")).Select(s => s.TypeId);
        Assert.Empty(files.Except(DependencyBindings.Files.Keys).Except(notNeeded));
        var voices = registry.SubActions.Where(s => s.Parameters.Any(p => p.Key == "alias")).Select(s => s.TypeId);
        Assert.Empty(voices.Except(DependencyBindings.Voices));

        var kinds = host.GetAll<IImportDependencySource>().SelectMany(s => s.Kinds).ToList();
        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        DependencyKind[] own =
        [
            DependencyKind.Queue, DependencyKind.Global, DependencyKind.Action, DependencyKind.Command,
            DependencyKind.Timer, DependencyKind.TimerGroup, DependencyKind.ChatGame, DependencyKind.Step, DependencyKind.Script,
        ];
        Assert.Equal(Enum.GetValues<DependencyKind>().Order(), kinds.Concat(own).Order());
    }

    [AvaloniaFact]
    public async Task In_the_full_app_a_signed_out_cuebot_without_obs_says_missing_and_not_checked()
    {
        await using var host = AppHost.Create(new AppPaths(_dir));
        var transfer = host.Get<TransferService>();
        var plan = transfer.Preview(TransferCodec.Encode(new TransferBundle
        {
            Actions =
            [
                new ActionDefinition
                {
                    Name = "A", SubActions =
                    [
                        new SubActionDefinition { Type = "obs.setScene", Parameters = { ["scene"] = "Raid" } },
                        new SubActionDefinition { Type = "twitch.sendMessage", Parameters = { ["message"] = "Hi" } },
                        new SubActionDefinition { Type = "speech.speak", Parameters = { ["alias"] = "No such voice" } },
                        new SubActionDefinition { Type = "vtubestudio.triggerHotkey", Parameters = { ["hotkey"] = "Wave" } },
                    ],
                },
            ],
        }));
        var states = transfer.Dependencies(plan).ToDictionary(d => d.Key.Kind, d => d.State);
        Assert.Equal(DependencyState.Unknown, states[DependencyKind.ObsScene]);
        Assert.Equal(DependencyState.Missing, states[DependencyKind.Account]);
        Assert.Equal(DependencyState.Missing, states[DependencyKind.Voice]);
        Assert.Equal(DependencyState.Unknown, states[DependencyKind.Connection]);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
