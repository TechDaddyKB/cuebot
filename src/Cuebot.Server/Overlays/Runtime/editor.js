// Cuebot widget editor: a settings form built from the widget's FIELDS, its code panes, your own CSS, a live
// preview of unsaved changes (served from the widget port, like overlays) and Emulate buttons that send sample events
// from each platform to the preview only. The preview speaks the same messages as overlay pages (load, event,
// session, SE_API requests), so widgets behave here as they do in OBS.
(function () {
  "use strict";

  var common = window.CuebotCommon;
  var status = common.status;
  var post = common.post;
  var parseObject = common.parseObject;
  var cfg = window.CUEBOT_EDITOR || {};
  var auth = "editor=" + encodeURIComponent(cfg.editor);
  var api = "/edit/api/" + encodeURIComponent(cfg.overlayId) + "/" + encodeURIComponent(cfg.layerId);
  var PANES = { html: "HTML", css: "CSS", js: "JS", fields: "Fields (JSON)", data: "Data (JSON)", cssOverride: "My CSS" };
  var HINTS = {
    html: "The widget's HTML. {field} and {{field}} are replaced with the field's value.",
    css: "The widget's CSS. {field} placeholders work here too.",
    js: "The widget's JavaScript. It gets onWidgetLoad, onEventReceived and SE_API, as on StreamElements.",
    fields: "The settings schema: field name → {type, label, value, group, ...}. The Settings tab is built from it.",
    data: "Saved setting values (what the Settings tab edits).",
    cssOverride: "Your own CSS, applied after the widget's. Restyle a bought widget here without touching its code; chat messages carry the platform in data.service (\"twitch\", \"kick\", \"rumble\", \"youtube\"). For Cuebot's chat box set Layout to YouTube popout and paste a YouTube chat CSS theme here."
  };

  var state = { html: "", css: "", js: "", fields: "{}", data: "{}", cssOverride: "" };
  var fields = {};
  var data = {};
  var tab = "settings";
  var dirty = false;
  var badData = false;   // the saved Data is not a JSON object: the Settings form must not overwrite it with {}
  var review = null;     // {hash} while imported code waits for approval; it is only shown as text then
  var reviewedWidget = false;
  var previewTimer = null;
  var previewDoc = null;

  var $ = function (id) { return document.getElementById(id); };
  var frame = $("preview");
  var preview = common.preview(cfg, frame);
  var sendToPreview = preview.send;

  // ---- State ------------------------------------------------------------------------------------------------------

  function valueOf(key) {
    if (Object.prototype.hasOwnProperty.call(data, key)) return data[key];
    return fields[key] ? fields[key].value : undefined;
  }

  function setValue(key, value) {
    if (badData) {
      status("Data is not a JSON object, so settings cannot be changed here. Fix it in the Data tab first.", true);
      return;
    }
    data[key] = value;
    state.data = JSON.stringify(data, null, 2);
    if (tab === "data") $("code").value = state.data;
    changed();
  }

  function changed() {
    dirty = true;
    $("save").disabled = false;
    updateApprove();
    status(reviewedWidget ? "Save and approve your changes to preview them." : "Unsaved changes");
    schedulePreview();
  }

  // ---- Settings form ----------------------------------------------------------------------------------------------

  function el(tag, attrs, children) {
    var node = document.createElement(tag);
    Object.keys(attrs || {}).forEach(function (k) {
      if (k === "text") node.textContent = attrs[k];
      else if (k in node && typeof attrs[k] !== "string") node[k] = attrs[k];
      else node.setAttribute(k, attrs[k]);
    });
    (children || []).forEach(function (c) { if (c) node.appendChild(c); });
    return node;
  }

  function isHex(color) { return /^#[0-9a-f]{6}$/i.test(String(color || "")); }

  function upload(file, done) {
    status("Uploading " + file.name + "…");
    post("/edit/api/assets?" + auth + "&name=" + encodeURIComponent(file.name), file, true)
      .then(function (json) { status("Uploaded " + file.name); done(json.url); })
      .catch(function (e) { status("Upload failed: " + e.message, true); });
  }

  function control(key, f) {
    var type = String(f.type || "text");
    var value = valueOf(key);
    var id = "f-" + key;
    switch (type) {
      case "checkbox":
        var box = el("input", { type: "checkbox", id: id });
        box.checked = value === true || value === "true";
        box.addEventListener("change", function () { setValue(key, box.checked); });
        return el("label", { class: "check" }, [box, document.createTextNode(f.label || key)]);
      case "number":
      case "slider":
        var num = el("input", { type: "number", id: id });
        if (f.min !== undefined) num.min = f.min;
        if (f.max !== undefined) num.max = f.max;
        if (f.step !== undefined) num.step = f.step;
        num.value = value === undefined ? "" : value;
        num.addEventListener("input", function () { if (num.value !== "") setValue(key, Number(num.value)); });
        if (type === "number") return num;
        var range = el("input", { type: "range" });
        range.min = f.min !== undefined ? f.min : 0;
        range.max = f.max !== undefined ? f.max : 100;
        range.step = f.step !== undefined ? f.step : 1;
        range.value = value === undefined ? 0 : value;
        range.addEventListener("input", function () { num.value = range.value; setValue(key, Number(range.value)); });
        num.addEventListener("input", function () { range.value = num.value; });
        num.style.width = "90px";
        return el("div", { class: "row" }, [range, num]);
      case "colorpicker":
        var text = el("input", { type: "text", id: id });
        text.value = value === undefined ? "" : value;
        var picker = el("input", { type: "color" });
        picker.value = isHex(text.value) ? text.value : "#000000";
        picker.addEventListener("input", function () { text.value = picker.value; setValue(key, picker.value); });
        text.addEventListener("input", function () { if (isHex(text.value)) picker.value = text.value; setValue(key, text.value); });
        return el("div", { class: "row" }, [picker, text]);
      case "dropdown":
        var select = el("select", { id: id });
        var options = f.options || {};
        Object.keys(options).forEach(function (v) {
          var option = el("option", { value: v, text: String(options[v]) });
          if (String(value) === v) option.selected = true;
          select.appendChild(option);
        });
        select.addEventListener("change", function () { setValue(key, select.value); });
        return select;
      case "textarea":
        var area = el("textarea", { id: id });
        area.value = value === undefined ? "" : value;
        area.addEventListener("input", function () { setValue(key, area.value); });
        return area;
      case "button":
        var button = el("button", { type: "button", text: f.label || key });
        button.addEventListener("click", function () {
          // "saves": a control that changes the real widget (Empty the cup, Start over): what the widget stores
          // while handling the click goes to Cuebot, not only to the preview (see previewStore).
          if (f.saves) savesUntil = Date.now() + 3000;
          // Both ways StreamElements sends a click: an emulated event whose listener is "widget-button" (Cuebot's own
          // widgets read this one), and the "widget-button" listener its documentation describes.
          var click = { field: key, value: f.value === undefined ? "" : f.value };
          sendToPreview({ type: "event", listener: "event:test", event: { listener: "widget-button", field: click.field, value: click.value } });
          sendToPreview({ type: "event", listener: "widget-button", event: click });
        });
        return button;
      case "image-input":
      case "video-input":
      case "sound-input":
      case "audio-input":
        var multiple = f.multiple === true;
        var url = el(multiple ? "textarea" : "input", { type: "text", id: id, placeholder: multiple ? "One address per line" : "Address or upload" });
        url.value = multiple ? [].concat(value || []).join("\n") : (value || "");
        var commit = function () {
          setValue(key, multiple ? url.value.split("\n").map(function (s) { return s.trim(); }).filter(Boolean) : url.value.trim());
        };
        url.addEventListener("change", commit);
        var file = el("input", { type: "file", accept: type === "image-input" ? "image/*" : type === "video-input" ? "video/*" : "audio/*" });
        file.style.display = "none";
        var pick = el("button", { type: "button", text: "Upload…" });
        pick.addEventListener("click", function () { file.click(); });
        file.addEventListener("change", function () {
          if (!file.files[0]) return;
          upload(file.files[0], function (address) {
            url.value = multiple && url.value.trim() ? url.value.trim() + "\n" + address : address;
            commit();
          });
          file.value = "";
        });
        var parts = [url, pick, file];
        if (type === "image-input" && !multiple && value && !review) parts.push(el("img", { class: "thumb", src: value, alt: "" }));
        return el("div", { class: "row" }, parts);
      default:
        var input = el("input", { type: "text", id: id });
        input.value = value === undefined || value === null ? "" : value;
        if (type === "googleFont" || type === "fontpicker") input.placeholder = "Google Font name, e.g. Poppins";
        input.addEventListener("input", function () { setValue(key, input.value); });
        return input;
    }
  }

  function renderForm() {
    var form = $("form");
    form.textContent = "";
    var keys = Object.keys(fields).filter(function (k) {
      var f = fields[k];
      return f && typeof f === "object" && f.type !== "hidden";
    });
    if (keys.length === 0) {
      form.appendChild(el("p", { class: "muted", text: "This widget has no settings. Its FIELDS pane is empty." }));
      return;
    }
    var groups = {};
    var order = [];
    keys.forEach(function (k) {
      var g = fields[k].group || "Settings";
      if (!groups[g]) { groups[g] = []; order.push(g); }
      groups[g].push(k);
    });
    order.forEach(function (g, i) {
      var box = el("details", { class: "group" }, [el("summary", { text: g })]);
      box.open = i === 0 || order.length <= 3;
      groups[g].forEach(function (k) {
        var f = fields[k];
        var label = f.type === "checkbox" || f.type === "button" ? null : el("label", { for: "f-" + k, text: f.label || k });
        box.appendChild(el("div", { class: "field" }, [label, control(k, f)]));
      });
      form.appendChild(box);
    });
  }

  // ---- Tabs and code panes ----------------------------------------------------------------------------------------

  function showTab(name) {
    if (!commitCode()) return;   // invalid Fields or Data: stay, so the typed text is not lost
    tab = name;
    document.querySelectorAll(".tabs button").forEach(function (b) { b.classList.toggle("active", b.dataset.tab === name); });
    $("panel-settings").classList.toggle("active", name === "settings");
    $("panel-code").classList.toggle("active", name !== "settings");
    if (name === "settings") {
      renderForm();
      return;
    }
    $("code-hint").textContent = HINTS[name] || "";
    $("code").value = state[name];
    $("code").setAttribute("aria-label", PANES[name]);
  }

  /** Applies the code pane being left: FIELDS and DATA must stay JSON objects. */
  function commitCode() {
    if (tab === "settings") return true;
    var text = $("code").value;
    if (tab === "fields" || tab === "data") {
      var parsed = parseObject(text);
      if (parsed === null) {
        status((tab === "fields" ? "Fields" : "Data") + " is not a JSON object; fix it before leaving this tab.", true);
        return false;
      }
      if (tab === "fields") fields = parsed;
      else { data = parsed; badData = false; }
    }
    state[tab] = text;
    return true;
  }

  // ---- Approval of imported code ----------------------------------------------------------------------------------

  /** Shows the approval in place of the preview while the saved code waits, with that code as plain text. */
  function showReview(code) {
    review = code.needsApproval ? { hash: code.hash } : null;
    $("review").hidden = !review;
    $("preview-side").classList.toggle("locked", !!review);
    $("review-read").checked = false;
    var box = $("review-code");
    box.textContent = "";
    if (review) {
      Object.keys(PANES).forEach(function (k) {
        if (!code[k]) return;
        box.appendChild(el("h3", { text: PANES[k] }));
        box.appendChild(el("pre", { text: code[k] }));
      });
    }
    updateApprove();
  }

  function updateApprove() {
    $("approve").disabled = !review || dirty || !$("review-read").checked;
    $("review-hint").textContent = dirty ? "Save your changes first, then read and approve what you saved." : "";
  }

  function approve() {
    $("approve").disabled = true;
    post(api + "/approve?" + auth, { hash: review.hash }).then(function () {
      showReview({});
      renderForm();
      refreshPreview();
      status("Approved. This code can run now.");
    }).catch(function (e) {
      updateApprove();
      status("Not approved: " + e.message, true);
    });
  }

  // ---- Preview ----------------------------------------------------------------------------------------------------

  function schedulePreview() {
    clearTimeout(previewTimer);
    previewTimer = setTimeout(refreshPreview, 500);
  }

  function refreshPreview() {
    if (review || (reviewedWidget && dirty) || !commitCode()) return;
    post(api + "/preview?" + auth, state).then(function (doc) {
      previewDoc = doc;
      preview.show(doc.src);
    }).catch(function (e) { status("Preview failed: " + e.message, true); });
  }

  frame.addEventListener("load", function () {
    if (!previewDoc || !frame.src) return;
    preview.loaded = true;
    sendToPreview({
      type: "load",
      widgetDuration: previewDoc.widgetDuration || 0,
      detail: {
        channel: { username: "", apiToken: "", id: "", providerId: "", avatar: "" },
        currency: previewDoc.currency || { code: "USD", name: "U.S. Dollar", symbol: "$" },
        fieldData: previewDoc.fieldData || {},
        recents: previewDoc.recents || [],
        session: { data: previewDoc.session || {}, settings: { autoReset: true, calendar: true, resetOnStart: false } },
        overlay: { isEditorMode: true, muted: !!previewDoc.alerts?.muted, paused: !!previewDoc.alerts?.paused },
        polls: previewDoc.polls || [],
        giveaway: previewDoc.giveaway || null,
        media: previewDoc.media || null,
        queue: previewDoc.queue || null,
        emulated: true
      }
    });
  });

  // SE_API requests from the preview. Its SE_API.store writes stay in this page (previewStore), so testing a widget
  // here (test buttons, Emulate) never changes what the overlay in OBS shows; reads see the preview's own writes
  // first, then Cuebot's saved values. Buttons marked "saves" in fields.json (Empty the cup, Start over, Start the
  // countdown again) are meant for the real widget: for a moment after one is clicked, writes go to Cuebot.
  var previewStore = {};
  var savesUntil = 0;
  preview.onRequest(function (request) {
    var key = request.data && typeof request.data.key === "string" ? request.data.key : null;
    if (request.request === "store_set" && key !== null && Date.now() < savesUntil) {
      delete previewStore[key];   // from now on the preview reads the saved value again
    } else if (request.request === "store_set" && key !== null) {
      previewStore[key] = JSON.parse(JSON.stringify(request.data.value === undefined ? null : request.data.value));
      sendToPreview({ type: "response", id: request.id, result: null });
      return;
    }
    if (request.request === "store_get" && key !== null && Object.prototype.hasOwnProperty.call(previewStore, key)) {
      sendToPreview({ type: "response", id: request.id, result: previewStore[key] });
      return;
    }
    preview.forward(api + "/request?" + auth, request);
  });

  // ---- Load and save ----------------------------------------------------------------------------------------------

  function save() {
    if (!commitCode()) return;
    $("save").disabled = true;
    status("Saving…");
    post(api + "?" + auth, state).then(function (saved) {
      dirty = false;
      if (!review && !saved.needsApproval) {
        status("Saved. Overlays using this widget reload now.");
        return;
      }
      // The approval is for what is saved now, so show that.
      return fetch(api + "?" + auth, { cache: "no-store" }).then(function (r) { return r.json(); }).then(function (code) {
        showReview(code);
        renderForm();
        status("Saved. Read and approve the code before it can run.");
      });
    }).catch(function (e) {
      $("save").disabled = false;
      status("Could not save: " + e.message, true);
    });
  }

  function load() {
    $("widget-name").textContent = cfg.name || "Widget";
    $("overlay-name").textContent = cfg.overlayName ? "on " + cfg.overlayName : "";
    fetch(api + "?" + auth, { cache: "no-store" }).then(function (r) { return r.json(); }).then(function (code) {
      reviewedWidget = !!(code.reviewedWidget || code.needsApproval);
      Object.keys(state).forEach(function (k) { state[k] = code[k] || (k === "fields" || k === "data" ? "{}" : ""); });
      fields = parseObject(state.fields) || {};
      var savedData = parseObject(state.data);
      badData = savedData === null;
      data = savedData || {};
      showReview(code);
      renderForm();
      refreshPreview();
      status(badData ? "Data is not a JSON object. Fix it in the Data tab before changing settings." : "", badData);
    }).catch(function (e) { status("Could not load the widget: " + e.message, true); });
  }

  document.querySelectorAll(".tabs button").forEach(function (b) {
    b.addEventListener("click", function () { showTab(b.dataset.tab); });
  });
  $("code").addEventListener("input", function () {
    if (tab !== "fields" && tab !== "data") state[tab] = $("code").value;
    changed();
  });
  $("code").addEventListener("keydown", function (e) {
    if (e.key !== "Tab" || e.shiftKey || reviewedWidget) return;
    e.preventDefault();
    var t = e.target;
    var start = t.selectionStart;
    t.setRangeText("  ", start, t.selectionEnd, "end");
    t.dispatchEvent(new Event("input"));
  });
  $("save").addEventListener("click", save);
  $("review-read").addEventListener("change", updateApprove);
  $("approve").addEventListener("click", approve);
  // Reset: the preview starts over without what pretend events and test buttons stored (hype cup balls, boss HP).
  $("emulate-clear").addEventListener("click", function () { previewStore = {}; refreshPreview(); });
  common.bindPage(save, function () { return dirty; }, preview.fit);

  // Emulate: sample events from each platform, sent to the preview only.
  common.renderEmulate(cfg.emulate, function (platform, kind) { common.emulate(auth, preview, platform, kind); });
  preview.fit();
  load();
})();
