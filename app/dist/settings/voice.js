/* global freeLimit, reportedLimits, voiceForSpeaking */
import { byId, clone, fillSelect, listen, save, sendVoice, store, toast } from "./shared.js";
import { setUpOfflineVoices, showOfflineVoices } from "./offline-voices.js";
import { setUpVoiceDialog, onDraftVoices, isDraft } from "./voice-dialog.js";

const SERVICES = {
  elevenlabs: { name: "ElevenLabs", logo: "elevenlabs" },
  google: { name: "Google Cloud", logo: "googlecloud" },
  azure: { name: "Azure", logo: "azure" },
};
const SAMPLE = "Hi, I'm Aya. What shall we do first?";

const list = byId("voiceList");
const voicesByAccount = new Map();
const usedByAccount = new Map();

export function setUp() {
  setUpVoiceDialog({ play, onAdded: show });
  setUpOfflineVoices(SAMPLE);
  listen("voice-event", ({ payload }) => onVoiceEvent(JSON.parse(payload)));
}

export function show() {
  showOfflineVoices();
  list.replaceChildren(...store.settings.voices.map(voiceRow));
  const accounts = store.settings.voices.map((account) => voiceForSpeaking(account, false));
  if (accounts.length) sendVoice({ cmd: "usage", voices: accounts });
  for (const account of accounts) {
    if (!voicesByAccount.has(account.id)) sendVoice({ cmd: "voices", voices: [account] });
  }
}

const accountById = (id) => store.settings.voices.find((account) => account.id === id);
const rowOf = (id) => list.querySelector(`[data-id="${CSS.escape(id)}"]`);

function voiceRow(account) {
  const row = clone("voiceTemplate");
  const service = SERVICES[account.service];
  row.dataset.id = account.id;
  row.querySelector("img").src = `logos/${service.logo}.svg`;
  row.querySelector("b").textContent = service.name;
  row.querySelector("small").textContent = account.name;
  const select = row.querySelector("select");
  fillSelect(select, voicesByAccount.get(account.id) ?? [], account.voice, account.voiceName);
  select.addEventListener("change", () => changeVoice(account.id, select));
  row.querySelector(".play").addEventListener("click", () => play(accountById(account.id)));
  row.querySelector(".remove").addEventListener("click", () => removeVoice(account.id));
  setUpMoving(row);
  showUsage(row, account);
  return row;
}

function showUsage(row, account) {
  const used = usedByAccount.get(account.id) ?? 0;
  const limit = freeLimit(account);
  row.querySelector(".usage .mono").textContent = `${used.toLocaleString("en-US")} of ${limit.toLocaleString("en-US")}`;
  const meter = row.querySelector("meter");
  meter.max = limit;
  meter.value = used;
}

// Only this voice, so a problem with it is not hidden by the next one.
function play(account) {
  sendVoice({ cmd: "speak", text: SAMPLE, voices: [voiceForSpeaking(account, false)], offline: "none" });
}

function onVoiceEvent(event) {
  if (isDraft(event.id)) {
    onDraftVoices(event);
    return;
  }
  const account = accountById(event.id);
  if (!account) return;
  const row = rowOf(event.id);
  if (event.ev === "usage") {
    usedByAccount.set(event.id, event.used);
    if (event.limit) reportedLimits.set(event.id, event.limit);
    if (row) showUsage(row, account);
  } else if (event.ev === "voices" && event.voices) {
    voicesByAccount.set(event.id, event.voices);
    if (row) fillSelect(row.querySelector("select"), event.voices, account.voice, account.voiceName);
  } else if (event.ev === "voices" || event.ev === "voiceFailed") {
    toast(`${SERVICES[account.service].name}: ${event.error ?? event.text}`);
  }
}

function changeVoice(id, select) {
  const change = { voice: select.value, voiceName: select.selectedOptions[0].text };
  return save({ voices: store.settings.voices.map((account) => (account.id === id ? { ...account, ...change } : account)) });
}

async function removeVoice(id) {
  if (!(await save({ voices: store.settings.voices.filter((account) => account.id !== id) }))) return;
  await window.__TAURI__.core.invoke("delete_key", { name: `Aya/voice/${id}` });
  show();
}

// ---------- order ----------

function saveOrder() {
  const order = [...list.children].map((row) => row.dataset.id);
  if (order.join() === store.settings.voices.map((account) => account.id).join()) return;
  save({ voices: order.map(accountById) });
}

function setUpMoving(row) {
  const grip = row.querySelector(".grip");
  grip.addEventListener("pointerdown", (event) => {
    grip.setPointerCapture(event.pointerId);
    row.classList.add("dragged");
  });
  grip.addEventListener("pointermove", (event) => {
    if (!row.classList.contains("dragged")) return;
    const { top, bottom } = row.getBoundingClientRect();
    if (event.clientY < top && row.previousElementSibling) row.previousElementSibling.before(row);
    else if (event.clientY > bottom && row.nextElementSibling) row.nextElementSibling.after(row);
    // Moving the row in the page drops the capture.
    if (!grip.hasPointerCapture(event.pointerId)) grip.setPointerCapture(event.pointerId);
  });
  const drop = () => {
    row.classList.remove("dragged");
    saveOrder();
  };
  grip.addEventListener("pointerup", drop);
  grip.addEventListener("pointercancel", drop);
  grip.addEventListener("keydown", (event) => {
    if (event.key === "ArrowUp") row.previousElementSibling?.before(row);
    else if (event.key === "ArrowDown") row.nextElementSibling?.after(row);
    else return;
    event.preventDefault();
    grip.focus();
    saveOrder();
  });
}
