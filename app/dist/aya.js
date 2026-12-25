const { listen } = window.__TAURI__.event;
const { invoke } = window.__TAURI__.core;

const byId = (id) => document.getElementById(id);
const stage = byId("stage");
const orb = byId("orb");
const statusRow = byId("statusRow");
const statusText = byId("statusText");
const stopButton = byId("stopButton");
const askForm = byId("askForm");
const askInput = byId("askInput");
const micButton = byId("micButton");
const brainLogo = byId("brainLogo");
const pill = byId("pill");
const card = byId("card");
const cardText = byId("cardText");
const approvalActions = byId("approvalActions");
const allowButton = byId("allowButton");
const denyButton = byId("denyButton");

const HIDE_ANIMATION_MS = 240;
const NOTICE_MS = 2500;
const NOTE_MS = 3500;
const SWITCH_NOTE_MS = 2200;
const BRAIN_LOGOS = { claude: "claude", codex: "openai", opencode: "opencode", antigravity: "antigravity" };
const LIVE_TEXT_CHARACTERS = 46;
const BACKDROP_CHECK_MS = 1500;
const CONTENT_SWAP_PIXELS = 24;
const calmMotion = matchMedia("(prefers-reduced-motion: reduce)");

// Everything Aya shows comes from this state; render() turns it into the window.
const state = {
  session: false, // a live talking session: stays up until Right Ctrl is tapped twice again
  listening: false, // the microphone is open
  heldWords: [], // sentences said during one Right Ctrl hold, sent together on release
  collecting: false, // a hold is in progress or its last words are still being decoded
  released: false, // the hold ended and its last words are on their way
  typing: false, // the ask box is open
  liveWords: "", // what the user is saying right now
  pending: 0, // requests sent to the AI that have no answer yet
  hostBusy: false, // a pc-control script is running
  guiding: false, // she is showing the user what to click, so the mouse is theirs
  step: "", // the latest thing being done
  approval: "", // a question waiting for Allow or Deny
  note: "", // something just remembered or forgotten, shown for a moment
  noteLogo: "", // the AI that just took over, next to its note
  card: null, // { kind: "request" | "answer" | "error" | "notice", text }
};

let settings = { idleAfterSeconds: 8, speakReplies: false, voices: [], voiceId: 3, stayFree: true, sounds: true, stopOnMouseMove: true, showLogo: true };
let hideTimer = null;
let noticeTimer = null;
let idleTimer = null;
let noteTimer = null;
let openMicrophones = 0;
let fitFrame = 0;
let shownGlass = null;
let watchingMouse = false;

// ---------- drawing ----------

function isWorking() {
  return state.pending > 0 || state.hostBusy;
}

function currentMode() {
  if (state.approval) return "approval";
  if (state.note) return "answer";
  if (isWorking()) return "working";
  if (state.listening) return "listening";
  if (state.typing) return "typing";
  if (state.card?.kind === "error") return "error";
  if (state.card) return "answer";
  return "idle";
}

function shouldBeVisible() {
  return state.session || state.typing || isWorking() || Boolean(state.approval) || Boolean(state.card) || Boolean(state.note);
}

function statusLine() {
  if (state.approval) return "";
  if (state.note) return state.note;
  if (state.liveWords) return lastWords(state.liveWords);
  if (isWorking()) return state.step || "Working";
  if (state.listening) return "Listening";
  if (state.session && !state.card) return "Tap Right Ctrl to talk";
  return "";
}

function render() {
  const mode = currentMode();
  if (stage.classList.contains("shown") && stage.dataset.mode !== mode) wobble();
  stage.dataset.mode = mode;
  if (mode !== "listening") orb.style.setProperty("--level", 0);
  updateMouseWatch();

  const line = state.typing ? "" : statusLine();
  statusRow.hidden = !line;
  setStatus(line, { animate: !state.liveWords });
  brainLogo.hidden = !(state.note && state.noteLogo);
  if (state.noteLogo) brainLogo.src = `logos/${state.noteLogo}.svg`;
  statusRow.classList.toggle("note", Boolean(state.note) && !state.approval);
  statusText.classList.toggle("quiet", !state.liveWords && !isWorking());
  stopButton.hidden = !(isWorking() || state.listening);

  askForm.hidden = !state.typing;

  if (state.approval) {
    card.hidden = false;
    card.dataset.kind = "approval";
    cardText.textContent = state.approval;
    approvalActions.hidden = false;
  } else if (state.card) {
    card.hidden = false;
    card.dataset.kind = state.card.kind;
    cardText.textContent = state.card.text;
    approvalActions.hidden = true;
  } else {
    card.hidden = true;
  }

  if (shouldBeVisible()) show();
  else hideNow();
  fitSoon();
}

