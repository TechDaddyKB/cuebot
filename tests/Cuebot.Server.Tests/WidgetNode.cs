using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Cuebot.Server.Tests;

/// <summary>
/// Runs a widget's real JavaScript in node with a stand-in DOM, then a scenario script that drives it and prints what
/// it saw as JSON (see <see cref="Harness"/> for what the scenario can use). Elements are stand-ins that accept any
/// property and method; what tests look at is recorded: created elements, appended children, widget store writes,
/// SE_API messages, queue releases, timers and animation frames (run by hand, on a fake clock).
/// </summary>
internal static class WidgetNode
{
    private const string Harness = """
        const fs = require("fs");
        const [widgetPath, scenarioPath, setupPath] = process.argv.slice(2);
        let clock = 1000000;
        const created = [], appended = [], sets = [], sent = [], timers = [], frames = [];
        let released = 0;
        const storeData = {};
        // Any property or call works and gives another stand-in; numbers read as 0; real values set on it are kept.
        function fake(props) {
          const store = Object.assign({}, props || {});
          const f = function () { return fake(); };
          return new Proxy(f, {
            get(t, k) {
              if (k === Symbol.toPrimitive) return () => 0;
              if (Object.prototype.hasOwnProperty.call(store, k)) return store[k];
              if (k === "then" || typeof k === "symbol") return undefined;
              return (store[k] = fake());
            },
            set(t, k, v) { store[k] = v; return true; },
            apply() { return fake(); }
          });
        }
        function element(tag) {
          const classes = new Set();
          const on = {};
          const el = fake({
            addEventListener(name, fn) { (on[name] = on[name] || []).push(fn); },
            dispatch(name, ev) { (on[name] || []).forEach((fn) => fn(ev || {})); },
            click() { el.dispatch("click", {}); },
            setAttribute(k, v) { el[k] = v; }, getAttribute(k) { return el[k]; },
            dataset: {},
            tagName: String(tag).toUpperCase(), children: [], style: fake(), muted: false, volume: 1,
            classList: { add(c) { classes.add(c); }, remove(c) { classes.delete(c); }, contains(c) { return classes.has(c); },
              toggle(c, on) { if (on === undefined) on = !classes.has(c); if (on) classes.add(c); else classes.delete(c); return on; } },
            appendChild(c) { el.children.push(c); c.parentNode = el; return c; },
            insertBefore(c, next) {
              if (c.parentNode) c.parentNode.removeChild(c);
              const i = next ? el.children.indexOf(next) : -1;
              el.children.splice(i < 0 ? el.children.length : i, 0, c);
              c.parentNode = el;
              return c;
            },
            removeChild(c) { const i = el.children.indexOf(c); if (i >= 0) el.children.splice(i, 1); c.parentNode = null; return c; },
            remove() { if (el.parentNode) el.parentNode.removeChild(el); },
            play() { return Promise.resolve(); }, pause() {},
          });
          el.classes = classes;
          created.push(el);
          return el;
        }
        const byId = {};
        function getElementById(id) {
          if (!byId[id]) {
            const el = element("div");
            el.id = id;
            const own = el.appendChild;
            el.appendChild = function (c) { appended.push(c); return own(c); };
            byId[id] = el;
          }
          return byId[id];
        }
        const listeners = {};
        globalThis.window = globalThis;
        window.addEventListener = (name, fn) => { (listeners[name] = listeners[name] || []).push(fn); };
        window.SE_API = {
          store: {
            get(k) { return Promise.resolve(storeData[k] === undefined ? null : storeData[k]); },
            set(k, v) { sets.push([k, JSON.parse(JSON.stringify(v))]); storeData[k] = v; return Promise.resolve(); }
          },
          resumeQueue() { released++; },
          sendMessage(name, data) { sent.push({ name, data }); return Promise.resolve({}); }
        };
        globalThis.SE_API = window.SE_API;
        globalThis.document = fake({ createElement: element, getElementById, head: element("head"), readyState: "complete" });
        globalThis.setTimeout = (fn, ms) => { timers.push({ fn, at: clock + (Number(ms) || 0) }); return timers.length; };
        globalThis.clearTimeout = (id) => { if (timers[id - 1]) timers[id - 1].done = true; };
        globalThis.setInterval = () => 0;
        globalThis.clearInterval = () => {};
        globalThis.requestAnimationFrame = (fn) => { frames.push(fn); return frames.length; };
        globalThis.performance = { now: () => clock };
        Date.now = () => clock;
        globalThis.Audio = function () { return element("audio"); };
        globalThis.innerWidth = 800;
        globalThis.innerHeight = 600;

        function fire(name, detail) { (listeners[name] || []).forEach((fn) => fn({ detail })); }
        const H = {
          created, appended, sets, sent, timers, byId, storeData, element,
          get released() { return released; },
          get clock() { return clock; },
          raw(name, ev) { (listeners[name] || []).forEach((fn) => fn(ev)); },
          load(fieldData, extra) { fire("onWidgetLoad", Object.assign({ fieldData, session: { data: {} }, overlay: { muted: false } }, extra || {})); },
          event(listener, event) { fire("onEventReceived", { listener, event }); },
          session(data) { fire("onSessionUpdate", { session: data }); },
          // Moves the clock on, running the timers that come due (and the ones they set) in order.
          advance(ms) {
            const end = clock + ms;
            for (;;) {
              const due = timers.filter((t) => !t.done && t.at <= end).sort((a, b) => a.at - b.at)[0];
              if (!due) break;
              clock = Math.max(clock, due.at);
              due.done = true;
              due.fn();
            }
            clock = end;
          },
          // Runs the animation frames waiting now, at the current clock.
          frame() { const waiting = frames.splice(0); waiting.forEach((fn) => fn(clock)); },
          tick(ms) { clock += ms; H.frame(); },
          settle() { return new Promise((r) => setImmediate(r)); }
        };
        if (setupPath) eval(fs.readFileSync(setupPath, "utf8"));   // page globals the code reads when it starts
        eval(fs.readFileSync(widgetPath, "utf8"));
        const scenario = fs.readFileSync(scenarioPath, "utf8");
        (async () => {
          const result = await (new Function("H", "return (async () => {" + scenario + "})();"))(H);
          console.log(JSON.stringify(result));
        })().catch((e) => { console.error(e && e.stack || e); process.exit(1); });
        """;

