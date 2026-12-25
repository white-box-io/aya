import { byId, clone, fillSelect, invoke, newId, save, store, toast } from "./shared.js";
import { splitName } from "./picker.js";

export const LOGOS = { claude: "claude", codex: "openai", opencode: "opencode", antigravity: "antigravity" };
const WITH_THINKING = ["claude", "codex"];

const list = byId("brainList");
const modelSelect = byId("modelSelect");
const dialog = byId("apiDialog");
const form = byId("apiForm");
const problem = byId("apiProblem");
const saveButton = byId("saveApi");
const modelsByBrain = new Map();
let brains = [];
let draftId = "";

export function setUp() {
  list.addEventListener("change", (event) => chooseBrain(event.target.value));
  modelSelect.addEventListener("change", () => changeModel(modelSelect.value));
  byId("effortSegments").addEventListener("change", (event) => changeChoice({ effort: event.target.value }));
  byId("addApiButton").addEventListener("click", openDialog);
  byId("testApi").addEventListener("click", testApi);
  form.addEventListener("input", (event) => {
    if (["url", "key"].includes(event.target.name)) saveButton.disabled = true;
  });
  form.addEventListener("submit", addApi);
  dialog.addEventListener("close", dropDraft);
}

export async function show() {
  brains = await invoke("brain_list");
  list.replaceChildren(...brains.map(brainRow));
  showChosen();
}

function brainRow(brain) {
  const row = clone("brainTemplate");
  const isApi = brain.id.startsWith("api:");
  const radio = row.querySelector("input");
  radio.value = brain.id;
  radio.checked = brain.id === store.settings.brain;
  radio.disabled = !brain.ready;
  row.classList.toggle("missing", !brain.ready);
  const logo = row.querySelector("img");
  logo.hidden = isApi;
  if (!isApi) logo.src = `logos/${LOGOS[brain.id]}.svg`;
  row.querySelector("svg.logo").toggleAttribute("hidden", !isApi);
  row.querySelector("b").textContent = brain.name;
  row.querySelector(".model").textContent = modelName(brain);
  row.querySelector(".state").textContent = brain.ready ? "ready" : "not installed";
  const remove = row.querySelector(".remove");
  remove.hidden = !isApi;
  remove.addEventListener("click", (event) => {
    event.preventDefault();
    removeApi(brain.id.slice("api:".length));
  });
  return row;
}

function modelName(brain) {
  const known = modelsByBrain.get(brain.id)?.find((model) => model.id === brain.model);
  if (known && brain.model) return splitName(known.name).name.replace(/ \(.*/, "");
  if (brain.model.includes("/")) return splitName(brain.model).name;
  return brain.model ? brain.model[0].toUpperCase() + brain.model.slice(1) : "Its own default";
}

async function showChosen() {
  const brain = brains.find((candidate) => candidate.id === store.settings.brain);
  if (!brain) return;
  byId("brainName").textContent = brain.name;
  byId("effortRow").hidden = !WITH_THINKING.includes(brain.id);
  for (const radio of document.getElementsByName("effort")) radio.checked = radio.value === brain.effort;
  fillSelect(modelSelect, modelsByBrain.get(brain.id) ?? [], brain.model, modelName(brain));
  if (modelsByBrain.has(brain.id)) return;
  modelsByBrain.set(brain.id, await loadModels(brain.id));
  if (store.settings.brain === brain.id) fillSelect(modelSelect, modelsByBrain.get(brain.id), brain.model, brain.model);
}

async function loadModels(brainId) {
  const api = store.settings.apis.find((candidate) => `api:${candidate.id}` === brainId);
  if (!api) return invoke("brain_models", { brain: brainId });
  try {
    return asChoices(await invoke("api_models", { url: api.url, id: api.id }));
  } catch (error) {
    toast(`${api.name}: ${error}`);
    return [];
  }
}

const asChoices = (models) => models.map((model) => ({ id: model, name: model }));

async function chooseBrain(brain) {
  await save({ brain });
  await show();
}

async function changeModel(model) {
  const { brain, apis } = store.settings;
  if (brain.startsWith("api:")) {
    await save({ apis: apis.map((api) => (`api:${api.id}` === brain ? { ...api, model } : api)) });
    await show();
  } else {
    await changeChoice({ model });
  }
}

async function changeChoice(change) {
  const { brain, brains: choices } = store.settings;
  const { model, effort } = brains.find((candidate) => candidate.id === brain);
  await save({ brains: { ...choices, [brain]: { model, effort, ...change } } });
  await show();
}

// ---------- adding an API ----------

const field = (name) => form.elements.namedItem(name);

function openDialog() {
  form.reset();
  draftId = newId();
  problem.hidden = true;
  saveButton.disabled = true;
  field("model").disabled = true;
  field("model").replaceChildren();
  dialog.showModal();
}

function showProblem(text) {
  problem.textContent = text;
  problem.hidden = !text;
}

async function testApi() {
  const id = draftId;
  const button = byId("testApi");
  showProblem("");
  button.disabled = true;
  try {
    const key = field("key").value.trim();
    if (key) await invoke("save_key", { name: `Aya/api/${id}`, key });
    const models = asChoices(await invoke("api_models", { url: field("url").value.trim(), id }));
    if (id !== draftId) return;
    if (!models.length) throw "This service lists no models.";
    fillSelect(field("model"), models, field("model").value || models[0].id);
    field("model").disabled = false;
    saveButton.disabled = false;
  } catch (error) {
    if (id === draftId) showProblem(String(error));
  } finally {
    button.disabled = false;
  }
}

async function addApi(event) {
  event.preventDefault();
  const url = field("url").value.trim();
  const api = { id: draftId, name: field("name").value.trim() || new URL(url).hostname, url, model: field("model").value };
  if (!(await save({ apis: [...store.settings.apis, api], brain: `api:${api.id}` }))) return;
  draftId = "";
  dialog.close();
  await show();
}

// Closing without adding leaves no key behind.
function dropDraft() {
  if (draftId) invoke("delete_key", { name: `Aya/api/${draftId}` });
  draftId = "";
  form.reset();
}

async function removeApi(id) {
  const { apis, brain } = store.settings;
  const patch = { apis: apis.filter((api) => api.id !== id) };
  if (brain === `api:${id}`) patch.brain = "claude";
  if (!(await save(patch))) return;
  await invoke("delete_key", { name: `Aya/api/${id}` });
  await show();
}
