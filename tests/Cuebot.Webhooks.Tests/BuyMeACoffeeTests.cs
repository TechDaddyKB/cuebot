using System.Text;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Webhooks;
using Cuebot.Webhooks.Services;
using Cuebot.Webhooks.Tests.Support;

namespace Cuebot.Webhooks.Tests;

/// <summary>Buy Me a Coffee, with the payload shapes from its published webhook specification.</summary>
public sealed class BuyMeACoffeeTests : IDisposable
{
    private const string Secret = "bmc-test-secret";
    private readonly Harness _h = new();
    private readonly BuyMeACoffeeWebhookHandler _bmc;
    private readonly long _now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public BuyMeACoffeeTests() => _bmc = new BuyMeACoffeeWebhookHandler(_h.Settings, _h.Bus, _h.Log) { Settings = { Secret = Secret } };

    public void Dispose() => _h.Dispose();

    private string Body(string type, string data, int eventId = 501, bool live = true, long? created = null) =>
        $$"""{"event_id":{{eventId}},"type":"{{type}}","live_mode":{{(live ? "true" : "false")}},"created":{{created ?? _now}},"attempt":1,"data":{ {{data}} } }""";

    private const string Donation = """
        "id":77,"amount":15,"currency":"USD","coffee_count":3,"coffee_price":5,"transaction_id":"pi_1","supporter_name":"Rae",
        "supporter_id":9,"supporter_email":"rae@private.example","support_note":"Great show","note_hidden":"false","application_fee":"0.75"
        """;

    private static WebhookDelivery Signed(string body, string secret = Secret) => Harness.Delivery("buymeacoffee", body,
        new Dictionary<string, string> { ["X-Signature-Sha256"] = WebhookVerification.HmacSha256Hex(secret, Encoding.UTF8.GetBytes(body)) });

