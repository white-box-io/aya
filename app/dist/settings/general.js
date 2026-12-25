import { byId, invoke, save, store, toast } from "./shared.js";

const autostart = byId("autostartToggle");

export function setUp() {
  autostart.addEventListener("change", async () => {
    autostart.checked = await invoke("set_autostart", { on: autostart.checked });
  });
  byId("changeFolder").addEventListener("click", changeFolder);
  byId("sourceButton").addEventListener("click", () => invoke("open_page", { name: "source" }));
}

export async function show() {
  byId("workFolder").textContent = store.settings.workdir;
  const pc = await invoke("pc_info");
  autostart.checked = pc.startsWithWindows;
  byId("versionText").textContent = `Aya by white-box-io, version ${pc.version}`;
}

async function changeFolder() {
  try {
    const folder = await invoke("pick_folder", { start: store.settings.workdir });
    if (folder) await save({ workdir: folder });
  } catch (error) {
    toast(String(error));
  }
  show();
}
