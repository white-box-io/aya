// The voices on this PC: the one from Windows, always there, and Kokoro, which the user can install.
import { byId, fillSelect, listen, save, sendVoice, store, toast } from "./shared.js";

const KOKORO_VOICES = 11;
const NAMES = { kokoro: "Kokoro", windows: "Windows" };

const kokoroSelect = byId("kokoroSelect");
const windowsSelect = byId("windowsSelect");
const installButton = byId("installKokoro");
let kokoroState = "missing"; // missing, installing or ready

export function setUpOfflineVoices(sample) {
  const numbers = Array.from({ length: KOKORO_VOICES }, (_, index) => ({ id: String(index), name: `Voice ${index}` }));
  fillSelect(kokoroSelect, numbers, String(store.settings.voiceId));
  kokoroSelect.addEventListener("change", () => save({ voiceId: Number(kokoroSelect.value) }));
  windowsSelect.addEventListener("change", () => save({ windowsVoice: windowsSelect.value }));
  byId("kokoroPlay").addEventListener("click", () => play("kokoro", sample));
  byId("windowsPlay").addEventListener("click", () => play("windows", sample));
  installButton.addEventListener("click", () => sendVoice({ cmd: kokoroState === "installing" ? "kokoroCancel" : "kokoroInstall" }));
  byId("removeKokoro").addEventListener("click", () => sendVoice({ cmd: "kokoroRemove" }));
  listen("voice-event", ({ payload }) => onEvent(JSON.parse(payload)));
}

export function showOfflineVoices() {
  sendVoice({ cmd: "offlineVoices" });
}

function play(offline, text) {
  const { voiceId, windowsVoice } = store.settings;
  sendVoice({ cmd: "speak", text, voices: [], kokoroVoice: voiceId, windowsVoice, offline });
}

function onEvent(event) {
  if (event.ev === "kokoro") {
    showKokoro(event);
  } else if (event.ev === "offlineVoices") {
    showKokoro({ state: event.kokoro });
    fillSelect(windowsSelect, event.windows, store.settings.windowsVoice || event.windowsDefault);
  } else if (event.ev === "voiceFailed" && NAMES[event.id]) {
    toast(`${NAMES[event.id]}: ${event.text}`);
  }
}

function showKokoro({ state, percent = 0, error }) {
  kokoroState = state;
  const isReady = state === "ready";
  for (const id of ["kokoroSelect", "kokoroPlay", "kokoroUsage", "removeKokoro"]) byId(id).hidden = !isReady;
  byId("kokoroNote").hidden = isReady;
  installButton.hidden = isReady;
  installButton.textContent = state === "installing" ? "Cancel" : "Install";
  byId("kokoroNote").textContent = state === "installing" ? `Downloading, ${percent}%` : "More natural, works offline, 148 MB";
  if (error) toast(`Kokoro: ${error}`);
}
