import { byId, clone, invoke, toast } from "./shared.js";

const TITLES = { about: "About you", preferences: "How you like things", apps: "Your apps", lessons: "Lessons" };
const list = byId("factList");
const personality = byId("personalityText");

export function setUp() {
  byId("openMemoryButton").addEventListener("click", () => invoke("open_memory_folder"));
  personality.addEventListener("change", async () => {
    try {
      await invoke("save_personality", { text: personality.value });
      toast("Personality saved");
    } catch (error) {
      toast(String(error));
    }
  });
}

export async function show() {
  try {
    const [facts, text] = await Promise.all([invoke("memory_facts"), invoke("personality_text")]);
    if (document.activeElement !== personality) personality.value = text;
    showFacts(facts);
  } catch (error) {
    toast(String(error));
  }
}

function showFacts(facts) {
  const groups = Object.entries(Object.groupBy(facts, (fact) => fact.topic));
  list.replaceChildren(...groups.flatMap(([topic, group]) => [title(TITLES[topic] ?? topic), ...group.map(factRow)]));
  list.hidden = facts.length === 0;
}

function title(text) {
  const heading = document.createElement("h2");
  heading.textContent = text;
  return heading;
}

function factRow(fact) {
  const row = clone("factTemplate");
  row.querySelector("span").textContent = fact.text;
  row.querySelector("button").addEventListener("click", async () => {
    try {
      await invoke("forget_fact", { fact: fact.text });
    } catch (error) {
      toast(String(error));
    }
    show();
  });
  return row;
}