    /// <summary>
    /// Runs <paramref name="setup"/> (page globals), then <paramref name="widgetJs"/>, then <paramref name="scenario"/> (an
    /// async function body that returns the result).
    /// </summary>
    public static async Task<JsonNode> RunAsync(string widgetJs, string scenario, string setup = "")
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-widget-node-").FullName;
        try
        {
            var widget = Path.Combine(dir, "widget.js");
            var harness = Path.Combine(dir, "harness.js");
            var script = Path.Combine(dir, "scenario.js");
            await File.WriteAllTextAsync(widget, widgetJs);
            await File.WriteAllTextAsync(harness, Harness);
            await File.WriteAllTextAsync(script, scenario);
            var setupFile = Path.Combine(dir, "setup.js");
            await File.WriteAllTextAsync(setupFile, setup);
            // node writes UTF-8; without this, Windows reads it with the console code page ("€" becomes mojibake).
            var start = new ProcessStartInfo(NodeClient.Node!)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false),
            };
            foreach (var arg in new[] { harness, widget, script, setupFile }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, await error);
            return JsonNode.Parse(await output)!;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>A file of the overlay runtime (editor.js, sl-widget.js...) as Cuebot serves it.</summary>
    public static string Runtime(string file) => Cuebot.Server.Overlays.OverlayServer.Resource(file);

    /// <summary>A built-in widget's code from Cuebot's resources.</summary>
    public static string BuiltIn(string kind) => (Cuebot.Core.Overlays.Widgets.BuiltInWidgets.For(kind)
        ?? throw new ArgumentException($"No built-in widget '{kind}'")).Js;
}
