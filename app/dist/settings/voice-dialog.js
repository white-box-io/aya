// "Add voice": the key is saved first, so the voice program can read it and list the voices. Closing
// without adding deletes it again.
import { byId, fillSelect, invoke, newId, save, sendVoice, store } from "./shared.js";

const FAVOURITES = { elevenlabs: "Jessica", google: "Aoede", azure: "Ava" };
const KEY_PAUSE_MS = 600;

const dialog = byId("voiceDialog");
const form = byId("voiceForm");
const keyInput = byId("voiceKey");
const problem = byId("voiceProblem");
const testButton = byId("testVoice");
const saveButton = byId("saveVoice");
let draftId = "";
let keyTimer = null;

const field = (name) => form.elements.namedItem(name);
const service = () => field("service").value;

export const isDraft = (id) => Boolean(draftId) && id === draftId;

export function setUpVoiceDialog({ play, onAdded }) {
  byId("addVoiceButton").addEventListener("click", open);
  byId("getKeyLink").addEventListener("click", () => invoke("open_page", { name: service() }));
  testButton.addEventListener("click", () => {
    showProblem("");
    play(draft());
  });
  for (const radio of field("service")) radio.addEventListener("change", changeService);
  for (const input of [keyInput, field("region")]) {
    input.addEventListener("input", () => {
      lockButtons(true);
      clearTimeout(keyTimer);
      keyTimer = setTimeout(checkKey, KEY_PAUSE_MS);
    });
  }
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    if (!(await save({ voices: [...store.settings.voices, draft()] }))) return;
    draftId = "";
    dialog.close();
    onAdded();
  });
  dialog.addEventListener("close", dropDraft);
}

function draft() {
  const voice = field("voice");
  return {
    id: draftId,
    service: service(),
    name: field("name").value.trim(),
    voice: voice.value,
    voiceName: voice.selectedOptions[0]?.text ?? "",
    region: service() === "azure" ? field("region").value.trim().toLowerCase() : "",
  };
}

function open() {
  form.reset();
  draftId = newId();
  changeService();
  dialog.showModal();
  keyInput.focus();
}

function changeService() {
  byId("regionField").hidden = service() !== "azure";
  byId("googleNotice").hidden = service() !== "google";
  keyInput.value = "";
  lockButtons(true);
  showProblem("");
}

function lockButtons(locked) {
  testButton.disabled = locked;
  saveButton.disabled = locked;
  field("voice").disabled = locked;
  if (locked) field("voice").replaceChildren();
}

function showProblem(text) {
  problem.textContent = text;
  problem.hidden = !text;
}

async function checkKey() {
  const key = keyInput.value.trim();
  if (!draftId || !key || (service() === "azure" && !field("region").value.trim())) return;
  showProblem("");
  try {
    await invoke("save_key", { name: `Aya/voice/${draftId}`, key });
    sendVoice({ cmd: "voices", voices: [draft()] });
  } catch (error) {
    showProblem(String(error));
  }
}

export function onDraftVoices(event) {
  if (event.ev === "voiceFailed") showProblem(event.text);
  if (event.ev !== "voices") return;
  if (event.error || !event.voices.length) {
    showProblem(event.error ?? "This account has no voices.");
    return;
  }
  const favourite = event.voices.find((voice) => voice.name.startsWith(FAVOURITES[service()])) ?? event.voices[0];
  fillSelect(field("voice"), event.voices, favourite.id);
  lockButtonsOpen();
}

function lockButtonsOpen() {
  testButton.disabled = false;
  saveButton.disabled = false;
  field("voice").disabled = false;
}

function dropDraft() {
  clearTimeout(keyTimer);
  if (draftId) invoke("delete_key", { name: `Aya/voice/${draftId}` });
  draftId = "";
  form.reset();
}
