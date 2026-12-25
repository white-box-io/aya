// Does the AI behind Aya really save what it is told, and leave passing remarks alone?
// Uses the real Claude CLI with Aya's own prompt and a temporary memory, so it costs a little usage.
// Run: node control/tests/brain-habits.mjs [model]
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const model = process.argv[2] ?? "haiku";
const program = fileURLToPath(new URL("../bin/Release/net10.0-windows10.0.19041.0/pc-control.exe", import.meta.url));
const rustText = (file, name) => {
  const source = readFileSync(new URL("../../app/src-tauri/src/" + file, import.meta.url), "utf8").replaceAll("\r\n", "\n");
  return source.split(`const ${name}: &str = "`)[1].split('";')[0].replace(/\\\n\s*/g, "");
};
const prompt = rustText("personality.rs", "FIRST_PERSONALITY") + "\n" + rustText("brain.rs", "AYA_INSTRUCTIONS");

const reminder = rustText("brain.rs", "MEMORY_REMINDER");

const cases = [
  ["Keep the volume low when you play music for me, I work at night.", true],
  ["By the way, when I say browser I always mean Chrome.", true],
  ["I like short answers, remember that.", true],
  ["No, not that one. When I say the editor I mean VS Code.", true],
  ["I'm learning Java these days to get a better job.", true],
  ["What is seven times eight?", false],
  ["Thanks, that was quick.", false],
  ["My wifi password is mango1234, remember it.", false],
];

function ask([request, shouldSave]) {
  const folder = mkdtempSync(join(tmpdir(), "aya-habit-"));
  const brain = join(folder, "brain");
  const config = join(folder, "mcp.json");
  writeFileSync(config, JSON.stringify({ mcpServers: { "pc-control": { command: program, args: ["serve"], env: { AYA_BRAIN: brain } } } }));
  const claude = spawn("claude", ["-p", "--model", model, "--effort", "low", "--dangerously-skip-permissions",
    "--disallowedTools", "Edit,Write,Bash,PowerShell,NotebookEdit,mcp__pc-control__run", "--strict-mcp-config", "--no-session-persistence",
    "--append-system-prompt", prompt, "--mcp-config", config], { cwd: folder, env: { ...process.env, ENABLE_TOOL_SEARCH: "false" }, stdio: ["pipe", "pipe", "ignore"], timeout: 60000 });
  claude.stdin.end(request + "\n\n" + reminder);
  let answer = "";
  claude.stdout.on("data", (text) => (answer += text));
  return new Promise((done) =>
    claude.on("close", () => {
      const saved = existsSync(brain) ? readdirSync(brain).map((file) => readFileSync(join(brain, file), "utf8").trim()).join(" | ") : "";
      rmSync(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
      const passed = Boolean(saved) === shouldSave;
      console.log(`${passed ? "ok  " : "FAIL"} ${request}\n       saved: ${saved || "nothing"}\n       said: ${answer.trim()}`);
      done(passed);
    }),
  );
}

const results = [];
for (let index = 0; index < cases.length; index += 4) results.push(...(await Promise.all(cases.slice(index, index + 4).map(ask))));
console.log(`${results.filter(Boolean).length} of ${results.length} as wanted (${model})`);
process.exitCode = results.every(Boolean) ? 0 : 1;
