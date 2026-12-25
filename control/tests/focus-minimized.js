// Opens Notepad, minimizes it, and checks that pc.focus brings it back and that typing lands in it.
pc.launch('notepad.exe');
const title = pc.waitFor(() => pc.windows().find(name => /^(\*)?Untitled - Notepad$/.test(name)));
pc.focus(title);
pc.keys('Win+Down');
pc.sleep(500);
pc.keys('Win+Down');
pc.sleep(700);
pc.focus('Untitled - Notepad');
pc.type('Aya can find a minimized window and type in it.');
pc.sleep(300);
const entries = pc.map('Untitled - Notepad');
const editor = entries.find(entry => entry.value && entry.value.includes('minimized window'));
return { typed: editor ? editor.value : null };
