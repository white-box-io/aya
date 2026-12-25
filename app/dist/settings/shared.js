// What every settings page needs: the current settings, saving them, and small helpers.
export const { invoke } = window.__TAURI__.core;
export const { listen } = window.__TAURI__.event;

const TOAST_MS = 3500;
const toastBox = document.getElementById("toast");
let toastTimer = null;

export const store = { settings: null };

export const byId = (id) => document.getElementById(id);

export function toast(text) {
  toastBox.textContent = text;
  toastBox.classList.add("shown");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toastBox.classList.remove("shown"), TOAST_MS);
}

export async function save(patch) {
  try {
    store.settings = await invoke("save_settings", { patch });
    return true;
  } catch (error) {
    toast(String(error));
    return false;
  }
}

export function sendVoice(command) {
  return invoke("voice_send", { line: JSON.stringify(command) });
}

export function clone(templateId) {
  return byId(templateId).content.firstElementChild.cloneNode(true);
}

export function newId() {
  return crypto.randomUUID().slice(0, 8);
}

// Keeps the chosen value in the list even when the service no longer offers it.
export function fillSelect(select, choices, chosen, chosenName = chosen) {
  const known = choices.some((choice) => choice.id === chosen);
  const all = known || chosen === undefined || chosen === null ? choices : [{ id: chosen, name: chosenName || "Its own default" }, ...choices];
  select.replaceChildren(...all.map((choice) => new Option(choice.name, choice.id, false, choice.id === chosen)));
}

export async function copy(text, what) {
  await navigator.clipboard.writeText(text);
  toast(`${what} copied`);
}