function setStatus(text, { animate = true } = {}) {
  if (statusText.textContent === text) return;
  statusText.textContent = text;
  if (animate) {
    statusText.classList.remove("swap");
    void statusText.offsetWidth;
    statusText.classList.add("swap");
  }
}

function fitSoon() {
  cancelAnimationFrame(fitFrame);
  fitFrame = requestAnimationFrame(() => {
    const glass = glassShape();
    if (glass && shownGlass && Math.abs(glass.width - shownGlass.width) > CONTENT_SWAP_PIXELS) swapContent();
    shownGlass = glass;
    invoke("fit_aya", {
      width: Math.ceil(stage.offsetWidth),
      height: Math.ceil(stage.offsetHeight) + 8,
      glass,
    });
  });
}

// The glass stretches like jelly under the text, so new text comes in a beat later.
function swapContent() {
  if (calmMotion.matches) return;
  pill.animate(
    [
      { opacity: 0, filter: "blur(4px)", scale: 0.94 },
      { opacity: 0, filter: "blur(4px)", scale: 0.94, offset: 0.2 },
      { opacity: 1, filter: "blur(0)", scale: 1 },
    ],
    { duration: 300, easing: "ease-out" },
  );
}

// A soft squash and stretch when her mood changes.
function wobble() {
  if (calmMotion.matches) return;
  orb.animate(
    { scale: ["1 1", "1.16 0.86", "0.92 1.09", "1.05 0.96", "0.99 1.01", "1 1"] },
    { duration: 620, easing: "ease-in-out" },
  );
}

// Where Windows should draw the frosted glass: exactly under the pill, or nowhere while hidden.
function glassShape() {
  if (!stage.classList.contains("shown") || !pill.offsetHeight) return null;
  return {
    y: stage.offsetTop + pill.offsetTop,
    width: pill.offsetWidth,
    height: pill.offsetHeight,
    radius: parseFloat(getComputedStyle(pill).borderTopLeftRadius),
    dark: document.documentElement.dataset.glass === "dark",
    still: calmMotion.matches,
  };
}

// Like iOS, the glass turns dark over dark windows and light over light ones.
async function matchBackdrop() {
  if (!stage.classList.contains("shown")) return;
  const theme = (await invoke("backdrop_is_dark")) ? "dark" : "light";
  if (document.documentElement.dataset.glass === theme) return;
  document.documentElement.dataset.glass = theme;
  fitSoon();
}

function show() {
  clearTimeout(hideTimer);
  if (stage.classList.contains("shown")) return;
  stage.classList.add("shown");
  // Pick light or dark first, so the glass never appears in the wrong one.
  matchBackdrop().finally(() => {
    if (!stage.classList.contains("shown")) return;
    invoke("show_aya");
    startAmbient();
    fitSoon();
  });
}

function hideNow() {
  if (!stage.classList.contains("shown")) return;
  invoke("set_typing", { typing: false });
  stage.classList.remove("shown");
  clearTimeout(hideTimer);
  hideTimer = setTimeout(() => {
    if (shouldBeVisible()) return;
    stopAmbient();
    invoke("hide_aya");
  }, HIDE_ANIMATION_MS);
}

function updateMouseWatch() {
  const on = isWorking() && !state.approval && !state.guiding && settings.stopOnMouseMove !== false;
  if (on === watchingMouse) return;
  watchingMouse = on;
  invoke("watch_mouse", { on });
}

function showCard(kind, text) {
  clearTimeout(noticeTimer);
  state.card = { kind, text };
  if (kind === "notice") {
    noticeTimer = setTimeout(() => {
      if (state.card?.kind === "notice") {
        state.card = null;
        render();
      }
    }, NOTICE_MS);
  }
}

function showNote(text, { logo = "", ms = NOTE_MS } = {}) {
  clearTimeout(noteTimer);
  state.note = text;
  state.noteLogo = logo;
  noteTimer = setTimeout(() => {
    state.note = "";
    state.noteLogo = "";
    render();
  }, ms);
}

function sentence(text) {
  const trimmed = (text || "").trim();
  return trimmed ? trimmed[0].toUpperCase() + trimmed.slice(1) : "";
}

function lastWords(text) {
  return text.length > LIVE_TEXT_CHARACTERS ? "…" + text.slice(-LIVE_TEXT_CHARACTERS) : text;
}

// ---------- sounds and voice ----------

function sendVoice(command) {
  invoke("voice_send", { line: JSON.stringify(command) });
}

function chime(name) {
  sendVoice({ cmd: "chime", name });
}

function startSession() {
  state.session = true;
  state.typing = false;
  state.liveWords = "";
  invoke("set_typing", { typing: false });
  invoke("brain_warm");
  sendVoice({ cmd: "hush" });
  startListening();
}

