use std::os::windows::process::CommandExt;
use std::process::Command;

const CREATE_NO_WINDOW: u32 = 0x0800_0000;

// Child programs run without flashing a console window.
pub fn hidden(command: &mut Command) -> &mut Command {
    command.creation_flags(CREATE_NO_WINDOW)
}

// Ends a process and everything it started (Claude starts MCP servers of its own).
pub fn kill_tree(process_id: u32) {
    let _ = hidden(&mut Command::new("taskkill"))
        .args(["/PID", &process_id.to_string(), "/T", "/F"])
        .output();
}