    private BotEvent Send(string type, string data, bool live = true, long? created = null)
    {
        var before = _h.Published.Count;
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(Body(type, data, live: live, created: created))));
        Assert.Equal(before + 1, _h.Published.Count);
        return _h.Published.Last();
    }

    [Fact]
    public void Only_a_body_signed_with_the_signing_secret_is_accepted()
    {
        var body = Body("donation.created", Donation);
        Assert.Equal(WebhookOutcome.Rejected, _bmc.Handle(Harness.Delivery("buymeacoffee", body)));
        Assert.Equal(WebhookOutcome.Rejected, _bmc.Handle(Signed(body, "other")));
        Assert.Equal(WebhookOutcome.Rejected, _bmc.Handle(Signed(body) with { Body = Encoding.UTF8.GetBytes(body.Replace("15", "99", StringComparison.Ordinal)) }));
        _bmc.Settings.Secret = "";
        Assert.False(_bmc.IsConfigured);
        Assert.Equal(WebhookOutcome.NotConfigured, _bmc.Handle(Signed(body, "")));
        Assert.Empty(_h.Published);
        _bmc.Settings.Secret = Secret;
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(body)));
    }

    [Fact]
    public void A_donation_has_the_coffees_and_nothing_private()
    {
        var a = Send("donation.created", Donation).Args;
        Assert.Equal(("Rae", 15.0, "USD", "Great show", false), (a["user"], Convert.ToDouble(a["amount"]), a["currency"], a["message"], a["isTest"]));
        Assert.Equal((3, 5m, "pi_1", true, false), (a["coffees"], a["coffeePrice"], a["transactionId"], a["isPublic"], a["isReplay"]));
        Assert.DoesNotContain(a.Values, v => v?.ToString()?.Contains("private.example", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(a.Values, v => v?.ToString() == "0.75");
    }

    [Theory]
    [InlineData("\"true\"")]   // text on payments
    [InlineData("true")]       // a real boolean on subscriptions
    public void A_hidden_note_is_only_in_privateMessage(string hidden)
    {
        var e = Send("donation.created", Donation.Replace("\"note_hidden\":\"false\"", "\"note_hidden\":" + hidden, StringComparison.Ordinal));
        Assert.Equal(("", false, "Great show"), (e.Args["message"], e.Args["isPublic"], e.Args["privateMessage"]));
        Assert.DoesNotContain("Great show", WebhookOverlayAdapter.All().Single(x => x.Service == "buymeacoffee").ToAlert(e)!.Event.ToJsonString());
        Assert.Null(WebhookChatAdapter.Describe(e)!.Detail);
    }

    [Fact]
    public void A_supporter_without_a_name_is_someone() =>
        Assert.Equal("Someone", Send("donation.created", Donation.Replace("\"Rae\"", "null", StringComparison.Ordinal)).Args["user"]);

    [Fact]
    public void A_commissions_address_and_answers_never_become_arguments()
    {
        var a = Send("commission_order.created", """
            "id":5,"amount":40,"currency":"USD","supporter_name":"Rae","commission":{"id":3,"name":"Pet portrait"},
            "shipping_address":{"line1":"1 Hidden Street"},"answers":[{"question":"Name?","answer":"Hidden answer"}]
            """).Args;
        Assert.Equal("Pet portrait", a["item"]);
        Assert.DoesNotContain(a.Values, v => v?.ToString()?.Contains("Hidden", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Orders_and_wishlist_payments_name_what_was_bought()
    {
        var order = Send("extra_purchase.created", """
            "id":6,"amount":18,"currency":"EUR","supporter_name":"Rae","extras":[{"id":1,"title":"Stickers","amount":6,"quantity":2},{"id":2,"title":"Print","amount":6}]
            """).Args;
        Assert.Equal((2, "Stickers, Print", "Stickers", 2.0, 1.0), (order["itemCount"], order["items"], order["item0"], order["item0.quantity"], order["item1.quantity"]));
        var wish = Send("wishlist_payment.created", """
            "id":7,"amount":25,"currency":"USD","supporter_name":"Rae","wishlist":{"id":4,"title":"Microphone","price":100,"total_paid":100,"completed":true}
            """).Args;
        Assert.Equal(("Microphone", 100m, 100m, true), (wish["item"], wish["wishlistPrice"], wish["wishlistPaid"], wish["isCompleted"]));
    }

    [Fact]
    public void A_retry_runs_once_and_a_second_change_of_a_membership_runs_again()
    {
        // A retry is a new event_id with the same payment.
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(Body("donation.created", Donation, eventId: 1))));
        Assert.Equal(WebhookOutcome.Ignored, _bmc.Handle(Signed(Body("donation.created", Donation, eventId: 2))));
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(Body("donation.refunded", Donation, eventId: 3))));
        const string member = """ "id":8,"amount":5,"currency":"USD","supporter_name":"Rae","membership_level_name":"Gold" """;
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(Body("membership.updated", member, 4, created: _now - 60))));
        Assert.Equal(WebhookOutcome.Ignored, _bmc.Handle(Signed(Body("membership.updated", member, 5, created: _now - 60))));
        Assert.Equal(WebhookOutcome.Handled, _bmc.Handle(Signed(Body("membership.updated", member, 6, created: _now))));
        Assert.Equal(4, _h.Published.Count);
    }

    [Fact]
    public void Buy_Me_a_Coffees_own_test_events_are_tests_and_each_click_runs()
    {
        Assert.Equal(true, Send("donation.created", Donation, live: false).Args["isTest"]);
        Assert.Equal(true, Send("donation.created", Donation, live: false).Args["isTest"]);
    }

    [Fact]
    public void A_late_payment_is_a_replay()
    {
        var late = Send("donation.created", Donation, created: _now - 3600);
        Assert.Equal(true, late.Args["isReplay"]);
        Assert.InRange((long)late.Args["delaySeconds"]!, 3600, 3660);
        var trigger = new BuyMeACoffeeTriggers().GetTriggers().Single(t => t.TypeId == BuyMeACoffeeEventTypes.Donation);
        bool Matches(string skip) => trigger.Matches(late, new TriggerDefinition(), ParameterValues.From(trigger.Parameters, new Dictionary<string, string> { ["skipLate"] = skip }), new Dictionary<string, object?>());
        Assert.True(Matches("false"));
        Assert.False(Matches("true"));
    }

    [Theory]
    [InlineData("donation", "tip-latest")]
    [InlineData("wishlistPayment", "tip-latest")]
    [InlineData("shopOrder", "merch-latest")]
    [InlineData("commission", "merch-latest")]
    [InlineData("membershipStarted", "subscriber-latest")]
    [InlineData("monthlySupportStarted", "subscriber-latest")]
    [InlineData("shopOrderUpdated", null)]
    [InlineData("refunded", null)]
    [InlineData("membershipUpdated", null)]
    [InlineData("membershipPaused", null)]
    [InlineData("membershipCancelled", null)]
    [InlineData("monthlySupportUpdated", null)]
    [InlineData("monthlySupportCancelled", null)]
    public void Each_test_event_runs_its_trigger_and_shows_the_right_alert(string kind, string? listener)
    {
        Assert.Contains(kind, _bmc.TestEventKinds);
        Assert.True(_bmc.SendTestEvent(kind));
        var e = Assert.Single(_h.Published);
        Assert.Equal("buymeacoffee." + kind, e.Type);
        Assert.Equal(true, e.Args["isTest"]);
        Assert.Contains(new BuyMeACoffeeTriggers().GetTriggers(), t => t.TypeId == e.Type);
        Assert.Equal(listener, WebhookOverlayAdapter.All().Single(x => x.Service == "buymeacoffee").ToAlert(e)?.Listener);
        // A refund is shown in the feed but is no new money.
        var item = WebhookChatAdapter.Describe(e);
        Assert.Equal(listener is not null || kind == "refunded", item is not null);
        Assert.Equal(listener is not null, item?.Spend is not null);
    }

    [Fact]
    public void An_event_type_it_does_not_know_is_ignored_and_a_body_without_data_fails()
    {
        Assert.Equal(WebhookOutcome.Ignored, _bmc.Handle(Signed(Body("newsletter.sent", Donation))));
        Assert.NotEqual(WebhookOutcome.Handled, _bmc.Handle(Signed("""{"type":"donation.created","live_mode":true}""")));
        Assert.Empty(_h.Published);
    }
}
