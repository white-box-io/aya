// Aya's MCP address for other AIs (served by pc-control, HttpMcpServer.cs), and what the Connect and
// Memory pages show.

use std::process::{Child, Command, Stdio};
use std::sync::Mutex;

use serde_json::{json, Value};
use tauri::{AppHandle, Manager};

use crate::{credentials, paths, process};

const ADDRESS: &str = "http://127.0.0.1:10171/mcp";
const KEY_NAME: &str = "Aya/mcp";

// Its input stays open as long as Aya runs; pc-control ends when it closes.
pub struct McpAddress(#[allow(dead_code)] Mutex<Option<Child>>);

pub fn start(app: &AppHandle) {
    if credentials::read(KEY_NAME).is_none() {
        let _ = new_key();
    }
    let child = paths::pc_control(app).and_then(|host| {
        let mut command = Command::new(host);
        command.arg("http").stdin(Stdio::piped()).stdout(Stdio::null()).stderr(Stdio::null());
        process::hidden(&mut command).spawn().ok()
    });
    app.manage(McpAddress(Mutex::new(child)));
}

pub fn new_key() -> Result<String, String> {
    let key = credentials::random_key()?;
    credentials::write(KEY_NAME, &key)?;
    Ok(key)
}

pub fn info() -> Value {
    let seen = std::fs::read_to_string(paths::data_folder().join("clients.json")).unwrap_or_default();
    let seen: Value = serde_json::from_str(&seen).unwrap_or_else(|_| json!({}));
    json!({ "address": ADDRESS, "key": credentials::read(KEY_NAME), "seen": seen })
}

fn ask_host(app: &AppHandle, arguments: &[&str]) -> Result<String, String> {
    let host = paths::pc_control(app).ok_or("The pc-control host is not installed.")?;
    let output = process::hidden(Command::new(host).args(arguments)).output().map_err(|error| error.to_string())?;
    if !output.status.success() {
        return Err("That did not work. Open the page again.".into());
    }
    Ok(String::from_utf8_lossy(&output.stdout).into_owned())
}

pub fn facts(app: &AppHandle) -> Result<Value, String> {
    serde_json::from_str(&ask_host(app, &["memory"])?).map_err(|error| error.to_string())
}

pub fn forget(app: &AppHandle, fact: &str) -> Result<(), String> {
    ask_host(app, &["forget", fact]).map(|_| ())
}

pub fn pick_folder(app: &AppHandle, start: &str) -> Result<Option<String>, String> {
    serde_json::from_str(&ask_host(app, &["pick-folder", start])?).map_err(|error| error.to_string())
}

pub fn api_models(app: &AppHandle, url: &str, key_name: &str) -> Result<Value, String> {
    let answer: Value = serde_json::from_str(&ask_host(app, &["models", url, key_name])?).map_err(|error| error.to_string())?;
    match answer["error"].as_str() {
        Some(message) => Err(message.to_string()),
        None => Ok(answer["models"].clone()),
    }
}
