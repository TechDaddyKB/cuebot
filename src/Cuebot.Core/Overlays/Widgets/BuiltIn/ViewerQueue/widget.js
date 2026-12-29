// Cuebot viewer queue: who waits to play along, the next one first. Cuebot sends the whole queue when the page loads
// (onWidgetLoad's queue) and after every change ("cuebot-queue" event), so this page never has to remember anything.
// A row belongs to one place in the queue: it stays when the viewer moves, and only new and leaving ones are animated.
// Names come from viewers: they are only ever set as text.
(function () {
  "use strict";

  var settings = {};
  var rows = {};   // place id -> its element
  var root = null;
  var list = null;

  function bool(value) { return value === true || value === "true"; }
  function num(value, fallback) { var n = Number(value); return isFinite(n) && n > 0 ? n : fallback; }
  function text(id, value) { document.getElementById(id).textContent = value; }

  function build() {
    var row = document.createElement("div");
    row.className = "row";
    row.place = document.createElement("span");
    row.place.className = "place";
    row.viewerName = document.createElement("span");
    row.viewerName.className = "name";
    row.platform = document.createElement("span");
    row.platform.className = "platform";
    row.appendChild(row.place);
    row.appendChild(row.viewerName);
    row.appendChild(row.platform);
    return row;
  }

  function later(run) { setTimeout(run, num(settings.animationSeconds, 0.5) * 1000); }

  function enter(row) {
    if (settings.animationIn === "none") return;
    row.classList.add("entering");
    later(function () { row.classList.remove("entering"); });
  }

  function leave(row, animate) {
    if (!animate || settings.animationOut === "none") { list.removeChild(row); return; }
    row.classList.remove("entering");
    row.classList.add("leaving");
    later(function () { if (row.parentNode) row.parentNode.removeChild(row); });
  }

  /** The first row from `at` on that is not on its way out. */
  function staying(at) {
    while (list.children[at] && list.children[at].classList.contains("leaving")) at++;
    return at;
  }

  function show(queue, animate) {
    if (!root) return;
    queue = queue || { open: false, total: 0, viewers: [] };
    var viewers = (queue.viewers || []).slice(0, Math.floor(num(settings.maxItems, 5)));
    var more = queue.total - viewers.length;
    root.classList.toggle("hidden", !queue.open && queue.total === 0 && !bool(settings.showClosed));
    text("queue-title", settings.title || "");
    text("queue-total", bool(settings.showTotal) && queue.total > 0 ? String(queue.total) : "");
    text("queue-note", (queue.open ? settings.joinText : settings.closedText) || "");
    text("queue-more", more > 0 ? String(settings.moreText || "").split("{count}").join(String(more)) : "");

    var wanted = {};
    viewers.forEach(function (v) { wanted[v.id] = true; });
    Object.keys(rows).forEach(function (id) {
      if (wanted[id]) return;
      leave(rows[id], animate);
      delete rows[id];
    });
    var at = 0;
    viewers.forEach(function (v, i) {
      var row = rows[v.id];
      var isNew = !row;
      if (isNew) row = rows[v.id] = build();
      row.viewerName.textContent = v.name;
      row.platform.textContent = bool(settings.showPlatform) ? v.platform : "";
      row.place.textContent = bool(settings.showNumbers) ? (i + 1) + "." : "";
      at = staying(at);
      if (list.children[at] !== row) list.insertBefore(row, list.children[at] || null);
      if (isNew && animate) enter(row);
      at++;
    });
  }

  window.addEventListener("onWidgetLoad", function (obj) {
    settings = obj.detail.fieldData || {};
    root = document.getElementById("queue");
    list = document.getElementById("queue-list");
    list.textContent = "";
    rows = {};
    root.classList.toggle("bold", bool(settings.bold));
    var queue = obj.detail.queue || null;
    if (obj.detail.overlay && obj.detail.overlay.isEditorMode && !(queue && queue.total > 0)) {
      queue = {
        open: true, total: 7,
        viewers: ["PixelPanda", "NightOwlNora", "CozyCass", "ByteBard", "LunaLoop", "MapleMoth", "RetroRiver"].map(function (name, i) {
          return { id: "sample" + i, name: name, platform: ["Twitch", "YouTube", "Kick"][i % 3] };
        })
      };
    }
    show(queue, false);
  });

  window.addEventListener("onEventReceived", function (obj) {
    if (obj.detail.listener === "cuebot-queue" && obj.detail.event) show(obj.detail.event, true);
  });
})();
