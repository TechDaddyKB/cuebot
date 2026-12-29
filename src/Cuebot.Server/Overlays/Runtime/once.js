// Temporary items share a server timeline. The oldest connected page owns their audio.
(function () {
  "use strict";
  var active = new Map();
  var youtube = "https://www.youtube.com";

  function dispose(entry) {
    clearTimeout(entry.end);
    clearTimeout(entry.exit);
    clearInterval(entry.handshake);
    if (entry.media) {
      entry.media.pause();
      entry.media.removeAttribute("src");
      entry.media.load();
    }
    entry.box.remove();
    active.delete(entry.id);
  }

  function command(entry, action, args) {
    entry.player.contentWindow?.postMessage(JSON.stringify({ event: "command", func: action, args: args || [] }), youtube);
  }

  function audio(entry, enabled) {
    entry.audible = enabled && entry.item.volume > 0;
    if (entry.media) entry.media.muted = !entry.audible;
    if (entry.ready) {
      command(entry, "setVolume", [entry.item.volume]);
      command(entry, entry.audible ? "unMute" : "mute");
    }
  }

  function elapsed(entry) {
    return (performance.now() - entry.started) / 1000;
  }

  function report(entry, length) {
    if (entry.item.seconds || entry.reported || !Number.isFinite(length) || length <= entry.item.start) return;
    entry.reported = true;
    entry.send({ type: "mediaLength", id: entry.id, seconds: length });
  }

  // Keep third-party scripts out of the page that holds the overlay token.
  window.addEventListener("message", function (event) {
    if (event.origin !== youtube || typeof event.data !== "string") return;
    active.forEach(function (entry) {
      if (!entry.player || entry.player.contentWindow !== event.source) return;
      var message;
      try { message = JSON.parse(event.data); } catch (_) { return; }
      if (!entry.ready && (message?.event === "onReady" || message?.event === "initialDelivery")) {
        clearInterval(entry.handshake);
        entry.ready = true;
        audio(entry, entry.audible);
        command(entry, "seekTo", [entry.item.start + elapsed(entry), true]);
        command(entry, "playVideo");
      }
      report(entry, message?.info?.duration);
    });
  });

  function player(entry) {
    var frame = entry.player = document.createElement("iframe");
    frame.className = "cuebot-frame";
    frame.allow = "autoplay";
    frame.referrerPolicy = "origin";
    frame.setAttribute("sandbox", "allow-scripts allow-same-origin allow-presentation");
    frame.src = youtube + "/embed/" + encodeURIComponent(entry.item.content) +
      "?enablejsapi=1&playsinline=1&controls=0&origin=" + encodeURIComponent(location.origin);
    frame.addEventListener("load", function () {
      if (!active.has(entry.id)) return;
      clearInterval(entry.handshake);
      entry.handshake = setInterval(function () {
        frame.contentWindow?.postMessage(JSON.stringify({ event: "listening", id: entry.id }), youtube);
      }, 250);
    });
    entry.box.appendChild(frame);
  }

  // Cuebot checks the address too. The start is written out here, so it can never bring its own scheme.
  function safeUrl(url) {
    if (/^https:\/\//i.test(url)) return "https://" + url.slice(8);
    if (/^http:\/\//i.test(url)) return "http://" + url.slice(7);
    return url.indexOf("/assets/") === 0 ? "/assets/" + url.slice(8) : "";
  }

  function create(stage, state, send, enabled) {
    var item = state.item;
    var box = document.createElement("div");
    box.className = "cuebot-layer";
    box.dataset.item = state.id;
    box.style.zIndex = "10000";
    box.style.left = item.x + (item.percent ? "%" : "px");
    box.style.top = item.y + (item.percent ? "%" : "px");
    if (item.percent) box.style.translate = "-50% -50%";
    box.style.width = item.width ? item.width + "px" : "max-content";
    box.style.height = item.height ? item.height + "px" : "max-content";
    var entry = { box: box, id: state.id, item: item, send: send, started: performance.now() - state.elapsed * 1000 };
    active.set(state.id, entry);
    stage.appendChild(box);
    if (item.enter !== "none" && state.elapsed < 1) box.style.animation = "cuebot-" + item.enter + " 1s -" + state.elapsed + "s both";
    if (item.kind === "YouTube") player(entry);
    else if (item.kind === "Text") {
      var label = document.createElement("div");
      label.className = "cuebot-text";
      label.style.font = "bold " + item.fontSize + "px system-ui, sans-serif";
      label.style.color = item.color;
      label.style.justifyContent = label.style.textAlign = "center";
      label.textContent = item.content;
      box.appendChild(label);
    } else {
      var el = item.kind === "Image" ? document.createElement("img") :
        item.kind === "Sound" ? document.createElement("audio") : document.createElement("video");
      el.className = "cuebot-media";
      el.style.objectFit = "contain";
      if (!item.width) el.style.width = "auto";
      if (!item.height) el.style.height = "auto";
      if (item.kind !== "Image") {
        entry.media = el;
        el.playsInline = true;
        el.volume = item.volume / 100;
        el.addEventListener("loadedmetadata", function () {
          if (!active.has(entry.id)) return;
          report(entry, el.duration);
          var span = el.duration - item.start;
          if (!(span > 0)) return;
          var offset = elapsed(entry);
          if (!item.loop && offset >= span) return;
          el.currentTime = item.start + offset % span;
          el.play().catch(function () {}); // Browser autoplay policies cannot stall the action.
        });
        if (item.loop) el.addEventListener("ended", function () {
          if (!active.has(entry.id)) return;
          el.currentTime = item.start;
          el.play().catch(function () {});
        });
      }
      audio(entry, enabled);
      el.src = safeUrl(item.content);
      box.appendChild(el);
    }
    return entry;
  }

  window.cuebotItems = function (stage, items, enabled, send) {
    active.forEach(function (entry, id) {
      if (!items.some(function (s) { return s.id === id; })) dispose(entry);
    });
    items.forEach(function (s) {
      var remaining = s.duration - s.elapsed;
      if (remaining <= 0) return;
      var entry = active.get(s.id) || create(stage, s, send, enabled);
      audio(entry, enabled);
      if (entry.duration === s.duration) return;
      if (entry.duration && s.elapsed >= 1) entry.box.style.animation = "none";
      entry.duration = s.duration;
      clearTimeout(entry.end);
      clearTimeout(entry.exit);
      if (s.item.exit !== "none") entry.exit = setTimeout(function () {
        entry.box.style.animation = "cuebot-" + s.item.exit + " 1s " + Math.min(0, remaining - 1) + "s both";
      }, Math.max(0, remaining - 1) * 1000);
      entry.end = setTimeout(function () { dispose(entry); }, remaining * 1000);
    });
  };
})();
