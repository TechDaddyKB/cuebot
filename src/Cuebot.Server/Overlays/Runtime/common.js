// Shared by Cuebot's editor pages (the overlay designer, the widget editor and the alert designer): the status line,
// posts to the editor API, and the widget preview (a frame on the widget port that gets the same messages as overlay
// pages) with its Emulate buttons. Each page loads this before its own script, which reads window.CuebotCommon.
(function () {
  "use strict";

  function byId(id) { return document.getElementById(id); }

  /** Shows text in the page's status line; an error in errorColor (red by default). */
  function status(text, isError, errorColor) {
    var el = byId("status");
    el.textContent = text || "";
    el.style.color = isError ? (errorColor || "#d93025") : "";
  }

  /** POSTs body (JSON, or as it is when raw) and resolves with the JSON answer; an HTTP error or {error} rejects. */
  function post(url, body, raw) {
    return fetch(url, {
      method: "POST",
      headers: raw ? {} : { "Content-Type": "application/json" },
      body: raw ? body : JSON.stringify(body)
    }).then(function (r) {
      return r.json().then(function (json) {
        if (!r.ok || json.error) throw new Error(json.error || ("HTTP " + r.status));
        return json;
      });
    });
  }

  /** The JSON object in text (empty text is {}), or null when it is not one. */
  function parseObject(text) {
    try {
      var value = JSON.parse(text || "{}");
      return value && typeof value === "object" && !Array.isArray(value) ? value : null;
    } catch (e) {
      return null;
    }
  }

  /**
   * The widget preview shown in frame. Its documents come from the widget port, so messages go only to that origin and
   * are taken only from there. "loaded" is set by the page once the frame's document has loaded.
   */
  function preview(cfg, frame) {
    var base = location.protocol + "//" + location.hostname + ":" + cfg.widgetPort;
    var p = { loaded: false };

    p.origin = function () { return new URL(base).origin; };

    p.send = function (message) {
      if (p.loaded && frame.contentWindow) frame.contentWindow.postMessage(message, p.origin());
    };

    /** Loads the preview document at src (a path on the widget port). */
    p.show = function (src) {
      p.loaded = false;
      frame.src = base + src;
    };

    /** Calls handler(request) for each SE_API request from the preview. */
    p.onRequest = function (handler) {
      window.addEventListener("message", function (e) {
        if (e.source !== frame.contentWindow || e.origin !== p.origin() || !e.data || e.data.cuebot !== "request") return;
        handler(e.data);
      });
    };

    /** Answers request with what Cuebot answers at url (the editor API's /request). */
    p.forward = function (url, request) {
      post(url, { request: request.request, data: request.data })
        .then(function (json) { p.send({ type: "response", id: request.id, result: json.result }); })
        .catch(function (err) { p.send({ type: "response", id: request.id, error: err.message }); });
    };

    /** Scales the stage to the overlay's size, as large as fits its pane but never above 100%. */
    p.fit = function () {
      var wrap = byId("stage-wrap");
      var stage = byId("stage");
      var w = Number(cfg.width) || 1920;
      var h = Number(cfg.height) || 1080;
      var scale = Math.min(wrap.clientWidth / w, wrap.clientHeight / h, 1);
      stage.style.width = w + "px";
      stage.style.height = h + "px";
      stage.style.transform = "scale(" + scale + ")";
    };

    return p;
  }

  // ---- Emulate ----------------------------------------------------------------------------------------------------

  var LABELS = {
    chat: "Chat", follow: "Follow", sub: "Sub", resub: "Resub", gift: "Gift subs", cheer: "Cheer", raid: "Raid",
    kicks: "Kicks", tip: "Tip", superchat: "Super Chat", merch: "Merch", charity: "Charity", membership: "Membership",
    shop: "Shop order", commission: "Commission", upgrade: "Upgrade", order: "Order", gifts: "Stream gifts"
  };
  var NAMES = { twitch: "Twitch", kick: "Kick", rumble: "Rumble", youtube: "YouTube", donations: "Donations", kofi: "Ko-fi",
    patreon: "Patreon", fourthwall: "Fourthwall", shopify: "Shopify", buymeacoffee: "Buy Me a Coffee" };

  /**
   * Fills the Emulate platform list and the buttons of the chosen platform from kinds (platform → event kinds, but not
   * skip); a click calls pick(platform, kind).
   */
  function renderEmulate(kinds, pick, skip) {
    var select = byId("emulate-platform");
    Object.keys(kinds || {}).forEach(function (p) {
      var option = document.createElement("option");
      option.setAttribute("value", p);
      option.textContent = NAMES[p] || p;
      select.appendChild(option);
    });
    var buttons = byId("emulate-buttons");
    function draw() {
      buttons.textContent = "";
      ((kinds || {})[select.value] || []).forEach(function (kind) {
        if (kind === skip) return;
        var b = document.createElement("button");
        b.setAttribute("type", "button");
        b.textContent = LABELS[kind] || kind;
        b.addEventListener("click", function () { pick(select.value, kind); });
        buttons.appendChild(b);
      });
    }
    select.addEventListener("change", draw);
    draw();
  }

  /** Sends Cuebot's sample events of kind from platform to the preview only. */
  function emulate(auth, view, platform, kind) {
    post("/edit/api/emulate?" + auth, { platform: platform, kind: kind }).then(function (json) {
      (json.messages || []).forEach(function (m) { view.send({ type: "event", listener: m.listener, event: m.event }); });
      status("Sent a " + (NAMES[platform] || platform) + " " + (LABELS[kind] || kind).toLowerCase() + " to the preview");
    }).catch(function (e) { status("Emulate failed: " + e.message, true); });
  }

  // ---- Page -------------------------------------------------------------------------------------------------------

  /** Ctrl+S (⌘S) saves unless Save is disabled, leaving with unsaved changes asks first, and resizing calls fit. */
  function bindPage(save, isDirty, fit) {
    document.addEventListener("keydown", function (e) {
      if ((e.ctrlKey || e.metaKey) && e.key === "s") {
        e.preventDefault();
        if (!byId("save").disabled) save();
      }
    });
    window.addEventListener("beforeunload", function (e) {
      if (isDirty()) { e.preventDefault(); e.returnValue = ""; }
    });
    window.addEventListener("resize", fit);
  }

  window.CuebotCommon = {
    status: status,
    post: post,
    parseObject: parseObject,
    preview: preview,
    renderEmulate: renderEmulate,
    emulate: emulate,
    bindPage: bindPage
  };
})();