// Hands-free: every pause sends what was said, and listening goes on until nobody has spoken for a
// while. Then the microphone closes, so later talk in the room does not reach Aya.
function startListening() {
  if (!state.listening) sendVoice({ cmd: "listen", continuous: true });
  state.listening = true;
  waitForSilence();
  render();
}

function waitForSilence() {
  clearTimeout(idleTimer);
  idleTimer = setTimeout(goIdle, settings.idleAfterSeconds * 1000);
}

// "stop" still sends the words said since the last pause.
function goIdle() {
  clearTimeout(idleTimer);
  if (state.collecting || !state.listening) return;
  sendVoice({ cmd: "stop" });
  chime("rest");
}

// Push-to-talk: everything said while Right Ctrl is held is sent as one request on release.
function startHold() {
  if (!state.session) startSession();
  state.heldWords = [];
  state.collecting = true;
  state.released = false;
  startListening();
}

function endHold() {
  if (!state.collecting) return;
  state.released = true;
  sendVoice({ cmd: "stop" });
}

function sendHeldWords() {
  state.collecting = false;
  state.released = false;
  const text = state.heldWords.join(" ").trim();
  state.heldWords = [];
  if (!text) return;
  chime("send");
  ask(sentence(text));
}

function endSession() {
  clearTimeout(idleTimer);
  state.session = false;
  state.listening = false;
  state.collecting = false;
  state.released = false;
  state.liveWords = "";
  sendVoice({ cmd: "cancel" });
  chime("stop");
  if (!isWorking()) {
    invoke("brain_end");
    state.card = null;
  }
  render();
}

function onVoice(event) {
  switch (event.ev) {
    case "listening":
      openMicrophones += 1;
      state.listening = state.session;
      render();
      break;
    case "ready":
      // The model was still loading; what was said meanwhile is kept, so count silence from here.
      if (state.listening && !state.collecting) waitForSilence();
      break;
    case "level":
      if (state.listening) orb.style.setProperty("--level", event.value);
      break;
    case "partial":
      if (!state.listening) break;
      if (event.text) waitForSilence();
      state.liveWords = sentence(event.text);
      render();
      break;
    case "final":
      if (!state.session || !event.text) break;
      if (state.collecting) {
        state.heldWords.push(event.text);
        state.liveWords = state.heldWords.join(" ");
        render();
      } else {
        state.liveWords = "";
        chime("send");
        ask(sentence(event.text));
      }
      break;
    case "stopped":
      // A quick tap can open a new microphone before the old one reports that it closed.
      openMicrophones = Math.max(0, openMicrophones - 1);
      if (openMicrophones > 0) break;
      state.listening = false;
      state.liveWords = "";
      if (state.released) sendHeldWords();
      render();
      break;
    case "usage":
      if (event.limit) reportedLimits.set(event.id, event.limit);
      break;
    case "error":
      if (state.session || state.typing) {
        state.listening = false;
        showCard("error", event.text);
        render();
      }
      break;
  }
}

// ---------- the AI ----------

function ask(text) {
  state.pending += 1;
  state.guiding = false;
  state.step = "";
  showCard("request", "“" + text + "”");
  invoke("brain_ask", { prompt: text });
  render();
}

function toolLabel(name) {
  const shortName = String(name || "").split("__").pop();
  if (shortName === "api") return "Reading the controls";
  if (shortName === "run") return "Working";
  if (shortName === "ToolSearch") return "Getting ready";
  if (["remember", "recall", "forget"].includes(shortName)) return "Thinking back";
  if (/browser/i.test(name)) return "Using the browser";
  return "Using " + shortName.replaceAll("_", " ");
}

function onBrain(event) {
  switch (event.kind) {
    case "tool":
      if (!state.hostBusy) state.step = toolLabel(event.name);
      render();
      break;
    case "result":
      state.pending = Math.max(0, state.pending - 1);
      state.step = "";
      showCard(event.error ? "error" : "answer", event.text || "Done.");
      chime(event.error ? "error" : "done");
      if (settings.speakReplies && !event.error && event.text) {
        sendVoice(speakCommand(event.text, settings));
      }
      if (!state.session && state.pending === 0) invoke("brain_end");
      render();
      break;
    case "switched":
      if (settings.showLogo) showNote(`${event.name} takes over`, { logo: BRAIN_LOGOS[event.brain], ms: SWITCH_NOTE_MS });
      render();
      break;
  }
}

// ---------- the pc-control host ----------

