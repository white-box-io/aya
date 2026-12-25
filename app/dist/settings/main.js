import { byId, invoke, listen, save, store } from "./shared.js";
import { addPickers } from "./picker.js";
import * as ai from "./ai.js";
import * as voice from "./voice.js";
import * as control from "./control.js";
import * as memory from "./memory.js";
import * as connect from "./connect.js";
import * as general from "./general.js";

const pages = { ai, voice, control, memory, connect, general };
const appWindow = window.__TAURI__.window.getCurrentWindow();

function open(name) {
  for (const button of document.querySelectorAll(".sidebar button")) {
    if (button.dataset.page === name) button.setAttribute("aria-current", "page");
    else button.removeAttribute("aria-current");
  }
  for (const section of document.querySelectorAll(".page")) section.hidden = section.id !== `page-${name}`;
  pages[name].show();
}

// Every switch and list marked with data-setting saves itself.
function showSimpleSettings() {
  for (const field of document.querySelectorAll("[data-setting]")) {
    const value = store.settings[field.dataset.setting];
    if (field.type === "checkbox") field.checked = value;
    else showNumber(field, value);
  }
}

function showNumber(select, value) {
  const isListed = [...select.options].some((option) => option.value === String(value));
  if (!isListed) select.add(new Option(String(value), String(value)));
  select.value = String(value);
}

for (const field of document.querySelectorAll("[data-setting]")) {
  field.addEventListener("change", async () => {
    const value = field.type === "checkbox" ? field.checked : Number(field.value);
    await save({ [field.dataset.setting]: value });
    showSimpleSettings();
  });
}

document.querySelector(".sidebar").addEventListener("click", (event) => {
  const button = event.target.closest("[data-page]");
  if (button) open(button.dataset.page);
});

byId("minimizeButton").addEventListener("click", () => appWindow.minimize());
byId("closeButton").addEventListener("click", () => appWindow.close());
document.addEventListener("contextmenu", (event) => event.preventDefault());

listen("settings-changed", ({ payload }) => {
  store.settings = payload;
});

store.settings = await invoke("aya_settings");
showSimpleSettings();
addPickers();
for (const page of Object.values(pages)) page.setUp?.();
open("ai");
await document.fonts.ready;
appWindow.show();
appWindow.setFocus();
