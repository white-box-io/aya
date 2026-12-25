const log = [];
const attempt = (label, action) => {
  try { action(); log.push(label + " ok"); } catch (error) { log.push(label + " FAIL " + error.message); }
};
attempt("windows", () => pc.windows());
attempt("focus", () => pc.focus("Notepad"));
let entries = [];
attempt("map", () => { entries = pc.map("Notepad"); });
const editor = pc.find(entries, "Document", "") || pc.find(entries, "Edit", "");
log.push("editor " + (editor ? editor.id : "none") + " entries " + entries.length);
attempt("setValue", () => pc.setValue(editor.id, "steps test"));
return log;
