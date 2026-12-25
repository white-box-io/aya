// Checks Aya's memory through the real MCP server, in a temporary folder.
// Run: node control/tests/brain.mjs
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { fileURLToPath } from "node:url";

const folder = mkdtempSync(join(tmpdir(), "aya-brain-"));
const program = fileURLToPath(new URL("../bin/Release/net10.0-windows10.0.19041.0/pc-control.exe", import.meta.url));

function connect() {
  const server = spawn(program, ["serve"], { env: { ...process.env, AYA_BRAIN: folder }, stdio: ["pipe", "pipe", "inherit"] });
  const waiting = new Map();
  let lastId = 0;
  createInterface({ input: server.stdout }).on("line", (line) => {
    const reply = JSON.parse(line);
    waiting.get(reply.id)(reply.result ?? reply.error);
  });
  const request = (method, params = {}) =>
    new Promise((done) => {
      waiting.set(++lastId, done);
      server.stdin.write(JSON.stringify({ jsonrpc: "2.0", id: lastId, method, params }) + "\n");
    });
  const call = async (name, input) => {
    const reply = await request("tools/call", { name, arguments: input });
    return { text: reply.content[0].text, failed: reply.isError };
  };
  return { request, call, close: () => server.stdin.end() };
}

const first = connect();
const second = connect();
try {
  await first.request("initialize");
  const { tools } = await first.request("tools/list");
  assert.deepEqual(tools.map((tool) => tool.name), ["run", "api", "remember", "recall", "forget"]);

  const save = (topic, fact, client = first) => client.call("remember", { topic, fact });
  assert.match((await save("apps", "Says browser and means Chrome")).text, /^Saved/);
  assert.equal((await save("apps", "says browser, and means chrome.")).text, "Already known.");
  assert.match((await save("about", "Likes মিষ্টি and café coffee", second)).text, /^Saved/);
  assert.match((await save("preferences", "Uses a password manager")).text, /^Saved/);

  for (const secret of ["The password is hunter2", "api_key = abc", "Card 4111 1111 1111 1111", "ghp_abcdefghijklmnop123"]) {
    assert.ok((await save("about", secret)).failed, "refused: " + secret);
  }
  assert.ok((await save("../evil", "x")).failed, "unknown topic is refused");
  assert.ok((await save("about", "x".repeat(300))).failed, "long text is refused");

  assert.match((await first.call("recall", { question: "which browser" })).text, /Chrome/);
  assert.match((await first.call("recall", {})).text, /মিষ্টি and café/);
  assert.equal((await first.call("recall", { question: "zebra" })).text, "Nothing remembered about that.");

  const both = await Promise.all(
    Array.from({ length: 20 }, (_, index) => save("lessons", `Lesson number ${index}`, index % 2 ? first : second)),
  );
  assert.ok(both.every((reply) => !reply.failed));
  assert.equal(readFileSync(join(folder, "lessons.md"), "utf8").trim().split("\n").length, 20, "two AIs at once lose nothing");

  assert.match((await first.call("forget", { fact: "Lesson" })).text, /^Several/);
  assert.match((await first.call("forget", { fact: "Lesson number 7" })).text, /^Forgotten/);
  assert.match((await first.call("forget", { fact: "Lesson number 7" })).text, /^No fact/);

  const { instructions } = await second.request("initialize");
  assert.match(instructions, /means Chrome/);
  assert.ok(instructions.length < 2048, "fits the limit some AIs put on instructions");
  console.log("brain: all passed");
} finally {
  first.close();
  second.close();
  rmSync(folder, { recursive: true, force: true });
}
