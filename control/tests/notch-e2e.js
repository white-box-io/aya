pc.focus("Notepad");
const entries = pc.map("Notepad");
const editor = pc.find(entries, "Document", "");
pc.setValue(editor.id, "notch end to end");
pc.sleep(600);
return { notchVisibleDuringRun: pc.windows().some(title => title.includes("PC Control Notch")) };
