import { save, store } from "./shared.js";

const levels = document.getElementsByName("access");

export function setUp() {
  for (const level of levels) {
    level.addEventListener("change", async () => {
      await save({ access: level.value });
      show();
    });
  }
}

export function show() {
  for (const level of levels) level.checked = level.value === store.settings.access;
}
