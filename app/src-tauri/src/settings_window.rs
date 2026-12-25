// The settings window and the commands its page uses. The window exists only while it is open, so it
// costs no memory the rest of the time.

use std::process::Command;

use serde_json::{json, Value};
use tauri::{AppHandle, Emitter, Manager, WebviewUrl, WebviewWindowBuilder};

use crate::settings::{self, Settings};
use crate::{autostart, brain, connect, credentials, paths, personality, process};

// The page draws its own rounded window and shadow inside this margin.
const SHADOW_MARGIN: f64 = 24.0;
const WIDTH: f64 = 780.0;
const HEIGHT: f64 = 640.0;

// Creating a window on the main thread from a command freezes WebView2, so this runs on its own thread.
pub fn open(app: &AppHandle) {
    let app = app.clone();
    std::thread::spawn(move || {
        if let Some(window) = app.get_webview_window("settings") {
            let _ = window.unminimize();
            let _ = window.set_focus();
            return;
        }
        let mut builder = WebviewWindowBuilder::new(&app, "settings", WebviewUrl::App("settings.html".into()));
        // WebView2 refuses a second window whose browser arguments differ from the first one's.
        if let Some(arguments) = app.config().app.windows.first().and_then(|main| main.additional_browser_args.clone()) {
            builder = builder.additional_browser_args(&arguments);
        }
        let built = builder
            .title("Aya settings")
            .inner_size(WIDTH + 2.0 * SHADOW_MARGIN, HEIGHT + 2.0 * SHADOW_MARGIN)
            .center()
            .resizable(false)
            .maximizable(false)
            .decorations(false)
            .transparent(true)
            .shadow(false)
            .visible(false)
            .build();
        if let Err(error) = built {
            crate::log::write("settings", &error.to_string());
        }
    });
}

#[tauri::command]
pub fn open_settings(app: AppHandle) {
    open(&app);
}

#[tauri::command(async)]
pub fn save_settings(patch: Value, app: AppHandle) -> Result<Settings, String> {
    let before = settings::load();
    let after = settings::save(patch)?;
    if before.brain != after.brain {
        brain::choose_again(&app);
    }
    let changes_the_ai = before.brain != after.brain
        || before.brains != after.brains
        || before.apis != after.apis
        || before.access != after.access
        || before.workdir != after.workdir
        || before.learn != after.learn;
    if changes_the_ai {
        brain::end_if_idle(&app);
    }
    let _ = app.emit("settings-changed", &after);
    Ok(after)
}

#[tauri::command(async)]
pub fn brain_list() -> Value {
    brain::catalog::list(&settings::load())
}

#[tauri::command(async)]
pub fn brain_models(brain: String) -> Vec<Value> {
    brain::catalog::models(&brain)
}

#[tauri::command(async)]
pub fn api_models(url: String, id: String, app: AppHandle) -> Result<Value, String> {
    connect::api_models(&app, &url, &format!("Aya/api/{id}"))
}

fn checked_name(name: &str) -> Result<&str, String> {
    credentials::is_allowed(name).then_some(name).ok_or_else(|| "That is not one of Aya's keys.".into())
}

#[tauri::command(async)]
pub fn save_key(name: String, key: String) -> Result<(), String> {
    credentials::write(checked_name(&name)?, &key)
}

#[tauri::command(async)]
pub fn delete_key(name: String) -> Result<(), String> {
    credentials::delete(checked_name(&name)?);
    Ok(())
}

#[tauri::command(async)]
pub fn connect_info() -> Value {
    connect::info()
}

#[tauri::command(async)]
pub fn new_connect_key() -> Result<String, String> {
    connect::new_key()
}

#[tauri::command(async)]
pub fn memory_facts(app: AppHandle) -> Result<Value, String> {
    connect::facts(&app)
}

#[tauri::command(async)]
pub fn forget_fact(fact: String, app: AppHandle) -> Result<(), String> {
    connect::forget(&app, &fact)
}

#[tauri::command(async)]
pub fn personality_text() -> String {
    personality::load()
}

#[tauri::command(async)]
pub fn save_personality(text: String, app: AppHandle) -> Result<(), String> {
    personality::save(&text)?;
    brain::end_if_idle(&app);
    Ok(())
}

#[tauri::command(async)]
pub fn pc_info() -> Value {
    json!({ "startsWithWindows": autostart::is_on(), "version": env!("CARGO_PKG_VERSION") })
}

#[tauri::command(async)]
pub fn set_autostart(on: bool) -> bool {
    autostart::set(on);
    autostart::is_on()
}

#[tauri::command(async)]
pub fn pick_folder(start: String, app: AppHandle) -> Result<Option<String>, String> {
    connect::pick_folder(&app, &start)
}

#[tauri::command(async)]
pub fn open_memory_folder() {
    let folder = paths::data_folder().join("brain");
    let _ = std::fs::create_dir_all(&folder);
    let _ = Command::new("explorer").arg(folder).spawn();
}

// The settings give a name, never an address, so it cannot open anything else.
#[tauri::command(async)]
pub fn open_page(name: String) {
    let address = match name.as_str() {
        "source" => "https://github.com/white-box-io/aya",
        "elevenlabs" => "https://elevenlabs.io/app/developers/api-keys",
        "google" => "https://console.cloud.google.com/apis/credentials",
        "azure" => "https://portal.azure.com/#create/Microsoft.CognitiveServicesSpeechServices",
        _ => return,
    };
    let _ = process::hidden(&mut Command::new("rundll32")).args(["url.dll,FileProtocolHandler", address]).spawn();
}