function onHost(message) {
  switch (message.type) {
    case "start":
      state.hostBusy = true;
      state.step = "Working";
      break;
    case "step":
      state.step = message.text;
      break;
    case "guiding":
      state.guiding = true;
      break;
    case "remembered":
      showNote("I'll remember: " + message.text);
      chime("done");
      break;
    case "forgotten":
      showNote("Forgotten: " + message.text);
      chime("rest");
      break;
    case "approval":
      state.approval = message.text;
      chime("approval");
      break;
    case "done":
      state.hostBusy = false;
      state.approval = "";
      if (state.pending === 0) {
        if (!message.ok) showCard("error", message.text);
        else if (!state.card) showCard("notice", "Done");
      }
      break;
  }
  render();
}

function answerApproval(approved) {
  invoke("reply_to_host", { line: approved ? "approve" : "deny" });
  state.approval = "";
  state.step = approved ? "Approved" : "Skipped";
  render();
}

// ---------- stopping ----------

function stopWork(reason) {
  invoke("log_line", { text: "stopWork " + reason });
  invoke("stop_all");
  state.pending = 0;
  state.hostBusy = false;
  state.approval = "";
  state.step = "";
  chime("stop");
  showCard("notice", reason);
  // Stopping ends the Claude process; start the next one now so the next request is instant.
  if (state.session) setTimeout(() => invoke("brain_warm"), 300);
  render();
}

function closeEverything() {
  state.typing = false;
  state.card = null;
  render();
}

// Esc twice and the stop button: stop the work first; with nothing running, end the session.
function onStop() {
  if (isWorking() || state.approval) stopWork("Stopped");
  else if (state.session) endSession();
  else closeEverything();
}

// ---------- typing ----------

function openAsk() {
  state.typing = true;
  render();
  askInput.value = "";
  invoke("set_typing", { typing: true }).then(() => setTimeout(() => askInput.focus(), 40));
}

askForm.addEventListener("submit", (event) => {
  event.preventDefault();
  const text = askInput.value.trim();
  state.typing = false;
  invoke("set_typing", { typing: false });
  if (text) ask(text);
  else render();
});

askInput.addEventListener("keydown", (event) => {
  if (event.key === "Escape") {
    state.typing = false;
    render();
  }
});

askInput.addEventListener("blur", () => {
  if (state.typing && !askInput.value.trim()) {
    state.typing = false;
    render();
  }
});

// Without the keyboard: one click listens, the next click sends and rests.
function toggleTalk() {
  if (!state.session) startSession();
  else if (state.listening) goIdle();
  else startListening();
}

micButton.addEventListener("click", toggleTalk);

// ---------- pointer ----------

orb.addEventListener("click", toggleTalk);
document.addEventListener("contextmenu", (event) => {
  event.preventDefault();
  invoke("open_settings");
});

stopButton.addEventListener("click", onStop);
allowButton.addEventListener("click", () => answerApproval(true));
denyButton.addEventListener("click", () => answerApproval(false));

card.addEventListener("click", () => {
  if (state.approval || state.card?.kind === "request") return;
  state.card = null;
  render();
});

pill.addEventListener("pointerdown", (event) => {
  const box = pill.getBoundingClientRect();
  pill.style.setProperty("--press-x", event.clientX - box.left + "px");
  pill.style.setProperty("--press-y", event.clientY - box.top + "px");
});

new ResizeObserver(fitSoon).observe(stage);
setInterval(matchBackdrop, BACKDROP_CHECK_MS);
invoke("glass_ready").then((ready) => pill.classList.toggle("solid", !ready));

// ---------- events from the app ----------

listen("voice-event", ({ payload }) => onVoice(JSON.parse(payload)));
listen("brain-event", ({ payload }) => onBrain(payload));
listen("host-message", ({ payload }) => onHost(JSON.parse(payload)));

listen("hotkey", ({ payload }) => {
  if (payload === "talk") {
    if (state.session) endSession();
    else startSession();
  } else if (payload === "tap") {
    if (state.session) startListening();
  } else if (payload === "hold") {
    startHold();
  } else if (payload === "release") {
    endHold();
  } else if (payload === "stop") {
    if (shouldBeVisible()) onStop();
  } else if (payload === "mouse") {
    if (isWorking() && !state.guiding) stopWork("You took over");
  }
});

listen("tray", ({ payload }) => {
  if (payload === "type") openAsk();
  else if (payload === "talk") toggleTalk();
  else if (payload === "stop") onStop();
});

// ---------- settings ----------

function useSettings(loaded) {
  settings = loaded;
  sendVoice({ cmd: "sounds", on: settings.sounds });
  sendVoice({ cmd: "restAfter", seconds: settings.freeModelMinutes * 60 });
}

listen("settings-changed", ({ payload }) => useSettings(payload));

invoke("aya_settings").then((loaded) => {
  useSettings(loaded);
  const accounts = settings.voices.map((account) => voiceForSpeaking(account, false));
  if (accounts.length) sendVoice({ cmd: "usage", voices: accounts });
});
