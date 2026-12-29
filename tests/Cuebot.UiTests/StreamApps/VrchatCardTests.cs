using Avalonia.Headless.XUnit;
using Cuebot.App.ViewModels.StreamApps;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.StreamApps;
using Cuebot.StreamApps.Vrchat;

namespace Cuebot.UiTests.StreamApps;

/// <summary>VRChat only sends to its own PC unless it is started with another address; the card says so when it runs elsewhere.</summary>
public sealed class VrchatCardTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-vrchat-").FullName;

    [AvaloniaTheory]
    [InlineData("192.0.2.7", true)]   // an address for documentation: nothing is there, and connecting sends nothing
    [InlineData("127.0.0.1", false)]
    [InlineData("localhost", false)]
    [InlineData("", false)]
    public async Task Says_how_to_start_VRChat_on_another_PC(string host, bool hint)
    {
        var log = new AppLog();
        using var settings = new JsonFile<StreamAppsSettings>(Path.Combine(_dir, "streamapps.json"), log);
        await using var vrchat = new VrchatService(settings, new EventBus(log), log);
        var card = new VrchatCardViewModel(vrchat) { Host = host, SendPort = 9100, ListenPort = 39101 };
        Assert.Equal("", card.Heard);

        await card.ConnectCommand.ExecuteAsync(null);

        Assert.StartsWith("Nothing heard from VRChat yet", card.Heard);
        Assert.Equal(hint, card.Heard.Contains("--osc=9100:<address of this PC>:39101", StringComparison.Ordinal));
        Assert.EndsWith(hint ? "its own PC." : "changes).", card.Heard);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
