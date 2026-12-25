// Where Aya's helper programs and models live: inside the installed app first, then in the source
// folder this build came from.

use std::path::PathBuf;

use tauri::{AppHandle, Manager};

const SOURCE_PC_CONTROL: &str = "control/bin/Release/net10.0-windows10.0.19041.0/pc-control.exe";
const SOURCE_VOICE: &str = "voice/bin/Release/net10.0-windows10.0.19041.0/win-x64/AyaVoice.exe";
const SOURCE_MODELS: &str = "voice/models";

fn bundled(app: &AppHandle, relative: &str) -> Option<PathBuf> {
    let path = app.path().resource_dir().ok()?.join(relative);
    path.exists().then_some(path)
}

// A build runs from app/src-tauri/target/<profile>, so the source folder is one of the folders above it.
fn in_source_folder(relative: &str) -> Option<PathBuf> {
    let program = std::env::current_exe().ok()?;
    program.ancestors().skip(1).map(|folder| folder.join(relative)).find(|path| path.exists())
}

pub fn pc_control(app: &AppHandle) -> Option<PathBuf> {
    bundled(app, "sidecars/pc-control.exe").or_else(|| in_source_folder(SOURCE_PC_CONTROL))
}

pub fn voice_program(app: &AppHandle) -> Option<PathBuf> {
    bundled(app, "sidecars/AyaVoice.exe").or_else(|| in_source_folder(SOURCE_VOICE))
}

pub fn voice_models(app: &AppHandle) -> Option<PathBuf> {
    bundled(app, "models").or_else(|| in_source_folder(SOURCE_MODELS))
}

pub fn data_folder() -> PathBuf {
    let base = std::env::var_os("APPDATA").map(PathBuf::from).unwrap_or_else(std::env::temp_dir);
    let folder = base.join("Aya");
    let _ = std::fs::create_dir_all(&folder);
    folder
}
