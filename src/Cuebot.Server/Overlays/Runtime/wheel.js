(function () {
  "use strict";
  const cfg = window.CUEBOT_EDITOR;
  const url = "/edit/api/" + cfg.overlayId + "/" + cfg.layerId + "/wheel?editor=" + encodeURIComponent(cfg.editor);
  const $ = id => document.getElementById(id);
  const { post, status } = window.CuebotCommon;
  const fail = e => status(e.message, true, "light-dark(#a62633, #ffacac)");
  const rows = () => Array.from($("prizes").children);
  let actions, timer, shownChecks = "[]", dirty = false;
  $("page").textContent = cfg.overlayName;

  function choices(select, selected) {
    select.add(new Option("None", ""));
    for (const a of actions) select.add(new Option(a.name + (a.ready ? "" : " (off or locked)"), a.id));
    if (selected && !actions.some(a => a.id === selected)) select.add(new Option("Missing — choose again", selected));
    select.value = selected || "";
  }

  function add(p) {
    const row = $("prize").content.firstElementChild.cloneNode(true);
    const [color, name, chance, change, action, remove] = row.querySelectorAll("input, select, button");
    color.value = p.color;
    name.value = p.name;
    chance.value = p.chance;
    change.value = p.change;
    choices(action, p.action);
    remove.onclick = () => {
      const next = row.nextElementSibling || row.previousElementSibling;
      row.remove();
      changed();
      (next?.querySelector("button") || $("add")).focus();
    };
    $("prizes").append(row);
    return name;
  }

  function design() {
    return {
      prizes: rows().map(row => {
        const [color, name, chance, change, action] = row.querySelectorAll("input, select");
        return { name: name.value.trim(), color: color.value, chance: +chance.value, change: +change.value, action: action.value || null };
      }),
      fallback: $("fallback").value || null, seconds: +$("seconds").value,
      alwaysShow: $("alwaysShow").checked, tick: $("tick").checked, chime: $("chime").checked,
      refund: $("refund").checked
    };
  }

  function changed() {
    dirty = true;
    status("Unsaved changes");
    update();
  }

  function update() {
    clearTimeout(timer);
    $("results").textContent = "";
    const d = design();
    const total = key => d.prizes.reduce((sum, p) => sum + Math.round(p[key] * 100), 0) / 100;
    const valid = total("chance") === 100 && total("change") === 0 && !$("prizes").querySelector(":invalid") &&
      d.prizes.every(p => p.name) && $("seconds").validity.valid && $("name").value.trim();
    $("total").textContent = total("chance") + "%" + (total("change") ? " · Change " + total("change") : "");
    $("total").classList.toggle("invalid", !valid);
    $("test").disabled = $("simulate").disabled = !valid;
    $("save").disabled = !valid || !dirty;
    $("add").disabled = d.prizes.length >= 40;
    rows().forEach((row, i) => {
      row.querySelector("button").disabled = d.prizes.length <= 2;
      row.querySelectorAll("input, select, button").forEach(field =>
        field.setAttribute("aria-label", field.parentElement === row ? "Remove prize " + (i + 1) :
          field.parentElement.firstChild.textContent + " for prize " + (i + 1)));
    });
    $("wheel").style.visibility = valid ? "visible" : "hidden";
    if (valid) window.cuebotDrawWheel({ ...d, alwaysShow: true, remaining: 0 });
  }

  function live(s) {
    $("live").textContent = (s.needsReset ? "Reset the chances to continue" : s.spinning ? "Spinning" : "Ready") + " · " + s.waiting + " waiting";
    $("chances").textContent = s.design.prizes.map((p, i) => p.name + " " + s.chances[i] + "%").join(" · ");
    $("cancel").disabled = !s.waiting;
    $("reset").disabled = s.spinning;
    checks(s.checks);
  }

  // Names come from viewers and are only ever set as text. The list is left alone while it is the same, so focus stays.
  function checks(list) {
    if (JSON.stringify(list) === shownChecks) return;
    const box = $("checks"), focused = box.contains(document.activeElement);
    shownChecks = JSON.stringify(list);
    box.hidden = !list.length;
    box.querySelector("ul").replaceChildren(...list.map(check => {
      const item = document.createElement("li"), row = document.createElement("div");
      const what = check.prize + " for " + (check.viewer || "an unknown viewer");
      item.append(what + " · " + new Date(check.at).toLocaleString());
      row.className = "line";
      for (const [mode, text] of check.action ? [["give", "Give again"], ["done", "Tick off"]] : [["done", "Tick off"]]) {
        const button = document.createElement("button");
        button.textContent = text;
        button.setAttribute("aria-label", text + ", " + what);
        button.onclick = () => send(mode, check.spin);
        row.append(button);
      }
      item.append(row);
      return item;
    }));
    if (focused) (list.length ? box.querySelector("h3") : $("live").parentElement.querySelector("h2")).focus();
  }

  async function send(mode, spin) {
    const d = design();
    try {
      const result = await post(url, { mode, spin, name: $("name").value.trim(), design: d });
      if (mode === "test") {
        $("results").textContent = "Spinning…";
        window.cuebotDrawWheel({ ...d, spin: performance.now(), audio: true, winner: result.winner, remaining: d.seconds * 1000 });
        clearTimeout(timer);
        timer = setTimeout(() => { $("results").textContent = "Test winner · " + d.prizes[result.winner].name; }, d.seconds * 1000);
      } else if (mode === "simulate") {
        update();
        $("results").textContent = result.wins.map((n, i) => d.prizes[i].name + " " + n + " (" + n / 10 + "%)").join(" · ");
      } else {
        live(result);
        if (mode === "save") { dirty = false; update(); }
        status({ save: "Saved", reset: "Chances reset", cancel: "Waiting spins cancelled", give: "Prize action started", done: "Ticked off" }[mode]);
      }
    } catch (e) { fail(e); }
  }

  async function start() {
    const data = await (await fetch(url)).json();
    if (data.error) throw new Error(data.error);
    actions = data.actions;
    $("name").value = data.name;
    $("seconds").value = data.design.seconds;
    for (const key of ["alwaysShow", "tick", "chime", "refund"]) $(key).checked = data.design[key];
    choices($("fallback"), data.design.fallback);
    data.design.prizes.forEach(add);
    live(data);
    update();
    $("add").onclick = () => {
      add({ name: "New prize", color: "#355bbb", chance: 0, change: 0 }).select();
      changed();
    };
    $("equal").onclick = () => {
      const count = rows().length;
      rows().forEach((row, i) => {
        const numbers = row.querySelectorAll("input[type=number]");
        numbers[0].value = (Math.floor(10000 / count) + (i ? 0 : 10000 % count)) / 100;
        numbers[1].value = 0;
      });
      changed();
    };
    document.querySelector("main").addEventListener("input", changed);
    for (const mode of ["save", "test", "simulate", "reset", "cancel"]) $(mode).onclick = () => send(mode);
    setInterval(async () => {
      if (document.hidden) return;
      try {
        const response = await fetch(url + "&status=1");
        if (response.ok) live(await response.json());
      } catch { $("live").textContent = "Waiting for Cuebot"; }
    }, 2000);
  }
  start().catch(fail);
})();
