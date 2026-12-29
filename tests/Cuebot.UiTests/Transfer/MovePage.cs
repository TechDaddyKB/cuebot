using System.Text.Json.Nodes;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Voices;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Transfer.Profile;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.UiTests.Transfer;

/// <summary>The import page over a made-up profile and a Cuebot of its own, without a window.</summary>
internal sealed class MovePage : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-move-").FullName;
    private readonly Action<IServiceCollection>? _more;
    private ServiceProvider _services = null!;

    public MovePage(Action<IServiceCollection>? more = null)
    {
        _more = more;
        Start();
    }

    public SourceFixture Source { get; } = new();
    public string Folder => Path.Combine(_dir, "cuebot");
    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();
    public MoveReportViewModel Vm => Get<MoveReportViewModel>();
    public MoveImportViewModel Import => Vm.Import!;
    public MoveAfterViewModel After => Vm.After!;
    public MoveWaitingViewModel Waiting => After.Waiting;
    public ProfileImportService Service => Get<ProfileImportService>();
    public ImportedViewers Viewers => Get<ImportedViewers>();
    public ProfileService Profile => Get<ProfileService>();
    public CommandStore Commands => Get<CommandStore>();

    private void Start()
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(Folder));
        services.AddSingleton(Source.Reader());
        Cuebot.App.AppHost.AddImportPage(services);
        _more?.Invoke(services);
        _services = services.BuildServiceProvider();
    }

    public async Task RestartAsync()
    {
        await CloseAsync();
        Start();
    }

    // The result page looks again by itself after an import. Windows cannot delete the folder before that is done.
    private async Task CloseAsync()
    {
        await After.Reading;
        await Waiting.Reading;
        await _services.DisposeAsync();
    }

    public string Chat(string name, string text = "Hello", JsonObject? fields = null, params JsonObject[] steps)
    {
        var all = new JsonObject { ["Name"] = name, ["Triggers"] = new JsonArray(name), ["IncludeExclamation"] = true };
        foreach (var (key, value) in fields ?? []) all[key] = value?.DeepClone();
        return Source.AddCommand("ChatCommandModel", 1, all, new JsonArray([.. steps.Length > 0 ? steps : [Say(text)]]));
    }

    public static JsonObject Say(string text) => Step("ChatActionModel", 1, new() { ["ChatText"] = text });

    /// <summary>A viewer who waits: the other bot did not know their id.</summary>
    public string AddWaiting(string name, long coins, JsonObject? fields = null) => Source.AddViewer("", name, coins, fields);

    public string Backup()
    {
        Source.Write();
        return Source.Backup();
    }

    /// <summary>Reads a backup and goes on to the questions.</summary>
    public async Task<string> OpenAsync()
    {
        var path = Backup();
        await Vm.CheckAsync(path);
        Assert.True(Vm.IsResult, Vm.Error);
        Vm.NextCommand.Execute(null);
        Assert.True(Vm.IsImport);
        await Import.PlanAsync();
        return path;
    }

    /// <summary>All of it, up to the result.</summary>
    public async Task ImportAsync()
    {
        await OpenAsync();
        await Import.ImportAsync();
        Assert.True(Vm.IsAfter, Import.Error + Import.Notice + Import.Confirm?.Title);
        await After.RefreshAsync();
    }

    /// <summary>A chat game that holds points of a viewer.</summary>
    public void OpenBet()
    {
        var variables = Get<UserVariables>();
        variables.WithBetLock(() => variables.CommitBets([new(Guid.NewGuid(), "twitch", "9", "points", 30)], [("twitch", "9", null, "points", 70)]));
    }

    public void Seen(string id, string name) => Get<UserRegistry>().Handle(new BotEvent(ChatHub.MessageEvent, new Dictionary<string, object?>
        { ["platform"] = "twitch", ["user"] = name, ["userId"] = id, ["message"] = "hi", ["rawInput"] = "hi" }));

    /// <summary>Presses the button of the question that is open.</summary>
    public static async Task YesAsync(MoveConfirm? confirm)
    {
        Assert.NotNull(confirm);
        await confirm.YesCommand.ExecuteAsync(null);
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        Source.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    internal sealed class Voices : IImportAudio
    {
        ImportVoiceList IImportAudio.Voices() => new() { Local = [new("espeak", "en-gb", "British", "en-gb", "Male", true)] };
        public IReadOnlyList<(string Id, string Name)> Devices() => [];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
    }
}
