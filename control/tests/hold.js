pc.focus("Notepad");
pc.sleep(300);
pc.launch("notepad.exe");
pc.sleep(7000);
const approved = pc.confirm("Send the email to Raj?", 15);
return { approved };
