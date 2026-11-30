using Cuebot.Core.Storage;
using Cuebot.Core.Webhooks;
using Cuebot.Webhooks.Services;
using Cuebot.Webhooks.Tests.Support;

namespace Cuebot.Webhooks.Tests;

/// <summary>Throne's URL token is optional, but one that was set is never dropped because it cannot be read.</summary>
public sealed class ThroneTokenTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cuebot-throne-" + Guid.NewGuid().ToString("N"));
    private readonly ThroneSigner _key = new();
    private readonly Harness _h = new();

    public ThroneTokenTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _h.Dispose();
        SecretStore.ResetCache(_dir);
        Directory.Delete(_dir, recursive: true);
    }

    private JsonFile<WebhooksSettings> Open()
    {
        SecretStore.ResetCache(_dir);
        return new JsonFile<WebhooksSettings>(Path.Combine(_dir, "webhooks.json"), _h.Log);
    }

    private ThroneWebhookHandler Throne(JsonFile<WebhooksSettings> file) => new(file, _h.Bus, _h.Log, _key.PublicKey);

    private WebhookDelivery Gift(string path = "") => _key.Delivery(Harness.Data("throne-gift-purchased.json"), path: path, id: Guid.NewGuid().ToString("N"));

    [Fact]
    public void A_token_that_is_gone_refuses_deliveries_at_every_later_start_too()
    {
        using (var file = Open())
        {
            file.Value.Throne.Secret = "my-token";
            file.SaveNow();   // as a version that did not know SecretRequired
        }
        File.Delete(Path.Combine(_dir, SecretStore.FileName));   // restored on another computer
        for (var start = 0; start < 2; start++)
        {
            using var file = Open();
            var throne = Throne(file);
            Assert.Equal(WebhookOutcome.Rejected, throne.Handle(Gift()));
            Assert.Equal(WebhookOutcome.Rejected, throne.Handle(Gift("my-token")));
            Assert.True(throne.Settings.SecretRequired);
        }
        Assert.Contains(_h.Log.Recent(), e => e.Message.Contains("URL token is gone", StringComparison.Ordinal));
        using var fixedFile = Open();
        var handler = Throne(fixedFile);
        handler.Settings.Secret = "new-token";
        Assert.Equal(WebhookOutcome.Handled, handler.Handle(Gift("new-token")));
    }

    [Fact]
    public void Without_a_token_the_signature_alone_is_enough_as_before()
    {
        using var file = Open();
        var throne = Throne(file);
        Assert.False(throne.Settings.SecretRequired);
        Assert.Equal(WebhookOutcome.Handled, throne.Handle(Gift()));
    }
}
