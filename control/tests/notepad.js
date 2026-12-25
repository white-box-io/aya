pc.launch("notepad.exe");
pc.waitFor(() => pc.windows().find(title => title.includes("Notepad")));
pc.focus("Notepad");
pc.sleep(500);
const entries = pc.map("Notepad");
const editor = pc.find(entries, "Document", "") || pc.find(entries, "Edit", "");
pc.setValue(editor.id, "Hello from pc-control");
return { entryCount: entries.length, editorId: editor.id, after: pc.map("Notepad").filter(e => e.value).map(e => e.value) };
