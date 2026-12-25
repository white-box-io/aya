// Which AIs Aya can use: the command line tools installed on this PC and the APIs the user added.

use std::path::PathBuf;
use std::process::Command;

use serde_json::{json, Value};

use crate::process;
use crate::settings::Settings;

const PROGRAMS: [(&str, &str, &[&str]); 4] = [
    ("claude", "Claude", &["claude.exe", "claude.cmd"]),
    ("codex", "Codex", &["codex.exe", "codex.cmd"]),
    ("opencode", "OpenCode", &["opencode.exe", "opencode.cmd"]),
    ("antigravity", "Antigravity", &["agy.exe", "agy.cmd"]),
];

pub fn program(brain: &str) -> Option<PathBuf> {
    let (_, _, files) = PROGRAMS.iter().find(|(id, _, _)| *id == brain)?;
    let search_path = std::env::var_os("PATH")?;
    let folders: Vec<PathBuf> = std::env::split_paths(&search_path).collect();
    files.iter().find_map(|file| folders.iter().map(|folder| folder.join(file)).find(|path| path.is_file()))
}

pub fn name(settings: &Settings, brain: &str) -> String {
    if let Some(api) = settings.api(brain) {
        return api.name.clone();
    }
    PROGRAMS.iter().find(|(id, _, _)| *id == brain).map(|(_, name, _)| name.to_string()).unwrap_or_else(|| "The AI".into())
}

pub fn list(settings: &Settings) -> Value {
    let programs = PROGRAMS.iter().map(|(id, name, _)| {
        let choice = settings.choice(id);
        json!({ "id": id, "name": name, "ready": program(id).is_some(), "model": choice.model, "effort": choice.effort })
    });
    let apis = settings.apis.iter().map(|api| {
        json!({ "id": format!("api:{}", api.id), "name": api.name, "ready": true, "model": api.model, "effort": "" })
    });
    programs.chain(apis).collect()
}

// The next AI to try when `tried` have all reached their limits.
pub fn next(settings: &Settings, tried: &[String]) -> Option<String> {
    let programs = PROGRAMS.iter().map(|(id, _, _)| id.to_string()).filter(|id| program(id).is_some());
    let apis = settings.apis.iter().map(|api| format!("api:{}", api.id));
    programs.chain(apis).find(|brain| !tried.contains(brain))
}

// [{id, name}]; an empty id is the AI's own default.
pub fn models(brain: &str) -> Vec<Value> {
    let option = |id: &str, name: &str| json!({ "id": id, "name": name });
    let own_default = option("", "Its own default");
    match brain {
        "claude" => vec![option("haiku", "Haiku (fastest)"), option("sonnet", "Sonnet"), option("opus", "Opus"), option("fable", "Fable")],
        "codex" => std::iter::once(own_default).chain(codex_models()).collect(),
        "opencode" => std::iter::once(own_default).chain(listed_models(brain)).collect(),
        "antigravity" => std::iter::once(own_default).chain(listed_models(brain)).collect(),
        _ => vec![],
    }
}

fn codex_models() -> Vec<Value> {
    let home = std::env::var_os("USERPROFILE").map(PathBuf::from).unwrap_or_default();
    let cache = std::fs::read_to_string(home.join(".codex").join("models_cache.json")).unwrap_or_default();
    let cache: Value = serde_json::from_str(&cache).unwrap_or_default();
    let models = cache["models"].as_array().cloned().unwrap_or_default();
    models
        .iter()
        .filter(|model| model["visibility"] == "list")
        .map(|model| json!({ "id": model["slug"], "name": model["display_name"] }))
        .collect()
}

// "opencode models" prints one id per line; "agy models" prints id, tab, name.
fn listed_models(brain: &str) -> Vec<Value> {
    let Some(program) = program(brain) else { return vec![] };
    let Ok(output) = process::hidden(Command::new(program).arg("models")).output() else { return vec![] };
    String::from_utf8_lossy(&output.stdout)
        .lines()
        .map(str::trim)
        .filter(|line| !line.is_empty() && !line.ends_with("..."))
        .map(|line| {
            let (id, name) = line.split_once('\t').unwrap_or((line, line));
            json!({ "id": id.trim(), "name": name.trim() })
        })
        .collect()
}
