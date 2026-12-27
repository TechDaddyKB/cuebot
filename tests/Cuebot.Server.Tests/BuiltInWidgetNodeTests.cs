using System.Text.Json.Nodes;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Server.Tests;

/// <summary>
/// Cuebot's built-in widgets (their real widget.js in node, <see cref="WidgetNode"/>): community gifts counted once,
/// video alerts muted, community gift receivers skipped, Patreon tier names, StreamElements tips by platform, alert ids
/// for speech, burst stars that go, short added time and a giveaway winner that stays.
/// </summary>
public sealed class BuiltInWidgetNodeTests
{
    /// <summary>A community gift of 5: the gift's own alert, then one alert per receiver.</summary>
    private const string GiftBomb = """
        H.event("subscriber-latest", { name: "Gifter", amount: 5, bulkGifted: true, gifted: true });
        for (let i = 0; i < 5; i++) H.event("subscriber-latest", { name: "Viewer" + i, sender: "Gifter", amount: 1, gifted: true, isCommunityGift: true });
        """;

    private static async Task<JsonNode> AlertBox(string body, Action<JsonObject>? change = null)
    {
        var alerts = JsonNode.Parse(BuiltInWidgets.AlertBox().Fields)!["alerts"]!["value"]!.AsObject();
        change?.Invoke(alerts);
        return await WidgetNode.RunAsync(BuiltInWidgets.AlertBox().Js, $"const alerts = {alerts.ToJsonString()};\n{body}");
    }

