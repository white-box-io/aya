pc.focus("Notepad");
pc.diff("Notepad");
const editor = pc.find(pc.map("Notepad"), "Document", "") || pc.find(pc.map("Notepad"), "Edit", "");
pc.setValue(editor.id, "changed text " + Date.now());
return pc.waitForChange("Notepad", 3000);
