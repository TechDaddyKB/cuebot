using System.Text.Json;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Webhooks;

namespace Cuebot.Webhooks.Services;

/// <summary>
/// Buy Me a Coffee (dashboard → Integrations → Webhooks). The body is JSON,
/// <c>{ event_id, type, live_mode, created, attempt, data }</c>, signed with the webhook's signing secret:
/// <c>x-signature-sha256</c> is the hex HMAC-SHA256 of the raw body. <c>live_mode: false</c> marks the dashboard's test
/// events. <c>event_id</c> names one delivery attempt (and is 1 for every test), so a retry is recognised by the payment
/// or subscription id instead. Renewals of memberships and monthly support are not sent.
/// <para>
/// Privacy: a hidden note is not in %message%, only in %privateMessage%. The supporter's e-mail address, a commission's
/// shipping address, answers and attachments, and the fees never become arguments (do not flatten the whole payload).
/// </para>
/// </summary>
public sealed class BuyMeACoffeeWebhookHandler(JsonFile<WebhooksSettings> settings, EventBus bus, AppLog log)
    : WebhookServiceBase(settings, bus, log)
{
    public const string Route = "buymeacoffee";

    /// <summary>What Buy Me a Coffee calls a supporter without a name.</summary>
    internal const string NoName = "Someone";

    /// <summary>An event that arrives longer than this after it happened is marked isReplay (a retry, or kept by the relay).</summary>
    internal static readonly TimeSpan LateAfter = TimeSpan.FromMinutes(10);

    public override string Service => Route;
    public override string DisplayName => "Buy Me a Coffee";
    public WebhookServiceSettings Settings => SettingsFile.Value.BuyMeACoffee;
    public override bool Enabled => Settings.Enabled;
    public override bool IsConfigured => Settings.Secret.Trim().Length > 0;
    protected override string SecretName => "Buy Me a Coffee signing secret";
    public override IReadOnlyList<string> TestEventKinds => [.. Samples.Keys];

    /// <summary>Now, for telling late deliveries; tests set their own.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    private protected override bool Verify(WebhookDelivery delivery) =>
        WebhookVerification.CheckHmacSha256Hex(Settings.Secret.Trim(), delivery.Body, delivery.Header("X-Signature-Sha256"));

    private protected override IReadOnlyList<WebhookEvent> Map(WebhookDelivery delivery)
    {
        var root = JsonReaders.ParseBody(delivery.BodyText);
        if (Map(root, isTest: false) is not { } e) return [];
        // Every click on "Send test event" may carry the same ids: only the delivery id tells a retry from a second click.
        if (e.Args["isTest"] is true) return [e];

        var created = (long)root.Number("created");
        var delay = created > 0 ? Clock.GetUtcNow().ToUnixTimeSeconds() - created : 0;
        e.Args["isReplay"] = delay > LateAfter.TotalSeconds;
        e.Args["delaySeconds"] = Math.Max(0, delay);
        return [e with { Keys = e.Keys.Count > 0 ? e.Keys : [WebhookVerification.BodyHash(delivery.Body)] }];
    }

    private protected override IReadOnlyList<WebhookEvent>? Sample(string kind) =>
        Samples.TryGetValue(kind, out var json) && Map(JsonReaders.ParseBody(json), isTest: true) is { } e ? [e] : null;

    internal static string? EventType(string type) => type.Trim().ToLowerInvariant() switch
    {
        "donation.created" => BuyMeACoffeeEventTypes.Donation,
        "extra_purchase.created" => BuyMeACoffeeEventTypes.ShopOrder,
        "extra_purchase.updated" => BuyMeACoffeeEventTypes.ShopOrderUpdated,
        "commission_order.created" => BuyMeACoffeeEventTypes.Commission,
        "wishlist_payment.created" => BuyMeACoffeeEventTypes.WishlistPayment,
        "donation.refunded" or "extra_purchase.refunded" or "commission_order.refunded" or "wishlist_payment.refunded" => BuyMeACoffeeEventTypes.Refunded,
        "membership.started" => BuyMeACoffeeEventTypes.MembershipStarted,
        "membership.updated" => BuyMeACoffeeEventTypes.MembershipUpdated,
        "membership.paused" => BuyMeACoffeeEventTypes.MembershipPaused,
        "membership.cancelled" => BuyMeACoffeeEventTypes.MembershipCancelled,
        "recurring_donation.started" => BuyMeACoffeeEventTypes.MonthlySupportStarted,
        "recurring_donation.updated" => BuyMeACoffeeEventTypes.MonthlySupportUpdated,
        "recurring_donation.cancelled" => BuyMeACoffeeEventTypes.MonthlySupportCancelled,
        _ => null,
    };

    internal static WebhookEvent? Map(JsonElement root, bool isTest)
    {
        var kind = root.Str("type").Trim().ToLowerInvariant();
        if (EventType(kind) is not { } type) return null;
        var data = root.Child("data") ?? throw new FormatException("No data in the Buy Me a Coffee payload");
        isTest |= root.Child("live_mode") is { ValueKind: JsonValueKind.False };

        var a = NewArgs();
        var name = data.Str("supporter_name").Trim();
        var note = data.Str("support_note").Trim();
        // "true" / "false" as text on payments, a real boolean on subscriptions.
        var hidden = data.Bool("note_hidden");
        Common(a, name.Length > 0 ? name : NoName, data.Number("amount"), data.Str("currency").Trim().ToUpperInvariant(), hidden ? "" : note, isTest);
        a["isPublic"] = !hidden;
        if (hidden && note.Length > 0) a["privateMessage"] = note;   // for the streamer's own records, never on stream
        a["eventType"] = kind;
        a["supporterId"] = data.Str("supporter_id");
        var id = data.Str("id");
        a["id"] = id;
        a["isReplay"] = false;
        a["delaySeconds"] = 0L;

        if (kind.StartsWith("membership.", StringComparison.Ordinal) || kind.StartsWith("recurring_donation.", StringComparison.Ordinal))
            Subscription(a, data);
        else
            Payment(a, data, kind);

        // One payment is made, or refunded, once. A subscription can change more than once, each at its own time.
        IReadOnlyList<string> keys = id.Length == 0 ? []
            : kind.EndsWith(".created", StringComparison.Ordinal) || kind.EndsWith(".refunded", StringComparison.Ordinal) || kind.EndsWith(".started", StringComparison.Ordinal)
                ? [$"{kind}:{id}"]
                : [$"{kind}:{id}:{root.Str("created")}"];
        return new WebhookEvent(type, isTest ? [] : keys, a);
    }

    private static void Subscription(Dictionary<string, object?> a, JsonElement data)
    {
        a["tier"] = data.Str("membership_level_name");
        a["interval"] = data.Str("duration_type");   // month or year
        a["status"] = data.Str("status");
        a["isPaused"] = data.Bool("paused");
        a["endsAtPeriodEnd"] = data.Bool("cancel_at_period_end");
        a["startedAt"] = Time(data, "started_at");
        a["periodEnd"] = Time(data, "current_period_end");
    }

    private static void Payment(Dictionary<string, object?> a, JsonElement data, string kind)
    {
        a["transactionId"] = data.Str("transaction_id");
        if (kind.EndsWith(".refunded", StringComparison.Ordinal))
            a["refundOf"] = kind.Split('.')[0] switch
            {
                "extra_purchase" => "Shop order",
                "commission_order" => "Commission",
                "wishlist_payment" => "Wishlist",
                _ => "Donation",
            };
        switch (kind.Split('.')[0])
        {
            case "donation":
                a["coffees"] = (int)data.Number("coffee_count");
                a["coffeePrice"] = (decimal)data.Number("coffee_price");
                break;
            case "extra_purchase":
                var items = data.Items("extras").ToArray();
                for (var i = 0; i < items.Length; i++)
                {
                    a[$"item{i}"] = items[i].Str("title");
                    a[$"item{i}.quantity"] = items[i].Has("quantity") ? items[i].Number("quantity") : 1.0;
                    a[$"item{i}.price"] = (decimal)items[i].Number("amount");
                }
                a["itemCount"] = items.Length;
                a["items"] = string.Join(", ", items.Select(i => i.Str("title")).Where(t => t.Length > 0));
                break;
            case "commission_order":
                a["item"] = data.PathStr("commission.name");
                a["items"] = a["item"];
                break;
            case "wishlist_payment":
                a["item"] = data.PathStr("wishlist.title");
                a["wishlistPrice"] = (decimal)data.PathNumber("wishlist.price");
                a["wishlistPaid"] = (decimal)data.PathNumber("wishlist.total_paid");
                a["isCompleted"] = data.Child("wishlist") is { } wishlist && wishlist.Bool("completed");
                break;
        }
    }

    /// <summary>Unix seconds as a local time (like the other services), or null.</summary>
    private static DateTime? Time(JsonElement data, string name)
    {
        var seconds = data.Number(name);
        return seconds is > 0 and < 253402300800 ? DateTimeOffset.FromUnixTimeSeconds((long)seconds).LocalDateTime : null;
    }

    private static string Json(string type, string data) =>
        $$"""{"event_id":1,"live_mode":false,"created":1719825600,"attempt":1,"data":{"id":98765,{{data}} },"type":"{{type}}"}""";

    private const string Supporter = """
        "supporter_name":"Alex","supporter_name_type":"default","supporter_id":42,"supporter_email":"alex@example.com",
        "support_note":"Keep up the great work!","note_hidden":"false","currency":"USD"
        """;

    private const string Gold = Supporter + """
        ,"amount":5.0,"object":"membership","duration_type":"month","paused":"false","cancel_at_period_end":"false",
        "started_at":1719825600,"current_period_end":1722504000,"membership_level_id":7,"membership_level_name":"Gold supporter"
        """;

    private const string Monthly = Supporter + """
        ,"amount":5.0,"object":"recurring_donation","duration_type":"month","paused":"false","cancel_at_period_end":"false",
        "started_at":1719825600,"current_period_end":1722504000
        """;

    private const string Coffees = Supporter + ""","amount":15.0,"coffee_count":3,"coffee_price":5.0,"transaction_id":"pi_test" """;

    internal static readonly IReadOnlyDictionary<string, string> Samples = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["donation"] = Json("donation.created", Coffees),
        ["shopOrder"] = Json("extra_purchase.created", Supporter + ""","amount":12.0,"transaction_id":"pi_test","extras":[{"id":1,"title":"Sticker pack","amount":6.0,"quantity":2,"currency":"USD"}]"""),
        ["shopOrderUpdated"] = Json("extra_purchase.updated", Supporter + ""","amount":12.0,"transaction_id":"pi_test","extras":[{"id":1,"title":"Sticker pack","amount":6.0,"quantity":2,"currency":"USD"}]"""),
        ["commission"] = Json("commission_order.created", Supporter + ""","amount":40.0,"transaction_id":"pi_test","commission":{"id":3,"name":"Pet portrait"}"""),
        ["wishlistPayment"] = Json("wishlist_payment.created", Supporter + ""","amount":25.0,"transaction_id":"pi_test","wishlist":{"id":4,"title":"New microphone","price":100.0,"total_paid":75.0,"completed":false}"""),
        ["refunded"] = Json("donation.refunded", Coffees),
        ["membershipStarted"] = Json("membership.started", Gold + ""","status":"active" """),
        ["membershipUpdated"] = Json("membership.updated", Gold + ""","status":"active" """),
        ["membershipPaused"] = Json("membership.paused", Gold.Replace("\"paused\":\"false\"", "\"paused\":\"true\"", StringComparison.Ordinal) + ""","status":"paused" """),
        ["membershipCancelled"] = Json("membership.cancelled", Gold + ""","status":"canceled" """),
        ["monthlySupportStarted"] = Json("recurring_donation.started", Monthly + ""","status":"active" """),
        ["monthlySupportUpdated"] = Json("recurring_donation.updated", Monthly + ""","status":"active" """),
        ["monthlySupportCancelled"] = Json("recurring_donation.cancelled", Monthly + ""","status":"canceled" """),
    };
}
