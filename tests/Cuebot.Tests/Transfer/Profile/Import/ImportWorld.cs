using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Cuebot over a data folder of its own, with the app's own registration.</summary>
internal sealed class ImportHost : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    public ImportHost(string folder, Action<IServiceCollection>? more = null)
    {
        Folder = folder;
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(folder));
        more?.Invoke(services);
        _services = services.BuildServiceProvider();
    }

    public string Folder { get; }
    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();
    public ProfileService Profile => Get<ProfileService>();
    public CommandStore Commands => Get<CommandStore>();
    public GlobalVariables Globals => Get<GlobalVariables>();
    public PointsService Points => Get<PointsService>();
    public EventBus Bus => Get<EventBus>();
    public AppLog Log => Get<AppLog>();
    public ProfileImportService Import => Get<ProfileImportService>();

    public ActionDefinition Action(string name) => Profile.Snapshot.Actions.Single(a => a.Name == name);
    public CommandDefinition Command(string name) => Commands.Snapshot.Single(c => c.Name == name);

    public void Edit(Action<BotProfile> edit)
    {
        edit(Profile.Profile);
        Profile.NotifyChanged();
    }

    public async Task<ProfileImportResult> ImportAsync(SourceProfile source, ProfileImportOptions? options = null) =>
        await Import.ApplyAsync(Import.Planner.Plan(source, options: options));

    /// <summary>Everything an import can write, as text.</summary>
    public string State()
    {
        var now = Profile.Snapshot;
        return string.Join('\n', new object[]
        {
            now.Queues, now.Actions, now.TimerGroups, Commands.Snapshot, Globals.Snapshot().Select(g => new { g.Name, g.Value, g.Persisted }), Import.ToDo,
        }.Select(o => JsonSerializer.Serialize(o, Json.Options)));
    }

    public void Save() => Assert.All(new[] { Profile.TrySave(), Commands.TrySave(), Globals.TrySave() }, Assert.Null);

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();
}

/// <summary>A made-up source profile and a Cuebot to bring it to.</summary>
internal sealed class ImportWorld : IAsyncDisposable
{
    private readonly TempDir _root = new();
    private readonly List<ImportHost> _hosts = [];
    private readonly List<SourceProfile> _read = [];
    private readonly Action<IServiceCollection>? _more;

    public ImportWorld(Action<IServiceCollection>? more = null)
    {
        _more = more;
        Host = Open("cuebot");
        // The groups and counters are used by many tests.
        Source.Json["Counters"] = new JsonObject { ["wins"] = new JsonObject { ["Name"] = "wins", ["Amount"] = 7 } };
    }

    public SourceFixture Source { get; } = new();
    public ImportHost Host { get; private set; }

    public static string ReadShared(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadToEnd();
    }

    public ImportHost Open(string name)
    {
        var host = new ImportHost(Path.Combine(_root.Path, name), _more);
        _hosts.Add(host);
        return host;
    }

    /// <summary>The data folder as it is on the disk now, for a Cuebot that starts after a crash.</summary>
    public string Copy(string name, ImportHost? from = null)
    {
        var to = Directory.CreateDirectory(Path.Combine(_root.Path, name)).FullName;
        foreach (var file in Directory.GetFiles((from ?? Host).Folder))
            if (!file.EndsWith(".tmp", StringComparison.Ordinal)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        return name;
    }

    public async Task RestartAsync()
    {
        _hosts.Remove(Host);
        await Host.DisposeAsync();
        Host = Open("cuebot");
    }

    public async Task<SourceProfile> ReadAsync()
    {
        var profile = await Source.ReadAsync();
        _read.Add(profile);
        return profile;
    }

    /// <summary>Reads the source as it is now and brings it over.</summary>
    public async Task<ProfileImportResult> ImportAsync(ProfileImportOptions? options = null) => await Host.ImportAsync(await ReadAsync(), options);

    public string AddChat(string name, string words, JsonArray? steps = null, JsonArray? rules = null, string? id = null, JsonObject? fields = null)
    {
        var all = new JsonObject
        {
            ["Name"] = name, ["Triggers"] = new JsonArray([.. words.Split(' ').Select(w => (JsonNode)w)]), ["IncludeExclamation"] = true,
            ["Requirements"] = new JsonObject { ["Requirements"] = rules ?? [] },
        };
        foreach (var (key, value) in fields ?? []) all[key] = value?.DeepClone();
        return Source.AddCommand("ChatCommandModel", 1, all, steps, id);
    }

    public static JsonObject Say(string text) => SourceFixture.Step("ChatActionModel", 1, new() { ["ChatText"] = text });

    public static JsonObject Rule(string type, JsonObject? fields = null)
    {
        var rule = new JsonObject { ["$type"] = $"{SourceFixture.Space}{type}, Other" };
        foreach (var (key, value) in fields ?? []) rule[key] = value?.DeepClone();
        return rule;
    }

    /// <summary>Changes a command in the source, as if the streamer had edited it and made a new backup.</summary>
    public void Change(string id, Action<JsonObject> edit)
    {
        var at = Source.Commands.FindIndex(c => c.Id == id);
        var json = JsonNode.Parse((string)Source.Commands[at].Data!)!.AsObject();
        edit(json);
        Source.Commands[at] = Source.Commands[at] with { Data = json.ToJsonString() };
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var profile in _read) profile.Dispose();
        foreach (var host in _hosts) await host.DisposeAsync();
        Source.Dispose();
        _root.Dispose();
    }
}
