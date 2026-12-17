(() => {
  "use strict";
  const drums = [
    { key: "A", name: "踩镲", en: "HI-HAT", hand: "left" }, { key: "S", name: "军鼓", en: "SNARE", hand: "left" },
    { key: "D", name: "底鼓", en: "KICK", hand: "left" }, { key: "F", name: "嗵鼓 1", en: "HIGH TOM", hand: "left" },
    { key: "H", name: "吊镲", en: "CRASH", hand: "right" }, { key: "J", name: "嗵鼓 2", en: "MID TOM", hand: "right" },
    { key: "K", name: "落地嗵", en: "FLOOR TOM", hand: "right" }, { key: "L", name: "叮叮镲", en: "RIDE", hand: "right" }
  ];
  // Keep the same step charts as JinglePaws/KitRules.cs: eight layers per groove,
  // in drum order HH, SD, KD, HT, CR, MT, FT, RD.
  const charts = [
    ["H.H.H.H.H.H.H.H.", "....S.......S...", "K...K...K...K...", "..T.T..T.T..T.T.", "..R.R...R.R...R.", "......M...M...M.", "..F...F...F...F.", "........D......."],
    ["H.H.H.H.H.H.H.H.", "....S.......S...", "K..K..K...K..K..", ".......T........", "............R...", "....M....M....M.", "..F.......F.....", "..............D."],
    ["H.H.H.H.H.H.H.H.", "....S.......S...", "K...K.....K...K.", "......T...T.....", "....R...R...R...", "..M...M...M.....", ".......F......F.", "..........D....."]
  ];
  const grooveNames = ["叮当爪", "小鼓手", "雪橇铃"];
  const drumLetters = "HSDKTRMFD";
  const keys = document.getElementById("drum-keys");
  const left = document.getElementById("left-keys"), right = document.getElementById("right-keys");
  const status = document.getElementById("deck-status"), muteButton = document.getElementById("deck-mute");
  const autoButton = document.getElementById("auto-demo"), hint = document.getElementById("deck-hint");
  const grooveButtons = [...document.querySelectorAll(".groove-button")];
  const pads = [], held = new Set(), mouseHeld = new Set(), voices = [];
  // Optional replacement drum hits: drop 01-hihat.wav … 08-ride.wav into site/sounds/ (or the
  // folder next to index.html) and each file that loads replaces the synthesized voice.
  const sampleNames = ["01-hihat", "02-snare", "03-kick", "04-high-tom", "05-crash", "06-mid-tom", "07-floor-tom", "08-ride"];
  const sampleBuffers = new Array(8).fill(null);
  let sampleMode = true;
  let ctx = null, master = null, noiseBuffer = null, muted = false, auto = false, groove = 0, step = 0, timer = null, nextStep = 0, fallback = null;
  const names = ["HH", "SD", "KD", "HT", "CR", "MT", "FT", "RD"];
  drums.forEach((drum, i) => {
    const button = document.createElement("button");
    button.type = "button"; button.className = "drum-pad"; button.dataset.drum = String(i);
    button.setAttribute("aria-label", `${drum.name}，按键 ${drum.key}`);
    button.innerHTML = `<span class="number">0${i + 1}</span><kbd>${drum.key}</kbd><span class="drum-name">${drum.name}</span><span class="drum-kind">${drum.en}</span>`;
    button.addEventListener("pointerdown", e => { e.preventDefault(); button.setPointerCapture(e.pointerId); mouseHeld.add(i); button.classList.add("hit"); play(i, e.shiftKey ? 1 : .83); if (auto) stopAuto(true); });
    const end = () => { mouseHeld.delete(i); if (!held.has(i)) button.classList.remove("hit"); };
    button.addEventListener("pointerup", end); button.addEventListener("pointercancel", end); button.addEventListener("lostpointercapture", end);
    button.addEventListener("contextmenu", e => e.preventDefault());
    pads.push(button); keys.appendChild(button);
    const item = document.createElement("div"); item.className = "map-item";
    item.innerHTML = `<kbd>${drum.key}</kbd><span>${drum.name}</span>`;
    (drum.hand === "left" ? left : right).appendChild(item);
  });
  const ensureAudio = () => {
    if (!ctx) {
      const AudioCtor = window.AudioContext || window.webkitAudioContext;
      if (!AudioCtor) { setStatus("当前浏览器不支持合成鼓声，请用桌面版"); return false; }
      try {
        ctx = new AudioCtor(); master = ctx.createGain(); master.gain.value = muted ? 0 : .74; master.connect(ctx.destination);
        noiseBuffer = ctx.createBuffer(1, ctx.sampleRate * 2, ctx.sampleRate);
        const data = noiseBuffer.getChannelData(0); for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
      } catch (e) { ctx = null; setStatus("浏览器暂时无法启用声音，请用桌面版体验"); return false; }
      loadSamples();
    }
    if (ctx.state === "suspended") ctx.resume().catch(() => {});
    return true;
  };
  const setStatus = text => { status.textContent = text; };
  const sampleButton = document.getElementById("deck-samples");
  const reportSamples = () => {
    const n = sampleBuffers.filter(Boolean).length;
    if (sampleButton && n > 0) { sampleButton.hidden = false; sampleButton.textContent = "♪ 自定义音频"; sampleButton.setAttribute("aria-pressed", "true"); }
    if (n > 0) setStatus(`鼓组已就绪 · 已启用 ${n} 个自定义音频`);
  };
  const loadSamples = () => {
    sampleNames.forEach((name, i) => {
      // "sounds/" beside the page (site/sounds, docs/sounds); the plain name covers a flat folder too.
      const urls = ["sounds/" + name + ".wav", name + ".wav"];
      const attempt = k => {
        if (k >= urls.length || sampleBuffers[i] || !ctx) { if (k >= urls.length) reportSamples(); return; }
        fetch(urls[k]).then(r => r.ok ? r.arrayBuffer() : Promise.reject(r.status))
          .then(buf => ctx.decodeAudioData(buf)).then(audio => { sampleBuffers[i] = audio; reportSamples(); }).catch(() => attempt(k + 1));
      };
      attempt(0);
    });
  };
  const live = () => { if (fallback) { clearTimeout(fallback); fallback = null; } setStatus("鼓组已就绪 · 声音已开启"); };
  const output = gain => {
    if (gain !== null) gain.connect(master);
    return (node, end) => { if (gain !== null) gain.gain.setValueAtTime(0, end + .035); };
  };
  const tone = (type, f, end, gain, dest) => {
    const osc = ctx.createOscillator(), amp = ctx.createGain(); osc.type = type; osc.frequency.value = f; osc.connect(amp); amp.gain.value = gain;
    if (dest) amp.connect(dest); osc.start(); osc.stop(end);
  };
  const noise = (end, gain, dest, filterType, frequency, q = .7) => {
    const source = ctx.createBufferSource(), filter = ctx.createBiquadFilter(), amp = ctx.createGain();
    source.buffer = noiseBuffer; source.loop = true; source.playbackRate.value = .8 + Math.random() * .4;
    filter.type = filterType; filter.frequency.value = frequency; filter.Q.value = q; amp.gain.value = gain;
    source.connect(filter); filter.connect(amp); amp.connect(dest); source.start(); source.stop(end);
  };
  function play(drum, velocity = .83) {
    if (!ensureAudio()) return;
    const t = ctx.currentTime + .003, gain = ctx.createGain(), out = output(gain);
    const clip = sampleMode ? sampleBuffers[drum] : null;
    if (clip) {
      const src = ctx.createBufferSource(), amp = ctx.createGain(); src.buffer = clip; amp.gain.value = velocity; src.connect(amp); amp.connect(gain); src.start(t);
      if (gain.gain) out(gain, t + clip.duration);
      if (!auto) { setStatus(`${names[drum]} · 自定义音频`); fallback = setTimeout(() => { if (!auto) setStatus("鼓组已就绪 · 声音已开启"); }, 850); }
      return;
    }
    voices.push({ gain, end: t + 1.22 });
    if (voices.length > 24) { const oldest = voices.shift(); oldest.gain.gain.setTargetAtTime(0, ctx.currentTime, .015); oldest.gain.disconnect(); }
    const end = t + [.15, .34, .46, .40, 1.15, .43, .53, .56][drum];
    if (drum === 0) {
      noise(end, .29 * velocity, gain, "highpass", 7200, 1.2); noise(end, .07 * velocity, gain, "bandpass", 4000, 3);
      [3520, 5270, 6640].forEach((f, i) => tone(i ? "triangle" : "sine", f, end, .039 * velocity / (i + 1), gain));
    } else if (drum === 1) {
      const body = ctx.createOscillator(), bAmp = ctx.createGain(); body.type = "triangle"; body.frequency.setValueAtTime(206, t); body.frequency.exponentialRampToValueAtTime(157, t + .065);
      bAmp.gain.setValueAtTime(.59 * velocity, t); bAmp.gain.exponentialRampToValueAtTime(.001, t + .20); body.connect(bAmp); bAmp.connect(gain); body.start(t); body.stop(end);
      noise(end, .47 * velocity, gain, "bandpass", 2150, .64);
    } else if (drum === 2) {
      const body = ctx.createOscillator(), bAmp = ctx.createGain(); body.type = "sine"; body.frequency.setValueAtTime(153, t); body.frequency.exponentialRampToValueAtTime(46, t + .12);
      bAmp.gain.setValueAtTime(.99 * velocity, t); bAmp.gain.exponentialRampToValueAtTime(.001, t + .42); body.connect(bAmp); bAmp.connect(gain); body.start(t); body.stop(end);
      noise(t + .032, .115 * velocity, gain, "lowpass", 900, .5);
    } else if (drum === 3 || drum === 5 || drum === 6) {
      const [f0, f1, decay, level] = drum === 3 ? [235, 159, 19, .73] : drum === 5 ? [184, 121, 17, .79] : [140, 84, 14, .86];
      const body = ctx.createOscillator(), bAmp = ctx.createGain(); body.type = "sine"; body.frequency.setValueAtTime(f0, t); body.frequency.exponentialRampToValueAtTime(f1, t + .12);
      bAmp.gain.setValueAtTime(level * velocity, t); bAmp.gain.exponentialRampToValueAtTime(.001, t + .50); body.connect(bAmp); bAmp.connect(gain); body.start(t); body.stop(end);
      const over = ctx.createOscillator(), oAmp = ctx.createGain(); over.type = "triangle"; over.frequency.setValueAtTime(f0 * 1.56, t); over.frequency.exponentialRampToValueAtTime(f1 * 1.46, t + .085);
      oAmp.gain.setValueAtTime(.15 * velocity, t); oAmp.gain.exponentialRampToValueAtTime(.001, t + .18); over.connect(oAmp); oAmp.connect(gain); over.start(t); over.stop(end);
      noise(t + .025, .095 * velocity, gain, "lowpass", 1200, .6);
    } else if (drum === 4) {
      const g = ctx.createGain(); g.gain.setValueAtTime(.39 * velocity, t); g.gain.exponentialRampToValueAtTime(.001, end); g.connect(gain);
      noise(end, .75, g, "highpass", 3200, .4); noise(end, .19, g, "bandpass", 1800, .7);
      [1870, 2625, 3120, 4190, 5510].forEach((f, i) => tone("sine", f + Math.random() * 40, end, .046 / (i + 1), g));
    } else {
      [3820, 5140, 6950, 8680].forEach((f, i) => tone("sine", f, end, .089 / (i * .5 + 1), gain));
      noise(end, .26 * velocity, gain, "highpass", 7600, .5);
    }
    if (gain.gain) out(gain, end);
    if (!auto) { setStatus(`${names[drum]} · 正在发声`); fallback = setTimeout(() => { if (!auto) setStatus("鼓组已就绪 · 声音已开启"); }, 850); }
  }
  const stopAuto = silent => {
    if (timer) clearInterval(timer); timer = null; auto = false; held.clear(); pads.forEach(p => p.classList.remove("hit"));
    autoButton.textContent = "▶ 自动打一段"; autoButton.setAttribute("aria-pressed", "false");
    if (!silent) setStatus("鼓组已就绪 · 声音已开启");
    else hint.textContent = "轮到你了。按一个鼓垫，或者再点一次「自动打一段」。";
  };
  const startAuto = () => {
    if (!ensureAudio()) return;
    stopAuto(true); auto = true; step = 0; nextStep = ctx.currentTime + .14; live(); hint.textContent = "正在演奏「" + grooveNames[groove] + "」· 按任意鼓垫即可加入。";
    autoButton.textContent = "■ 停止演奏"; autoButton.setAttribute("aria-pressed", "true");
    timer = setInterval(() => {
      if (!auto || ctx.currentTime + .08 < nextStep) return;
      if (nextStep < ctx.currentTime - .20) nextStep = ctx.currentTime + .02;
      const layer = charts[groove][step] || "";
      const letter = layer[step];
      for (let d = 0; d < 8; d++) if (letter && letter !== "." && letter === drumLetters[d]) {
        play(d, [1, .89, .98, .75, .88, .79, .83, .74][d]);
        pads[d].classList.add("hit"); held.add(d); setTimeout(() => { held.delete(d); if (!mouseHeld.has(d)) pads[d].classList.remove("hit"); }, 105);
      }
      nextStep += 60 / 96 / 4; step = (step + 1) % 16;
    }, 25);
  };
  window.addEventListener("keydown", e => {
    if (e.ctrlKey || e.metaKey || e.altKey || e.repeat || e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement) return;
    const i = drums.findIndex(d => d.key === e.key.toUpperCase()); if (i < 0) return;
    if (e.code === "KeyM" || document.getElementById("play").contains(document.activeElement)) e.preventDefault();
    held.add(i); pads[i].classList.add("hit"); if (auto) stopAuto(true); play(i, e.shiftKey ? 1 : .83);
  });
  // Toggle between custom WAV hits and the built-in synthesized kit (only shown when samples exist).
  if (sampleButton) {
    sampleButton.hidden = true;
    sampleButton.addEventListener("click", () => {
      sampleMode = !sampleMode; sampleButton.setAttribute("aria-pressed", String(sampleMode));
      sampleButton.textContent = sampleMode ? "♪ 自定义音频" : "♪ 合成鼓声";
      setStatus(sampleMode ? "已切换到自定义音频" : "已切换到合成鼓声");
    });
  }
  window.addEventListener("keyup", e => { const i = drums.findIndex(d => d.key === e.key.toUpperCase()); if (i >= 0) { held.delete(i); if (!mouseHeld.has(i)) pads[i].classList.remove("hit"); } });
  window.addEventListener("blur", () => { held.clear(); mouseHeld.clear(); pads.forEach(p => p.classList.remove("hit")); });
  document.addEventListener("visibilitychange", () => { if (document.hidden) stopAuto(true); });
  muteButton.addEventListener("click", () => {
    muted = !muted; muteButton.setAttribute("aria-pressed", String(muted)); muteButton.textContent = muted ? "× 已静音" : "♪ 声音开启";
    if (!muted && !ensureAudio()) return;
    if (master) master.gain.setTargetAtTime(muted ? 0 : .74, ctx.currentTime, .012); setStatus(muted ? "鼓组静音中 · 按此按钮恢复" : "鼓组已就绪 · 声音已开启");
  });
  autoButton.addEventListener("click", () => auto ? stopAuto(false) : startAuto());
  grooveButtons.forEach(btn => btn.addEventListener("click", () => {
    groove = Number(btn.dataset.groove); grooveButtons.forEach(b => { b.classList.toggle("active", b === btn); b.setAttribute("aria-pressed", String(b === btn)); });
    if (auto) startAuto(); else hint.textContent = `已选鼓谱「${grooveNames[groove]}」，点「自动打一段」听听看。`;
  }));
  grooveButtons[0].setAttribute("aria-pressed", "true"); grooveButtons[0].classList.add("active");
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) document.querySelector(".hero-kitten").style.animation = "none";
  const copyButton = document.getElementById("copy-command"), command = document.getElementById("buddy-command");
  copyButton.addEventListener("click", async () => {
    const text = command.textContent;
    try { await navigator.clipboard.writeText(text); copyButton.textContent = "已复制 ✓"; }
    catch (e) {
      const range = document.createRange(); range.selectNodeContents(command); const selection = window.getSelection(); selection.removeAllRanges(); selection.addRange(range);
      let ok = false; try { ok = document.execCommand("copy"); } catch (_) { /* select and let the user copy manually */ }
      copyButton.textContent = ok ? "已复制 ✓" : "已选中，请按 Ctrl+C";
    }
    setTimeout(() => { copyButton.innerHTML = '复制指令 <span aria-hidden="true">⧉</span>'; }, 2200);
  });
  // Only construct audio after a user gesture. A timeout covers browsers that block audio APIs.
  const unlock = () => { if (ensureAudio()) live(); };
  window.addEventListener("pointerdown", unlock, { once: true });
  window.addEventListener("keydown", unlock, { once: true });
  if (navigator.activation && navigator.userActivation.isActive) live();
  else fallback = setTimeout(live, 350);})();
