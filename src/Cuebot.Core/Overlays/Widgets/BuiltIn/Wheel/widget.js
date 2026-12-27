// The page only draws. A spin is a server-selected index and the time left to reach its centre.
(function () {
  "use strict";
  const canvas = document.getElementById("wheel");
  const ctx = canvas.getContext("2d");
  const turn = 2 * Math.PI;
  let state, frame, until, heard, lastTick, audio, muted = false;
  function sound(frequency, length) {
    if (!state.audio || muted || !window.AudioContext) return;
    audio ||= new AudioContext();
    const osc = audio.createOscillator(), gain = audio.createGain();
    osc.connect(gain).connect(audio.destination);
    osc.frequency.value = frequency;
    gain.gain.setValueAtTime(.09, audio.currentTime);
    gain.gain.exponentialRampToValueAtTime(.001, audio.currentTime + length);
    osc.start();
    osc.stop(audio.currentTime + length);
  }

  function circle(r, fill) {
    ctx.beginPath();
    ctx.arc(0, 0, r, 0, turn);
    ctx.fillStyle = fill;
    ctx.fill();
  }

  function label(text, size, width, y, fill) {
    ctx.fillStyle = fill;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.font = "800 " + size + "px system-ui, sans-serif";
    const measured = ctx.measureText(text).width;
    if (measured > width) {
      size = Math.max(size * .7, size * width / measured);
      ctx.font = "800 " + size + "px system-ui, sans-serif";
    }
    if (ctx.measureText(text).width <= width + .1) {
      ctx.fillText(text, 0, y);
      return;
    }
    const shown = Array.from(text);
    while (shown.length && ctx.measureText(shown.join("") + "…").width > width) shown.pop();
    ctx.fillText(shown.join("") + (shown.length < Array.from(text).length ? "…" : ""), 0, y);
  }

  function paint() {
    const now = performance.now();
    const t = state.spin ? Math.max(0, Math.min(1, 1 - (until - now) / (state.seconds * 1000))) : 0;
    const landed = t === 1;
    const progress = 1 - Math.pow(1 - t, 3);
    const angle = -turn / 4 + (state.spin ? (4 * turn - state.mid) * progress : 0);
    const diameter = Math.max(256, Math.min(2048, Math.ceil(Math.min(canvas.clientWidth, canvas.clientHeight) * devicePixelRatio)));
    if (canvas.width !== diameter) canvas.width = canvas.height = diameter;
    ctx.setTransform(diameter / 1000, 0, 0, diameter / 1000, diameter / 2, diameter / 2);
    ctx.clearRect(-500, -500, 1000, 1000);
    if (!state.spin && !state.alwaysShow) return;
    circle(476, "#14182f");
    circle(461, "#fff5da");
    circle(452, "#14182f");
    let start = angle;
    const pointer = ((-turn / 4 - angle) % turn + turn) % turn;
    for (const [index, p] of state.prizes.entries()) {
      const arc = p.chance / 100 * turn;
      if (!arc) continue;
      if (pointer >= start - angle && pointer < start - angle + arc && lastTick !== index) {
        if (state.tick && state.spin && lastTick != null && !landed) sound(1120, .042);
        lastTick = index;
      }
      ctx.beginPath();
      ctx.moveTo(0, 0);
      ctx.arc(0, 0, 446, start, start + arc);
      ctx.closePath();
      ctx.fillStyle = p.color;
      ctx.fill();
      ctx.strokeStyle = "#14182f";
      ctx.lineWidth = Math.min(5, arc * 50);
      ctx.stroke();
      const middle = start + arc / 2;
      start += arc;
      if (p.chance < 1.5) continue;
      const rgb = p.color.slice(1).match(/../g).map(c => Math.pow(parseInt(c, 16) / 255, 2.2));
      const ink = rgb[0] * .213 + rgb[1] * .715 + rgb[2] * .072 > .195 ? "#101529" : "white";
      ctx.save();
      ctx.rotate(middle);
      ctx.translate(landed && index === state.winner ? 242 : 276, 0);
      if (Math.cos(middle) < 0) ctx.rotate(Math.PI);
      const size = Math.min(49, arc * 193);
      label(p.name, size, landed && index === state.winner ? 202 : 280, arc > .37 ? -18 : 0, ink);
      if (arc > .37) label(p.chance + "%", 29, 220, 33, ink);
      ctx.restore();
    }
    circle(107, "#14182f");
    circle(92, "#fff5da");
    circle(82, "#f6b951");
    ctx.fillStyle = "#161c39";
    ctx.beginPath();
    for (let i = 0; i < 10; i++) {
      const a = i * turn / 10 - turn / 4, r = i % 2 ? 26 : 56;
      ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
    }
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(-52, -487);
    ctx.lineTo(52, -487);
    ctx.lineTo(0, -374);
    ctx.closePath();
    ctx.lineJoin = "round";
    ctx.strokeStyle = "#14182f";
    ctx.lineWidth = 16;
    ctx.stroke();
    ctx.fillStyle = "#ffcf62";
    ctx.fill();
    if (landed) {
      const prize = state.prizes[state.winner];
      ctx.beginPath();
      ctx.roundRect(-416, -74, 832, 148, 38);
      ctx.fillStyle = "#14182f";
      ctx.fill();
      ctx.strokeStyle = "#ffcf62";
      ctx.lineWidth = 8;
      ctx.stroke();
      label(prize.name, 65, 750, -15, "white");
      label(prize.chance + "%", 30, 700, 37, "#ffcf62");
      canvas.setAttribute("aria-label", "Winner, " + prize.name + ", " + prize.chance + "%");
      if (state.spin !== heard && state.chime) sound(784, .52);
      heard = state.spin;
    } else if (state.spin) frame = requestAnimationFrame(paint);
  }

  function show(next) {
    if (!next) return;
    cancelAnimationFrame(frame);
    if (next.spin && next.spin !== state?.spin && next.remaining <= 0) heard = next.spin;
    until = performance.now() + next.remaining;
    state = next;
    let before = 0;
    if (state.spin) {
      for (let i = 0; i < state.winner; i++) before += state.prizes[i].chance;
      state.mid = (before + state.prizes[state.winner].chance / 2) * turn / 100;
    }
    canvas.setAttribute("aria-label", state.prizes.map(p => p.name + " " + p.chance + "%").join(", "));
    lastTick = null;
    paint();
  }

  window.addEventListener("onWidgetLoad", e => {
    muted = !!e.detail.overlay?.muted;
    show(e.detail.wheel);
  });
  window.addEventListener("onEventReceived", e => {
    if (e.detail.listener === "cuebot-wheel") show(e.detail.event);
    if (e.detail.listener === "alertService:toggleSound") muted = !!e.detail.event.muted;
  });
  window.addEventListener("resize", () => { if (state) { cancelAnimationFrame(frame); paint(); } });
  window.cuebotDrawWheel = show;
})();
