using System.Text.Json.Nodes;

namespace Cuebot.Server.Tests;

/// <summary>
/// The overlay runtime's browser code (editor.js and sl-widget.js, as Cuebot serves them) in node with a stand-in page
/// (<see cref="WidgetNode"/>): the widget editor keeps invalid Fields/Data text, Reset clears what the preview stored,
/// unreadable Data is not overwritten, buttons also send "widget-button"; Streamlabs goals show progress, not the target,
/// and Streamlabs alerts carry their platform.
/// </summary>
public sealed class OverlayRuntimeNodeTests
{
    /// <summary>The editor page: its tabs, the preview frame, and an API that serves <c>code</c> and answers requests.</summary>
    private static string EditorPage(JsonObject code) => $$"""
        window.CUEBOT_EDITOR = { editor: "key", overlayId: "o", layerId: "l", widgetPort: 1, name: "W" };
        globalThis.location = { protocol: "http:", hostname: "h", pathname: "/edit/o/l" };
        const tabs = ["settings", "html", "css", "js", "fields", "data", "cssOverride"].map((t) => { const b = H.element("button"); b.dataset.tab = t; return b; });
        globalThis.TABS = tabs;
        document.querySelectorAll = (sel) => sel === ".tabs button" ? tabs : [];
        globalThis.POSTED = [];
        globalThis.SAVED = [];
        const frame = document.getElementById("preview");
        globalThis.TARGETS = [];
        frame.contentWindow = { postMessage(m, target) { POSTED.push(m); TARGETS.push(target); } };
        const reply = (json) => Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve(json) });
        globalThis.fetch = (url, options) => {
          if (!options || options.method !== "POST") return reply({{code.ToJsonString()}});
          const body = JSON.parse(options.body);
          if (/\/preview\?/.test(url)) return reply({ src: "/p/1", fieldData: {} });
          if (/\/request\?/.test(url)) return reply({ result: "saved in Cuebot" });
          SAVED.push(body);
          return reply({ saved: true });
        };
        """;

    private static JsonObject Code(string fields = "{}", string data = "{}") => new()
    {
        ["html"] = "", ["css"] = "", ["js"] = "", ["fields"] = fields, ["data"] = data, ["cssOverride"] = "",
    };

    /// <summary>Loads the editor and its preview (the frame's load), ready for clicks.</summary>
    private const string Ready = """
        const $ = (id) => document.getElementById(id);
        for (let i = 0; i < 5; i++) await H.settle();
        $("preview").src = "x";
        $("preview").dispatch("load");
        const tab = (name) => TABS.find((b) => b.dataset.tab === name).click();
        const ask = async (id, request, data, origin = "http://h:1") => {
          H.raw("message", { source: $("preview").contentWindow, origin, data: { cuebot: "request", id, request, data } });
          for (let i = 0; i < 5; i++) await H.settle();
          return POSTED.filter((m) => m.type === "response" && m.id === id).pop();
        };
        """;