    [NodeFact]
    public async Task Hype_cup_counts_a_community_gift_once()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("hypecup"), """
            H.load({ perSub: 3, maxPerEvent: 100, capacity: 150 });
            await H.settle();
            """ + GiftBomb + """
            const last = H.sets[H.sets.length - 1];
            return { balls: last[1].kinds.length };
            """);
        Assert.Equal(15, result["balls"]!.GetValue<int>());   // 5 gifts × 3, not 5 × 3 + 5 × 3
    }

    [NodeFact]
    public async Task Hype_boss_counts_a_community_gift_once()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("hypeboss"), """
            H.load({ perSub: 100, startHp: 1000, bossName: "Streamer" });
            await H.settle();
            """ + GiftBomb + """
            const last = H.sets[H.sets.length - 1][1];
            return { hp: last.hp, level: last.level };
            """);
        Assert.Equal((500, 1), (result["hp"]!.GetValue<int>(), result["level"]!.GetValue<int>()));
    }

    [NodeFact]
    public async Task Emote_rain_bursts_a_community_gift_once_and_a_rumble_bundle_in_full()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("emoterain"), """
            H.load({ alertBursts: true, burstSub: 2, maxOnScreen: 1000, fallback: "/assets/heart.png" });
            const before = H.timers.length;
            """ + GiftBomb + """
            const bomb = H.timers.length - before;
            H.event("subscriber-latest", { name: "Rumbler", amount: 5, bulkGifted: true, gifted: true });   // Rumble: the bundle only
            return { bomb, rumble: H.timers.length - before - bomb };
            """);
        Assert.Equal((10, 10), (result["bomb"]!.GetValue<int>(), result["rumble"]!.GetValue<int>()));
    }

    [NodeFact]
    public async Task Mute_silences_a_video_alert_that_is_playing()
    {
        var result = await AlertBox("""
            alerts.types.tip.design.media = "/assets/alert.mp4";
            alerts.types.tip.design.mediaVolume = 50;
            H.load({ alerts });
            H.event("tip-latest", { name: "CozyCass", amount: 5, currency: "USD" });
            const video = H.created.find((e) => e.tagName === "VIDEO");
            const before = video.muted;
            H.event("alertService:toggleSound", { muted: true });
            const muted = video.muted;
            H.event("alertService:toggleSound", { muted: false });
            return { before, muted, after: video.muted };
            """);
        Assert.Equal((false, true, false), (result["before"]!.GetValue<bool>(), result["muted"]!.GetValue<bool>(), result["after"]!.GetValue<bool>()));
    }

    [NodeFact]
    public async Task Community_gift_receivers_can_be_skipped()
    {
        var result = await AlertBox("""
            H.load({ alerts });
            """ + GiftBomb + """
            return { shown: H.appended.length, released: H.released };
            """, alerts => alerts["types"]!["subscriber"]!["skipCommunityReceivers"] = true);
        // The gift's own alert plays; the 5 receivers' alerts release the queue at once.
        Assert.Equal((1, 5), (result["shown"]!.GetValue<int>(), result["released"]!.GetValue<int>()));

        var all = await AlertBox("H.load({ alerts });\n" + GiftBomb + "return { shown: H.appended.length };");
        Assert.Equal(6, all["shown"]!.GetValue<int>());   // off (the default): every receiver has an alert
    }

    [NodeFact]
    public async Task Tier_names_platform_providers_and_alert_ids_reach_the_alert()
    {
        var result = await AlertBox("""
            alerts.types.subscriber.design.template = "{name} joined {tierName}";
            alerts.types.subscriber.design.tts = true;
            alerts.types.subscriber.design.ttsText = "{name}";
            alerts.types.tip.variations = [{ name: "SE", enabled: true, param: "platform", op: "is", value: "streamelements",
              design: Object.assign({}, alerts.types.tip.design, { template: "SE tip from {name}" }) }];
            H.load({ alerts });
            const headline = () => H.created.filter((e) => e.className === "headline").pop().innerHTML;
            H.event("subscriber-latest", { _id: "a1", name: "Pat", amount: 1, tier: "1000", tierName: "Gold Patron", service: "patreon" });
            const tier = headline();
            H.event("event:skip", {});
            H.event("tip-latest", { name: "CozyCass", amount: 5, currency: "USD", service: "donations", provider: "StreamElements" });
            const se = headline();
            H.event("event:skip", {});
            H.event("tip-latest", { name: "Lee", amount: 5, currency: "USD", service: "donations", provider: "Streamlabs" });
            return { tier, se, other: headline(), tts: H.sent.filter((m) => m.name === "cuebot_tts").map((m) => m.data.id) };
            """);
        Assert.Contains("Gold Patron", result["tier"]!.GetValue<string>());
        Assert.StartsWith("SE tip from", result["se"]!.GetValue<string>());
        Assert.DoesNotContain("SE tip", result["other"]!.GetValue<string>());
        Assert.Equal("a1", Assert.Single(result["tts"]!.AsArray())!.GetValue<string>());
    }

    [NodeFact]
    public async Task Burst_stars_go_again_when_there_is_no_wind()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("seasonal"), """
            let saves = 0;
            const canvas = H.byId.seasonal || document.getElementById("seasonal");
            canvas.clientWidth = 800; canvas.clientHeight = 600;
            canvas.getContext = () => new Proxy({}, { get: (t, k) => k === "save" ? () => { saves++; } : () => {} });
            H.load({ effect: "stars", density: 10, burst: true, burstSize: 60, wind: 0, speed: 1 });
            for (let i = 0; i < 10; i++) H.event("follower-latest", { name: "F" + i });
            const count = () => { saves = 0; H.tick(50); return saves; };
            const during = count();
            for (let i = 0; i < 200; i++) H.tick(50);   // 10 s
            return { during, after: count() };
            """);
        Assert.Equal(610, result["during"]!.GetValue<int>());
        Assert.Equal(10, result["after"]!.GetValue<int>());   // only the stars that were always there
    }

    [NodeFact]
    public async Task Added_subathon_time_is_shown_short()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("subathon"), """
            const timer = (added) => ({ "cuebot-subathon": { timers: [{ id: "t1", name: "Main", state: "running", added, remaining: 3600, endsAt: H.clock + 3600000 }] } });
            H.load({ showAdded: true }, { session: { data: timer(0) } });
            H.session(timer(300));
            H.session(timer(345));
            H.session(timer(345 + 3600));
            return H.created.filter((e) => e.className === "popup").map((e) => e.textContent);
            """);
        Assert.Equal(["+5:00", "+45", "+1:00:00"], result.AsArray().Select(n => n!.GetValue<string>()));
    }

    [NodeFact]
    public async Task A_giveaway_winner_stays_after_a_reload_when_kept_until_the_next_giveaway()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("giveaway"), """
            const drawn = { id: "g1", title: "A game", status: "drawn", command: "!join", entrants: 3, names: ["Ann", "Bob", "Cy"], winners: [{ name: "Bob" }] };
            H.load({ hideAfter: 0 }, { giveaway: drawn });
            const keep = !H.byId.giveaway.classes.has("hidden");
            H.load({ hideAfter: 30 }, { giveaway: drawn });
            return { keep, timed: !H.byId.giveaway.classes.has("hidden") };
            """);
        Assert.True(result["keep"]!.GetValue<bool>());
        Assert.False(result["timed"]!.GetValue<bool>());   // kept for 30 s from the draw, which this page did not see
    }

    private const string QueueSetup = """
        const viewer = (id, name) => ({ id, name: name || "V" + id, platform: "Twitch" });
        const queue = (open, total, ...ids) => ({ open, total, viewers: ids.map((id) => viewer(id)) });
        const row = (el) => el.children.map((c) => c.textContent).filter((t) => t).join(" ");
        const rows = () => H.byId["queue-list"].children.map((el) => row(el) + (el.classes.has("leaving") ? " (goes)" : "") + (el.classes.has("entering") ? " (new)" : "")).join(", ");
        const fields = { title: "Play along", maxItems: 3, showNumbers: true, showTotal: true, joinText: "Type !join", closedText: "Closed", moreText: "and {count} more", animationIn: "slide", animationOut: "fade", animationSeconds: 0.5 };
        """;

    [NodeFact]
    public async Task The_viewer_queue_starts_as_it_is_and_follows_every_change()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("viewerqueue"), QueueSetup + """
            H.load(fields, { queue: queue(true, 5, "a", "b", "c", "d", "e") });
            const text = (id) => H.byId[id].textContent;
            const start = [rows(), text("queue-title"), text("queue-total"), text("queue-note"), text("queue-more")];
            const b = H.byId["queue-list"].children[1];
            H.event("cuebot-queue", queue(true, 4, "b", "c", "d", "e"));   // the first one plays
            const going = rows();
            H.advance(500);
            const gone = rows();
            H.event("cuebot-queue", queue(true, 4, "d", "b", "c", "e"));   // moved: the same rows, not animated
            const moved = rows();
            const same = H.byId["queue-list"].children[1] === b;
            H.event("cuebot-queue", queue(false, 1, "b"));
            H.advance(500);
            const closed = [rows(), text("queue-note"), text("queue-more"), String(H.byId.queue.classes.has("hidden"))];
            H.event("cuebot-queue", queue(false, 0));
            return { start, going, gone, moved, same, closed, hidden: H.byId.queue.classes.has("hidden") };
            """);
        Assert.Equal(["1. Va, 2. Vb, 3. Vc", "Play along", "5", "Type !join", "and 2 more"], result["start"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal("1. Va (goes), 1. Vb, 2. Vc, 3. Vd (new)", result["going"]!.GetValue<string>());
        Assert.Equal("1. Vb, 2. Vc, 3. Vd", result["gone"]!.GetValue<string>());
        Assert.Equal("1. Vd, 2. Vb, 3. Vc", result["moved"]!.GetValue<string>());
        Assert.True(result["same"]!.GetValue<bool>());
        Assert.Equal(["1. Vb", "Closed", "", "false"], result["closed"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.True(result["hidden"]!.GetValue<bool>());
    }

    [NodeFact]
    public async Task Names_in_the_viewer_queue_are_only_text()
    {
        var js = WidgetNode.BuiltIn("viewerqueue");
        Assert.DoesNotContain("innerHTML", js);
        Assert.DoesNotContain("insertAdjacentHTML", js);
        var result = await WidgetNode.RunAsync(js, QueueSetup + """
            H.load(fields, { queue: { open: true, total: 1, viewers: [viewer("a", "<img src=x onerror=alert(1)>{count}")] } });
            return rows();
            """);
        Assert.Equal("1. <img src=x onerror=alert(1)>{count}", result.GetValue<string>());
    }

    [NodeFact]
    public async Task The_viewer_queue_shows_made_up_names_only_in_the_editor()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("viewerqueue"), QueueSetup + """
            H.load(fields, { queue: queue(false, 0) });
            const live = rows();
            H.load(fields, { queue: queue(false, 0), overlay: { isEditorMode: true } });
            return { live, editor: rows() };
            """);
        Assert.Equal("", result["live"]!.GetValue<string>());
        Assert.Equal("1. PixelPanda, 2. NightOwlNora, 3. CozyCass", result["editor"]!.GetValue<string>());
    }

    [NodeFact]
    public async Task A_poll_result_stays_after_a_reload_when_kept_until_the_next_one()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("poll"), """
            const ended = { source: "cuebot", kind: "poll", id: "p1", title: "Snack?", status: "ended", winner: 0,
              choices: [{ id: "1", title: "Chips", votes: 3, points: 0, percent: 75 }, { id: "2", title: "Fruit", votes: 1, points: 0, percent: 25 }] };
            H.load({ hideAfter: 0 }, { polls: [ended] });
            const keep = !H.byId.poll.classes.has("hidden");
            H.load({ hideAfter: 20 }, { polls: [ended] });
            return { keep, timed: !H.byId.poll.classes.has("hidden") };
            """);
        Assert.True(result["keep"]!.GetValue<bool>());
        Assert.False(result["timed"]!.GetValue<bool>());   // kept for 20 s from the end, which this page did not see
    }

    [NodeFact]
    public async Task An_alert_is_shown_for_at_most_the_designers_120_seconds()
    {
        var result = await AlertBox("""
            alerts.types.tip.design.duration = 9999;
            H.load({ alerts });
            const start = H.clock;
            H.event("tip-latest", { name: "CozyCass", amount: 5, currency: "USD" });
            return { exitAfter: (H.timers[H.timers.length - 1].at - start) / 1000 };
            """);
        Assert.Equal(120, result["exitAfter"]!.GetValue<double>());
    }

    [NodeFact]
    public async Task Chat_box_money_without_a_currency_uses_the_streamers()
    {
        var result = await WidgetNode.RunAsync(BuiltInWidgets.ChatBox().Js, """
            H.load({ showAlerts: true }, { currency: { code: "EUR", name: "Euro", symbol: "€" } });
            H.event("tip-latest", { name: "CozyCass", amount: 5 });
            return H.created.filter((e) => /tipped/.test(e.textContent || "")).map((e) => e.textContent);
            """);
        Assert.Contains("€", Assert.Single(result.AsArray())!.GetValue<string>());
    }

    [Fact]
    public void The_media_player_does_not_send_youtubes_retired_modestbranding() =>
        Assert.DoesNotContain("modestbranding", WidgetNode.BuiltIn("media"));

    [NodeFact]
    public async Task A_queue_place_can_change_its_name_and_platform_without_reloading()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.BuiltIn("viewerqueue"), QueueSetup + """
            H.load({ ...fields, showPlatform: true }, { queue: queue(true, 1, "a") });
            H.event("cuebot-queue", { open: true, total: 1, viewers: [{ id: "a", name: "<New>", platform: "Kick" }] });
            return rows();
            """);
        Assert.Equal("1. <New> Kick", result.GetValue<string>());
    }
}
