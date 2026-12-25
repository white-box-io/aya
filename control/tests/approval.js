// Run with tests/aya-buttons.ps1: asks Aya for approval and reports the answer.
pc.sleep(600);
const approved = pc.confirm("Send the test note to nobody?", 20);
return { approved };