    [NodeFact]
    public async Task Invalid_fields_or_data_keep_their_tab_and_text()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            tab("data");
            $("code").value = "{\"size\": 3,";   // half typed
            $("code").dispatch("input");
            tab("settings");
            return { text: $("code").value, data: TABS[5].classes.has("active"), settings: $("panel-settings").classes.has("active"),
              status: $("status").textContent };
            """, EditorPage(Code()));
        Assert.Equal("{\"size\": 3,", result["text"]!.GetValue<string>());
        Assert.True(result["data"]!.GetValue<bool>());
        Assert.False(result["settings"]!.GetValue<bool>());
        Assert.Contains("not a JSON object", result["status"]!.GetValue<string>());
    }

    [NodeFact]
    public async Task Reset_forgets_what_the_preview_stored()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            await ask("1", "store_set", { key: "cup", value: 7 });
            const before = (await ask("2", "store_get", { key: "cup" })).result;
            $("emulate-clear").click();   // the preview reloads
            for (let i = 0; i < 5; i++) await H.settle();
            $("preview").dispatch("load");
            const after = (await ask("3", "store_get", { key: "cup" })).result;
            return { before, after };
            """, EditorPage(Code()));
        Assert.Equal(7, result["before"]!.GetValue<int>());
        Assert.Equal("saved in Cuebot", result["after"]!.GetValue<string>());
    }

    [NodeFact]
    public async Task Unreadable_data_is_not_replaced_by_the_settings_form()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            const status = $("status").textContent;
            const box = H.created.find((e) => e.tagName === "INPUT" && e.id === "f-show");
            box.checked = false;
            box.dispatch("change");
            $("save").click();
            for (let i = 0; i < 5; i++) await H.settle();
            return { status, saved: SAVED.map((s) => s.data) };
            """, EditorPage(Code("""{"show":{"type":"checkbox","label":"Show","value":true}}""", "{\"show\": true, oops}")));
        Assert.Contains("not a JSON object", result["status"]!.GetValue<string>());
        Assert.Equal("{\"show\": true, oops}", Assert.Single(result["saved"]!.AsArray())!.GetValue<string>());   // kept as it was
    }

    [NodeFact]
    public async Task Buttons_send_the_click_both_ways_streamelements_does()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            H.created.find((e) => e.tagName === "BUTTON" && e.textContent === "Go").click();
            return POSTED.filter((m) => m.type === "event");
            """, EditorPage(Code("""{"go":{"type":"button","label":"Go","value":"now"}}""")));
        var events = result.AsArray();
        Assert.Contains(events, e => e!["listener"]!.GetValue<string>() == "event:test" && e["event"]!["listener"]!.GetValue<string>() == "widget-button");
        var documented = Assert.Single(events, e => e!["listener"]!.GetValue<string>() == "widget-button")!;
        Assert.Equal(("go", "now"), (documented["event"]!["field"]!.GetValue<string>(), documented["event"]!["value"]!.GetValue<string>()));
    }

    [NodeFact]
    public async Task The_preview_talks_only_to_the_widget_origin()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            const answered = await ask("1", "store_set", { key: "cup", value: 7 });
            const forged = await ask("2", "store_get", { key: "cup" }, "https://evil.example");
            return { answered: !!answered, forged: !!forged, targets: [...new Set(TARGETS)] };
            """, EditorPage(Code()));
        Assert.True(result["answered"]!.GetValue<bool>());
        Assert.False(result["forged"]!.GetValue<bool>());   // same frame, wrong origin: ignored
        Assert.Equal("http://h:1", Assert.Single(result["targets"]!.AsArray())!.GetValue<string>());   // never "*"
    }

    [NodeFact]
    public async Task The_editor_preview_is_muted_and_paused_like_the_overlays()
    {
        const string preview = """
            const pageFetch = globalThis.fetch;
            globalThis.fetch = (url, options) => /\/preview\?/.test(url)
              ? Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ src: "/p/1", fieldData: {}, alerts: { muted: true, paused: true } }) })
              : pageFetch(url, options);
            """;
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), Ready + """
            return POSTED.filter((m) => m.type === "load").pop().detail.overlay;
            """, EditorPage(Code()) + preview);
        Assert.Equal((true, true), (result["muted"]!.GetValue<bool>(), result["paused"]!.GetValue<bool>()));
    }

    [NodeFact]
    public async Task Code_that_waits_for_approval_is_text_until_the_streamer_reads_and_approves_it()
    {
        var code = Code("""{"pic":{"type":"image-input","label":"Pic","value":"https://example.invalid/a.png"}}""");
        (code["html"], code["js"], code["needsApproval"], code["hash"]) = ("<img src=x>", "go()", true, "h1");
        const string page = """
            globalThis.CALLS = [];
            const pageFetch = globalThis.fetch;
            globalThis.fetch = (url, options) => {
              if (options && options.method === "POST") CALLS.push(url.replace(/\?.*/, "").replace("/edit/api/o/l", "") + (/approve/.test(url) ? " " + JSON.parse(options.body).hash : ""));
              return pageFetch(url, options);
            };
            """;
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("editor.js"), """
            const $ = (id) => document.getElementById(id);
            const settle = async () => { for (let i = 0; i < 8; i++) await H.settle(); };
            await settle();
            const shown = H.created.filter((e) => e.tagName === "PRE").map((e) => e.textContent);
            const before = { calls: CALLS.slice(), frame: typeof $("preview").src === "string" ? $("preview").src : "", approve: $("approve").disabled, hidden: $("review").hidden,
              images: H.created.filter((e) => e.tagName === "IMG").length };
            $("review-read").checked = true;
            $("review-read").dispatch("change");
            const ready = !$("approve").disabled;
            $("approve").click();
            await settle();
            return { shown, before, ready, calls: CALLS, hidden: $("review").hidden };
            """, EditorPage(code) + page);
        Assert.Contains("<img src=x>", result["shown"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Empty(result["before"]!["calls"]!.AsArray());   // no preview was asked for
        Assert.Equal("", result["before"]!["frame"]!.GetValue<string>());
        Assert.Equal(0, result["before"]!["images"]!.GetValue<int>());
        Assert.Equal((true, false), (result["before"]!["approve"]!.GetValue<bool>(), result["before"]!["hidden"]!.GetValue<bool>()));
        Assert.True(result["ready"]!.GetValue<bool>());
        Assert.Equal(["/approve h1", "/preview"], result["calls"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.True(result["hidden"]!.GetValue<bool>());
    }

    [NodeFact]
    public async Task The_overlay_page_opens_no_frame_for_code_that_waits_for_approval()
    {
        const string page = """
            globalThis.location = { protocol: "http:", hostname: "h", host: "h:1", pathname: "/o/o" };
            const layer = (id, more) => Object.assign({ id, name: id, type: "custom", visible: true }, more);
            window.CUEBOT_OVERLAY = { id: "o", token: "t", width: 10, height: 10, widgetPort: 2,
              layers: [layer("waits", { needsApproval: true }), layer("runs", {}), layer("late", {})] };
            globalThis.WebSocket = function () {};
            globalThis.ASKED = [];
            globalThis.fetch = (url) => {
              const id = /\/l\/([a-z]+)/.exec(url)[1];
              ASKED.push(id);
              return Promise.resolve({ ok: true, json: () => Promise.resolve(id === "late" ? { needsApproval: true } : { src: "/w/" + id }) });
            };
            document.addEventListener = (name, fn) => { globalThis.READY = fn; };
            """;
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("overlay.js"), """
            READY();
            for (let i = 0; i < 5; i++) await H.settle();
            return { asked: ASKED, src: H.created.filter((e) => e.tagName === "IFRAME").map((e) => typeof e.src === "string" ? e.src : "") };
            """, page);
        Assert.Equal(["runs", "late"], result["asked"]!.AsArray().Select(n => n!.GetValue<string>()));
        // One that was locked again after the page loaded keeps an empty frame.
        Assert.Equal(["http://h:2/w/runs", ""], result["src"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [NodeFact]
    public async Task Alert_designer_number_boxes_keep_typed_values_inside_their_limits()
    {
        var alertBox = Cuebot.Core.Overlays.Widgets.BuiltInWidgets.AlertBox();
        var code = new JsonObject
        {
            ["html"] = alertBox.Html, ["css"] = alertBox.Css, ["js"] = alertBox.Js, ["fields"] = alertBox.Fields, ["data"] = "{}", ["cssOverride"] = "",
        };
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("alerts.js"), """
            for (let i = 0; i < 5; i++) await H.settle();
            const showFor = H.created.find((e) => e.tagName === "INPUT" && e.type === "number" && e.max === 120);
            showFor.value = "9999";
            showFor.dispatch("input");
            showFor.dispatch("change");
            document.getElementById("save").click();
            for (let i = 0; i < 5; i++) await H.settle();
            return { shown: showFor.value, saved: JSON.parse(SAVED[0].data).alerts.types.follower.design.duration };
            """, EditorPage(code));
        Assert.Equal(120, result["saved"]!.GetValue<int>());
        Assert.Equal(120, result["shown"]!.GetValue<int>());
    }

    private const string StreamlabsPage = """
        globalThis.FIRED = [];
        globalThis.CustomEvent = function (type, options) { this.type = type; this.detail = options && options.detail; };
        document.dispatchEvent = (e) => FIRED.push({ type: e.type, detail: e.detail });
        """;

    [NodeFact]
    public async Task Streamlabs_goals_show_progress_against_the_target()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("sl-widget.js"), """
            const data = { "follower-session": { count: 7, amount: 7 }, "follower-goal": { amount: 100 }, "tip-session": { count: 2, amount: 12.5 } };
            H.load({ widgetSlType: "goal", goalType: "follower" }, { session: { data } });
            H.load({ widgetSlType: "goal", goalType: "tip", goalTarget: 50 }, { session: { data } });
            return FIRED.filter((e) => e.type === "goalLoad").map((e) => e.detail.amount);
            """, StreamlabsPage);
        var goals = result.AsArray();
        Assert.Equal((7, 100), (goals[0]!["current"]!.GetValue<int>(), goals[0]!["target"]!.GetValue<int>()));   // the target from Cuebot's goal
        Assert.Equal((12.5, 50), (goals[1]!["current"]!.GetValue<double>(), goals[1]!["target"]!.GetValue<double>()));   // the widget's own target wins
    }

    [NodeFact]
    public async Task Streamlabs_goals_add_the_starting_amount()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("sl-widget.js"), """
            H.load({ widgetSlType: "goal", goalType: "follower", goalStart: 50, goalTarget: 100 }, { session: { data: { "follower-session": { count: 10 } } } });
            return FIRED[0].detail;
            """, StreamlabsPage);
        Assert.Equal((60, 50, 60), (result["amount"]!["current"]!.GetValue<int>(), result["amount"]!["start"]!.GetValue<int>(), result["percent"]!.GetValue<int>()));
    }

    [NodeFact]
    public async Task Streamlabs_super_chats_come_in_millionths_with_a_display_string()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("sl-widget.js"), """
            H.load({ widgetSlType: "generic" });
            H.event("superchat-latest", { name: "Ann", amount: 25, currency: "USD", service: "youtube" });
            return FIRED[1].detail;
            """, StreamlabsPage);
        Assert.Equal(25000000, result["amount"]!.GetValue<int>());
        Assert.Contains("25", result["displayString"]!.GetValue<string>());
        Assert.Equal(result["displayString"]!.GetValue<string>(), result["formattedAmount"]!.GetValue<string>());
        Assert.Equal(25000000, result["payload"]!["amount"]!.GetValue<int>());
    }

    [NodeFact]
    public async Task Imported_widgets_get_merch_items_as_a_list_that_still_reads_as_text()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("se-widget.js"), """
            const post = (data) => H.raw("message", { source: window.parent, data });
            const bought = { name: "Ann", items: "2x Hoodie, Mug", itemList: [{ _id: "a", name: "Hoodie", quantity: 2 }, { name: "Mug", quantity: 1 }] };
            post({ type: "load", detail: { fieldData: {}, session: { data: { "merch-latest": bought } } } });
            H.advance(0);
            post({ type: "event", listener: "merch-latest", event: bought });
            post({ type: "event", listener: "merch-latest", event: { name: "Bob", items: "Test Hoodie" } });
            const [load, first, second] = FIRED.map((e) => e.detail);
            return { session: load.session.data["merch-latest"].items, first: first.event.items, text: "bought " + first.event.items,
              second: second.event.items, wire: bought.items };
            """, StreamElementsPage);
        const string list = """[{"_id":"a","name":"Hoodie","quantity":2},{"name":"Mug","quantity":1}]""";
        Assert.Equal((list, list), (result["session"]!.ToJsonString(), result["first"]!.ToJsonString()));
        Assert.Equal("bought 2x Hoodie, Mug", result["text"]!.GetValue<string>());
        Assert.Equal("""[{"name":"Test Hoodie","quantity":1}]""", result["second"]!.ToJsonString());
        Assert.Equal("2x Hoodie, Mug", result["wire"]!.GetValue<string>());
    }

    [NodeFact]
    public async Task Streamlabs_bit_goals_count_bits_not_cheers()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("sl-widget.js"), """
            const data = { "cheer-session": { count: 2, amount: 600 } };
            H.load({ widgetSlType: "goal", goalType: "bit", goalTarget: 1000 }, { session: { data } });
            return FIRED.filter((e) => e.type === "goalLoad")[0].detail.amount;
            """, StreamlabsPage);
        Assert.Equal((600, 1000), (result["current"]!.GetValue<int>(), result["target"]!.GetValue<int>()));
    }

    /// <summary>The page around se-widget.js: messages come from the parent, events are kept in FIRED.</summary>
    private const string StreamElementsPage = """
        globalThis.FIRED = [];
        window.parent = { postMessage() {} };
        globalThis.CustomEvent = function (type, options) { this.type = type; this.detail = options && options.detail; };
        window.dispatchEvent = (e) => FIRED.push({ type: e.type, detail: e.detail });
        """;

    [NodeFact]
    public async Task Imported_widgets_get_every_documented_session_key()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("se-widget.js"), """
            const post = (data) => H.raw("message", { source: window.parent, data });
            const sent = { "follower-latest": { name: "Ann", service: "twitch" }, "follower-session": { count: 7, amount: 7 }, "tip-latest": { name: "" }, "tip-goal": { amount: 50 }, "kofi-goal": { target: 5 } };
            const before = JSON.stringify(sent);
            post({ type: "load", detail: { fieldData: {}, session: { data: sent, settings: { autoReset: true } } } });
            H.advance(0);
            post({ type: "session", session: {} });
            const session = FIRED[0].detail.session;
            return { data: session.data, settings: session.settings, update: FIRED[1].detail.session, untouched: JSON.stringify(sent) === before };
            """, StreamElementsPage);
        var data = result["data"]!;
        Assert.Equal("""{"name":"Ann","service":"twitch"}""", data["follower-latest"]!.ToJsonString());   // what Cuebot sent stays
        Assert.Equal(7, data["follower-session"]!["count"]!.GetValue<int>());
        Assert.Equal(50, data["tip-goal"]!["amount"]!.GetValue<int>());
        Assert.Equal(5, data["kofi-goal"]!["target"]!.GetValue<int>());
        Assert.Equal("""{"name":"","amount":0,"message":""}""", data["tip-latest"]!.ToJsonString());
        Assert.Equal("""{"count":0,"amount":0}""", data["cheer-month"]!.ToJsonString());
        Assert.Equal("""{"name":"","amount":0}""", data["tip-alltime-top-donator"]!.ToJsonString());
        Assert.Equal("[]", data["subscriber-recent"]!.ToJsonString());
        Assert.False(data["hypetrain-latest"]!["active"]!.GetValue<bool>());
        Assert.True(result["settings"]!["autoReset"]!.GetValue<bool>());
        Assert.Equal("", result["update"]!["follower-latest"]!["name"]!.GetValue<string>());
        Assert.True(result["untouched"]!.GetValue<bool>());
    }

    [NodeFact]
    public async Task Streamlabs_alerts_carry_their_platform()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("sl-widget.js"), """
            H.load({ widgetSlType: "generic" });
            H.event("follower-latest", { name: "Ann", service: "twitch" });
            H.event("tip-latest", { name: "Bob", amount: 5, service: "donations" });
            return FIRED.filter((e) => e.type === "onEventReceived").map((e) => e.detail.platform);
            """, StreamlabsPage);
        Assert.Equal(["twitch_account", "donations"], result.AsArray().Select(n => n!.GetValue<string>()));
    }
}
