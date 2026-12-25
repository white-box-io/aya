// "Start with Windows", kept in the user's own Run key.

use std::process::Command;

use crate::process;

const RUN_KEY: &str = r"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";

pub fn is_on() -> bool {
    process::hidden(&mut Command::new("reg"))
        .args(["query", RUN_KEY, "/v", "Aya"])
        .output()
        .map(|output| output.status.success())
        .unwrap_or(false)
}

pub fn set(on: bool) {
    let mut command = Command::new("reg");
    if on {
        let Ok(exe) = std::env::current_exe() else { return };
        command.args(["add", RUN_KEY, "/v", "Aya", "/t", "REG_SZ", "/f", "/d"]).arg(format!("\"{}\"", exe.display()));
    } else {
        command.args(["delete", RUN_KEY, "/v", "Aya", "/f"]);
    }
    let _ = process::hidden(&mut command).output();
}
