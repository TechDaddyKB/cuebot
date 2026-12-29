// Cuebot's StreamElements-compatible widget runtime. It runs inside each widget's sandboxed frame and gives the
// widget what StreamElements gives it: the onWidgetLoad, onEventReceived and onSessionUpdate window events, the
// alert queue (held for the widgetDuration field or until SE_API.resumeQueue()), and SE_API, whose requests go to
// Cuebot through the overlay page. Written for Cuebot from StreamElements' public widget documentation.
(function () {
  "use strict";

  // Delivered at once and never held by the queue (as on StreamElements).
  var NOT_QUEUED = {
    "message": true, "delete-message": true, "delete-messages": true, "bot:counter": true, "event": true,
    "event:test": true, "event:skip": true, "alertService:toggleSound": true, "kvstore:update": true, "widget-button": true,
    "cuebot-wheel": true, "cuebot-poll": true, "cuebot-giveaway": true, "cuebot-media": true, "cuebot-charity": true,
    "cuebot-queue": true
  };

  var pending = {};
  var sequence = 0;
  var loaded = false;
  var queue = [];
  var holding = false;
  var holdTimer = null;
  var widgetDuration = 0;
  var muted = false;
  var paused = false;   // Cuebot's alert queue pause: the alert playing finishes, the rest wait
  var editorMode = false;

  // ---- Session data: StreamElements always sends its documented keys; Cuebot only the kinds it has seen ----------

  /** Every documented session key with an empty value of its documented shape (docs.streamelements.com/overlays/session-data). */
  function emptySession() {
    var data = {};
    function latest(extra) { return Object.assign({ name: "", amount: 0, message: "" }, extra || {}); }
    function top() { return { name: "", amount: 0 }; }
    var sub = { tier: "", sender: "", gifted: false };
    var kinds = { "follower": {}, "subscriber": sub, "tip": {}, "cheer": {}, "host": {}, "raid": {}, "merch": { items: [] },
      "charityCampaignDonation": {}, "cheerPurchase": {}, "superchat": {}, "sponsor": {}, "kicks": {} };
    Object.keys(kinds).forEach(function (kind) {
      data[kind + "-latest"] = latest(kinds[kind]);
      ["session", "week", "month", "total"].forEach(function (period) { data[kind + "-" + period] = { count: 0, amount: 0 }; });
      data[kind + "-count"] = { count: 0 };
      data[kind + "-goal"] = { amount: 0 };
      data[kind + "-recent"] = [];
    });
    ["tip", "cheer", "charityCampaignDonation", "cheerPurchase", "superchat", "kicks"].forEach(function (kind) {
      ["session", "weekly", "monthly", "alltime"].forEach(function (period) {
        data[kind + "-" + period + "-top-donation"] = top();
        data[kind + "-" + period + "-top-donator"] = top();
      });
    });
    ["new", "resub", "gifted"].forEach(function (kind) {
      data["subscriber-" + kind + "-latest"] = latest(sub);
      data["subscriber-" + kind + "-session"] = { count: 0 };
    });
    data["subscriber-alltime-gifter"] = top();
    data["subscriber-points"] = { amount: 0 };
    data["sponsor-gifted-latest"] = latest({ tier: "", sender: "" });
    ["items", "orders", "total"].forEach(function (what) { data["merch-goal-" + what] = { amount: 0 }; });
    data["purchase-latest"] = latest({ avatar: "", items: [] });
    data["channel-points-latest"] = latest({ redemption: "" });
    data["hypetrain-latest"] = { name: "", amount: 0, active: false, level: 0, levelChanged: false, type: "" };
    data["hypetrain-latest-top-contributors"] = [];
    data["hypetrain-level-goal"] = { amount: 0 };
    data["hypetrain-level-progress"] = { amount: 0, percent: 0 };
    data["hypetrain-total"] = { amount: 0 };
    return data;
  }

  /** The totals Cuebot sent, with the documented keys it left out. What it did send stays as it is. */
  function fullSession(sent) {
    var data = Object.assign({}, sent || {});
    var empty = emptySession();
    Object.keys(empty).forEach(function (key) {
      if (data[key] == null) data[key] = empty[key];
      else if (/-latest$/.test(key) && !data[key].name) data[key] = Object.assign(empty[key], data[key]);   // none yet
    });
    data["merch-latest"] = withItemList(data["merch-latest"]);
    return data;
  }

  /**
   * Merch with its items as StreamElements' list ({name, quantity, ...}); Cuebot sends the text, and the list in itemList
   * when it has one. The list still reads as the text, for widgets that show it as it is.
   */
  function withItemList(event) {
    if (!event || typeof event.items !== "string" || !event.items) return event;
    var text = event.items;
    var list = Array.isArray(event.itemList) && event.itemList.length ? event.itemList.slice() : [{ name: text, quantity: 1 }];
    Object.defineProperty(list, "toString", { value: function () { return text; } });
    return Object.assign({}, event, { items: list });
  }

  function request(name, data) {
    return new Promise(function (resolve, reject) {
      var id = "r" + (++sequence);
      pending[id] = { resolve: resolve, reject: reject };
      window.parent.postMessage({ cuebot: "request", id: id, request: name, data: data || {} }, "*");
    });
  }

  function dispatch(name, detail) {
    window.dispatchEvent(new CustomEvent(name, { detail: detail }));
  }

  function deliver(message) {
    dispatch("onEventReceived", { listener: message.listener, event: message.listener === "merch-latest" ? withItemList(message.event) : message.event });
  }

  function release() {
    holding = false;
    clearTimeout(holdTimer);
    pump();
  }

  function pump() {
    while (loaded && !holding && !paused && queue.length > 0) {
      var next = queue.shift();
      // Held before delivering: a widget that releases at once (an alert type it does not show) calls
      // SE_API.resumeQueue() while still in deliver(), and that release must win over the hold.
      if (widgetDuration > 0) {
        holding = true;
        holdTimer = setTimeout(release, widgetDuration * 1000);
      }
      deliver(next);
    }
  }

  function whenLoaded(fn) {
    if (document.readyState === "complete") setTimeout(fn, 0);
    else window.addEventListener("load", fn);
  }

  window.SE_API = {
    store: {
      get: function (key) { return request("store_get", { key: key }); },
      set: function (key, value) { return request("store_set", { key: key, value: value }); }
    },
    counters: {
      get: function (name) { return request("counter_get", { name: name }); }
    },
    sanitize: function (message) { return request("sanitize", message || {}); },
    cheerFilter: function (message) { return request("cheer_filter", { message: message }); },
    // Changes a field in StreamElements' editor only; Cuebot's editor saves fields itself.
    setField: function () { },
    getOverlayStatus: function () { return Promise.resolve({ isEditorMode: editorMode, muted: muted }); },
    resumeQueue: function () { release(); },
    sendMessage: function (name, data) { return request(name, data); }
  };

  window.addEventListener("message", function (e) {
    if (e.source !== window.parent) return;
    var m = e.data;
    if (!m || typeof m !== "object") return;
    switch (m.type) {
      case "load":
        widgetDuration = Number(m.widgetDuration) || 0;
        editorMode = !!(m.detail && m.detail.overlay && m.detail.overlay.isEditorMode);
        muted = !!(m.detail && m.detail.overlay && m.detail.overlay.muted);
        paused = !!(m.detail && m.detail.overlay && m.detail.overlay.paused);
        if (m.detail) m.detail.session = Object.assign({}, m.detail.session, { data: fullSession(m.detail.session && m.detail.session.data) });
        whenLoaded(function () {
          dispatch("onWidgetLoad", m.detail);
          loaded = true;
          pump();
        });
        break;
      case "event":
        if (m.listener === "alertService:toggleSound" && m.event) muted = !!m.event.muted;
        if (m.listener === "event:skip") {
          // The widget ends the alert playing first; only then does the next one start (released the other way
          // round, the widget's skip would end the new alert and leave the queue held).
          if (loaded) deliver(m);
          release();
          break;
        }
        if (NOT_QUEUED[m.listener]) {
          if (loaded) deliver(m);
        } else {
          queue.push(m);
          pump();
        }
        break;
      case "queue":
        paused = !!m.paused;
        pump();
        break;
      case "session":
        if (loaded) dispatch("onSessionUpdate", { session: fullSession(m.session) });
        break;
      case "response":
        var p = pending[m.id];
        if (!p) return;
        delete pending[m.id];
        if (m.error) p.reject(m.error);
        else p.resolve(m.result);
        break;
    }
  });
})();
