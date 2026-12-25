// Runs dist/aya.js with a fake window, voice and clock, and checks the Right Ctrl listening flow.
// Run: node app/tests/listening.mjs
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { mock } from "node:test";
import vm from "node:vm";

mock.timers.enable({ apis: ["setTimeout", "setInterval"] });

const handlers = {};
let voiceCommands = [];
let asked = [];
let spoken = null;

function fakeElement() {
  const classes = new Set();
  return {
    dataset: {},
    style: { setProperty() {} },
    classList: {
      add: (name) => classes.add(name),
      remove: (name) => classes.delete(name),
      contains: (name) => classes.has(name),
      toggle: (name, on) => (on ? classes.add(name) : classes.delete(name)),
    },
    addEventListener() {},
    animate() {},
    focus() {},
    textContent: "",
    value: "",
  };
}

const ACCOUNT = { id: "a", service: "elevenlabs", voice: "v", region: "" };
const elements = {};
const byId = (id) => (elements[id] ??= fakeElement());
const invoke = async (name, input) => {
  if (name === "voice_send") {
    const command = JSON.parse(input.line);
    voiceCommands.push(command.cmd);
    if (command.cmd === "speak") spoken = command;
  }
  if (name === "brain_ask") asked.push(input.prompt);
  if (name === "aya_settings") {
    return { idleAfterSeconds: 8, stopOnMouseMove: true, speakReplies: true, voices: [ACCOUNT], voiceId: 3, stayFree: true, sounds: true, freeModelMinutes: 5, showLogo: true };
  }
};
const page = {
  window: { __TAURI__: { event: { listen: (name, handler) => (handlers[name] = handler) }, core: { invoke } } },
  document: { getElementById: byId, documentElement: fakeElement(), addEventListener() {} },
  matchMedia: () => ({ matches: false }),
  getComputedStyle: () => ({ borderTopLeftRadius: "18px" }),
  requestAnimationFrame: () => 0,
  cancelAnimationFrame() {},
  startAmbient() {},
  stopAmbient() {},
  ResizeObserver: class { observe() {} },
  setTimeout, clearTimeout, setInterval, console,
};
const read = (file) => readFileSync(new URL(`../dist/${file}`, import.meta.url), "utf8");
vm.runInNewContext(read("voices.js") + read("aya.js"), page);
await Promise.resolve();
await Promise.resolve();

const key = (name) => handlers.hotkey({ payload: name });
const voice = (ev, more = {}) => handlers["voice-event"]({ payload: JSON.stringify({ ev, ...more }) });
const answer = () => handlers["brain-event"]({ payload: { kind: "result", text: "Done." } });
const mode = () => byId("stage").dataset.mode;
const sent = () => voiceCommands.filter((command) => ["listen", "stop", "cancel"].includes(command));
const reset = () => ((voiceCommands = []), (asked = []));

key("tap");
assert.deepEqual(sent(), [], "one tap does nothing while Aya is closed");

key("talk");
voice("listening");
assert.deepEqual(sent(), ["listen"], "a double tap listens at once");
assert.equal(mode(), "listening");

mock.timers.tick(6000);
voice("partial", { text: "open chrome" });
mock.timers.tick(6000);
assert.deepEqual(sent(), ["listen"], "talking keeps her listening");
voice("final", { text: "open chrome" });
assert.deepEqual(asked, ["Open chrome"], "a pause sends the sentence");
answer();

reset();
mock.timers.tick(8000);
assert.deepEqual(sent(), ["stop"], "silence closes the microphone");
voice("stopped");
assert.equal(mode(), "answer");

reset();
key("tap");
assert.deepEqual(sent(), ["listen"], "one tap listens again");
voice("listening");
key("tap");
assert.deepEqual(sent(), ["listen"], "a tap while listening changes nothing");

mock.timers.tick(8000);
key("tap");
voice("listening");
voice("stopped");
voice("stopped");
reset();

key("hold");
voice("listening");
voice("final", { text: "first" });
mock.timers.tick(20000);
assert.deepEqual(asked, [], "a hold waits for the release");
voice("final", { text: "second" });
key("release");
voice("stopped");
assert.deepEqual(asked, ["First second"], "a hold sends one request");
answer();

reset();
key("talk");
assert.deepEqual(sent(), ["cancel"], "a double tap closes her");
voice("final", { text: "late words" });
assert.deepEqual(asked, [], "nothing is sent after closing");

reset();
key("talk");
voice("listening");
voice("final", { text: "show me the volume" });
const host = (message) => handlers["host-message"]({ payload: JSON.stringify(message) });
host({ type: "start" });
host({ type: "guiding", box: [1, 2, 3, 4], text: "Click here", seconds: 30 });
key("mouse");
assert.equal(vm.runInNewContext("state.pending", page), 1, "moving the mouse does not stop a guide");
console.log("listening flow: all passed");
