using System.IO.Compression;
using Cuebot.App.Shell;
using Cuebot.Core;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;
using Cuebot.Core.Storage;
using Cuebot.StreamApps;
using Cuebot.Webhooks.Services;

namespace Cuebot.UiTests;

/// <summary>
/// Tokens that were once saved as plain text: they move into the secret store when Cuebot starts and keep working, no
/// backup holds them, and a copied profile gets them the encrypted way.
/// </summary>
public sealed class StoredTokensTests : IDisposable
{
    private const string Token = "PLAIN-TOKEN-1234567890";
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-tokens-").FullName;
    private readonly AppLog _log = new();

    public void Dispose()
    {
        SecretStore.ResetCache(_root);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Nizima_LIVE() => Check<StreamAppsSettings>("streamapps.json", $$"""{"nizima":{"port":22022,"autoConnect":true,"token":"{{Token}}"} }""", s => s.Nizima.Token);

    [Fact]
    public void Keyboard_portal() => Check<DesktopSettings>("desktop.json", $$"""{"watchClipboard":true,"keyboardPortalToken":"{{Token}}"}""", s => s.KeyboardPortalToken);

    [Fact]
    public void Fourthwall_webhook_address() =>
        Check<FourthwallData>("fourthwall.json", $$"""{"webhookUrl":"https://hooks.example/{{Token}}/fourthwall"}""", s => s.WebhookUrl, copied: false);

    private void Check<T>(string file, string before, Func<T, string> read, bool copied = true) where T : class, new()
    {
        var catalog = ProfileCatalog.Open(_root);
        var path = Path.Combine(catalog.ActiveFolder, file);
        File.WriteAllText(path, before);

        Assert.Contains(Token, Read(path, read));
        Assert.DoesNotContain(Token, File.ReadAllText(path));
        Assert.Contains(SecretJson.Prefix, File.ReadAllText(path));
        SecretStore.ResetCache(_root);   // as after a restart
        Assert.Contains(Token, Read(path, read));

        var backups = new BackupService(new AppPaths(_root), () => 10);
        var backup = backups.Create("manual").Path;
        using (var zip = ZipFile.OpenRead(backup))
        {
            Assert.Contains(zip.Entries, e => e.Name == file);
            foreach (var entry in zip.Entries)
            {
                Assert.False(entry.Name.StartsWith(SecretStore.FileName, StringComparison.OrdinalIgnoreCase), entry.FullName);
                using var text = new StreamReader(entry.Open());
                Assert.DoesNotContain(Token, text.ReadToEnd());
            }
        }
        backups.RestoreNow(backup);   // on this PC the stored token stays
        SecretStore.ResetCache(_root);
        Assert.Contains(Token, Read(path, read));

        if (!copied) return;
        var copy = catalog.Create("Second", copyFrom: catalog.Active.Id, parts: ProfileParts.AppsAndDevices);
        SecretStore.ResetCache(_root);
        var copyPath = Path.Combine(catalog.FolderOf(copy.Id), file);
        Assert.DoesNotContain(Token, File.ReadAllText(copyPath));
        Assert.Contains(Token, Read(copyPath, read));
    }

    private string Read<T>(string path, Func<T, string> read) where T : class, new()
    {
        using var file = new JsonFile<T>(path, _log);
        return read(file.Value);
    }
}
