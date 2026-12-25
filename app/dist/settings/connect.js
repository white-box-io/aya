import { byId, clone, copy, invoke, save, store, toast } from "./shared.js";

// The name each AI gives when it connects.
const KNOWN = {
  "claude-code": { name: "Claude", logo: "claude" },
  "codex-mcp-client": { name: "Codex", logo: "openai" },
  opencode: { name: "OpenCode", logo: "opencode" },
  "antigravity-client": { name: "Antigravity", logo: "antigravity" },
};

const list = byId("clientList");
let connection = { address: "", key: "", seen: {} };

export function setUp() {
  byId("copyAddress").addEventListener("click", () => copy(connection.address, "Address"));
  byId("copyKey").addEventListener("click", () => copy(connection.key, "Key"));
  byId("newKey").addEventListener("click", makeNewKey);
  byId("copyVsCode").addEventListener("click", () => copy(setup("servers"), "Setup for VS Code"));
  byId("copyOthers").addEventListener("click", () => copy(setup("mcpServers"), "Setup"));
}

export async function show() {
  connection = await invoke("connect_info");
  byId("mcpAddress").value = connection.address;
  byId("mcpKey").value = hidden(connection.key ?? "");
  const names = new Set([...Object.keys(KNOWN), ...Object.keys(connection.seen)]);
  list.replaceChildren(...[...names].map(clientRow));
}

const hidden = (key) => (key ? `${key.slice(0, 4)}${"•".repeat(20)}${key.slice(-4)}` : "no key");

function setup(rootName) {
  const server = { type: "http", url: connection.address, headers: { Authorization: `Bearer ${connection.key}` } };
  return JSON.stringify({ [rootName]: { aya: server } }, null, 2);
}

async function makeNewKey() {
  try {
    await invoke("new_connect_key");
    toast("New key made. AIs with the old one must get it again");
  } catch (error) {
    toast(String(error));
  }
  show();
}

// Same defaults as ConnectedClient.cs.
function allowed(client, ability) {
  return store.settings.clients[client]?.[ability] ?? (ability === "memory" || client.toLowerCase().startsWith("claude"));
}

function clientRow(client) {
  const row = clone("clientTemplate");
  const known = KNOWN[client];
  const logo = row.querySelector("img");
  logo.hidden = !known;
  if (known) logo.src = `logos/${known.logo}.svg`;
  row.querySelector("svg.logo").toggleAttribute("hidden", Boolean(known));
  const name = known?.name ?? client;
  row.querySelector("b").textContent = name;
  for (const ability of ["memory", "control"]) {
    const toggle = row.querySelector(`.${ability}`);
    toggle.checked = allowed(client, ability);
    toggle.setAttribute("aria-label", `${name}: ${ability}`);
    toggle.addEventListener("change", () => {
      const { clients } = store.settings;
      save({ clients: { ...clients, [client]: { ...clients[client], [ability]: toggle.checked } } });
    });
  }
  return row;
}
