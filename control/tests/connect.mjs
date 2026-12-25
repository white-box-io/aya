// Checks Aya's MCP address, the per-AI switches and the pasted-API loop, with a fake API and a temporary
// data folder. Needs the key "Aya/mcp" in Windows Credential Manager (Aya makes it on first start); pass it in AYA_TEST_KEY.
// Run: node control/tests/connect.mjs
import assert from "node:assert/strict";
import { spawn, execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { fileURLToPath } from "node:url";

const data = mkdtempSync(join(tmpdir(), "aya-connect-"));
const program = fileURLToPath(new URL("../bin/Release/net10.0-windows10.0.19041.0/pc-control.exe", import.meta.url));
const env = { ...process.env, AYA_DATA: data, AYA_BRAIN: join(data, "brain") };
const PORT = 10179;
const address = `http://127.0.0.1:${PORT}/mcp`;
const key = process.env.AYA_TEST_KEY;
const saveSettings = (settings) => writeFileSync(join(data, "settings.json"), JSON.stringify(settings));
const pause = (ms) => new Promise((done) => setTimeout(done, ms));

async function post(body, headers = {}) {
  const reply = await fetch(address, { method: "POST", headers: { "Content-Type": "application/json", ...headers }, body: JSON.stringify(body) });
  const text = await reply.text();
  return { status: reply.status, session: reply.headers.get("mcp-session-id"), body: text ? JSON.parse(text) : null };
}

async function connect(name) {
  const auth = { Authorization: `Bearer ${key}` };
  const hello = await post({ jsonrpc: "2.0", id: 1, method: "initialize", params: { protocolVersion: "2025-06-18", clientInfo: { name } } }, auth);
  assert.equal(hello.status, 200);
  const headers = { ...auth, "Mcp-Session-Id": hello.session };
  assert.equal((await post({ jsonrpc: "2.0", method: "notifications/initialized" }, headers)).status, 202);
  return async (tool, input = {}) => {
    const { body } = await post({ jsonrpc: "2.0", id: 2, method: "tools/call", params: { name: tool, arguments: input } }, headers);
    return { text: body.result.content[0].text, failed: body.result.isError };
  };
}

async function checkAddress() {
  const hello = { jsonrpc: "2.0", id: 1, method: "initialize", params: {} };
  assert.equal((await post(hello)).status, 401);
  assert.equal((await post(hello, { Authorization: "Bearer wrong" })).status, 401);
  assert.equal((await post(hello, { Authorization: `Bearer ${key}`, Origin: "https://evil.example" })).status, 403);
  assert.equal((await post({ jsonrpc: "2.0", id: 1, method: "tools/list" }, { Authorization: `Bearer ${key}`, "Mcp-Session-Id": "old" })).status, 404);
  assert.equal((await fetch(address, { headers: { Authorization: `Bearer ${key}` } })).status, 405);

  const editor = await connect("Visual Studio Code");
  const refused = await editor("run", { script: "return 1" });
  assert.ok(refused.failed && refused.text.includes("Connect"), refused.text);
  assert.equal((await editor("remember", { topic: "about", fact: "Likes mango" })).text, "Saved: Likes mango");

  saveSettings({ clients: { "Visual Studio Code": { control: true, memory: false } } });
  assert.deepEqual(await editor("run", { script: "return 1 + 1" }), { text: "2", failed: false });
  assert.ok((await editor("recall")).failed);

  saveSettings({ learn: false });
  assert.match((await editor("remember", { topic: "about", fact: "Likes tea" })).text, /Not saved/);
  assert.ok("Visual Studio Code" in JSON.parse(readFileSync(join(data, "clients.json"), "utf8")));
}

async function checkApi() {
  const asked = [];
  const answers = [
    { role: "assistant", content: null, tool_calls: [{ id: "a", type: "function", function: { name: "run", arguments: '{"script":"return 6 * 7"}' } }] },
    { role: "assistant", content: "It is 42." },
  ];
  const api = createServer((request, response) => {
    let text = "";
    request.on("data", (part) => (text += part)).on("end", () => {
      if (request.url === "/v1/models") return response.end(JSON.stringify({ data: [{ id: "small" }, { id: "big" }] }));
      asked.push(JSON.parse(text));
      if (!answers.length) return response.writeHead(429).end("{}");
      response.end(JSON.stringify({ choices: [{ message: answers.shift() }] }));
    });
  });
  await new Promise((done) => api.listen(0, "127.0.0.1", done));
  const url = `http://127.0.0.1:${api.address().port}/v1`;
  const models = spawn(program, ["models", url, "Aya/api/none"], { env });
  let listed = "";
  for await (const part of models.stdout) listed += part;
  assert.deepEqual(JSON.parse(listed), { models: ["big", "small"] });
  assert.match(execFileSync(program, ["models", "http://example.com/v1", "Aya/api/none"], { env, encoding: "utf8" }), /https/);

  saveSettings({ apis: [{ id: "test", name: "Fake", url, model: "small" }] });
  const agent = spawn(program, ["agent", "test"], { env, stdio: ["pipe", "pipe", "inherit"] });
  const events = [];
  createInterface({ input: agent.stdout }).on("line", (line) => events.push(JSON.parse(line)));
  const results = () => events.filter((event) => event.kind === "result");
  const ask = async (prompt, count) => {
    agent.stdin.write(JSON.stringify({ prompt }) + "\n");
    for (let tries = 0; tries < 100 && results().length < count; tries++) await pause(100);
  };
  agent.stdin.write('{"system":"You are Aya."}\n');
  await ask("six times seven", 1);
  await ask("again", 2);
  assert.deepEqual(events[0], { kind: "tool", name: "run" });
  assert.deepEqual(results(), [
    { kind: "result", text: "It is 42.", error: false },
    { kind: "result", text: "The usage limit is reached.", error: true },
  ]);
  assert.equal(asked[1].messages.at(-1).content, "42");
  agent.stdin.end();
  api.close();
}

const server = spawn(program, ["http", String(PORT)], { env, stdio: ["pipe", "inherit", "inherit"] });
try {
  await pause(1200);
  await Promise.all([key ? checkAddress() : console.log("no AYA_TEST_KEY: address not checked")]);
  await checkApi();
  console.log("connect: all passed");
} finally {
  server.stdin.end();
  await pause(300);
  assert.notEqual(server.exitCode, null, "the address must close together with Aya");
  rmSync(data, { recursive: true, force: true });
}
