// User settings in %APPDATA%\Aya\settings.json. Missing fields fall back to the defaults below,
// so new settings can be added without breaking older files. Keys never go in here: see credentials.rs.
// pc-control reads `access`, `learn`, `clients` and `apis` from the same file (AyaSettings.cs).

use std::collections::HashMap;
use std::sync::Mutex;

use serde::{Deserialize, Serialize};
use serde_json::Value;

use crate::paths;

#[derive(Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Settings {
    /// Which AI drives Aya: claude, codex, opencode, antigravity, or api:<id> from `apis`.
    pub brain: String,
    /// Model and thinking level per AI. An empty model means the AI's own default.
    pub brains: HashMap<String, BrainChoice>,
    pub apis: Vec<Api>,
    /// Go on with the next AI when the chosen one reaches its usage limit.
    pub switch_on_limit: bool,
    /// ask: approve every run. auto: only Aya's tools. full: everything the AI can do.
    pub access: String,
    /// Folder the AI works in. Its .mcp.json servers are added next to pc-control.
    pub workdir: String,
    /// Extra instructions added to the AI's system prompt.
    pub extra_instructions: String,
    /// Keep talking in the same conversation if the next ask comes within this many minutes.
    pub follow_up_minutes: u64,
    /// Stop listening after this many seconds without a word; one Right Ctrl tap listens again.
    pub idle_after_seconds: u64,
    pub speak_replies: bool,
    pub sounds: bool,
    /// Online voices in the order they are tried. Then comes Kokoro if installed, then the Windows voice.
    pub voices: Vec<VoiceAccount>,
    /// Kokoro speaker number.
    pub voice_id: i32,
    /// Id of the Windows voice; empty means Aya picks one.
    pub windows_voice: String,
    /// Stop using an online voice at 90% of its free monthly limit.
    pub stay_free: bool,
    /// Free the speech model after this many quiet minutes; 0 keeps it loaded.
    pub free_model_minutes: u64,
    /// Moving the mouse during a run stops it, so the user can take control back.
    pub stop_on_mouse_move: bool,
    /// Save lasting facts about the user while talking.
    pub learn: bool,
    /// Show which AI took over when it changes.
    pub show_logo: bool,
    /// What each AI that connects from outside may do.
    pub clients: HashMap<String, ClientChoice>,
}

#[derive(Clone, Default, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct BrainChoice {
    pub model: String,
    pub effort: String,
}

#[derive(Clone, Default, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Api {
    pub id: String,
    pub name: String,
    pub url: String,
    pub model: String,
}

#[derive(Clone, Default, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct VoiceAccount {
    pub id: String,
    pub service: String,
    pub name: String,
    pub voice: String,
    pub voice_name: String,
    pub region: String,
}

#[derive(Clone, Default, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct ClientChoice {
    #[serde(skip_serializing_if = "Option::is_none")]
    pub memory: Option<bool>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub control: Option<bool>,
}

impl Default for Settings {
    fn default() -> Self {
        let home = std::env::var("USERPROFILE").unwrap_or_else(|_| "C:\\".into());
        Settings {
            brain: "claude".into(),
            brains: HashMap::new(),
            apis: Vec::new(),
            switch_on_limit: true,
            access: "auto".into(),
            workdir: home,
            extra_instructions: String::new(),
            follow_up_minutes: 10,
            idle_after_seconds: 8,
            speak_replies: true,
            sounds: true,
            voices: Vec::new(),
            voice_id: 3,
            windows_voice: String::new(),
            stay_free: true,
            free_model_minutes: 5,
            stop_on_mouse_move: true,
            learn: true,
            show_logo: true,
            clients: HashMap::new(),
        }
    }
}

impl Settings {
    pub fn choice(&self, brain: &str) -> BrainChoice {
        let mut choice = self.brains.get(brain).cloned().unwrap_or_default();
        if brain == "claude" && choice.model.is_empty() {
            choice.model = "haiku".into();
        }
        if choice.effort.is_empty() {
            choice.effort = "low".into();
        }
        choice
    }

    pub fn api(&self, brain: &str) -> Option<&Api> {
        let id = brain.strip_prefix("api:")?;
        self.apis.iter().find(|api| api.id == id)
    }
}

static WRITING: Mutex<()> = Mutex::new(());

pub fn file_path() -> std::path::PathBuf {
    paths::data_folder().join("settings.json")
}

pub fn load() -> Settings {
    std::fs::read_to_string(file_path()).map(|text| parse(&text)).unwrap_or_default()
}

fn parse(text: &str) -> Settings {
    let mut settings = serde_json::from_str::<Settings>(text).unwrap_or_default();
    if settings.brain == "claude-cli" {
        settings.brain = "claude".into();
    }
    settings
}

// Changes only the fields in the patch.
pub fn save(patch: Value) -> Result<Settings, String> {
    let _writing = WRITING.lock().unwrap();
    let next = merged(&load(), patch)?;
    let text = serde_json::to_string_pretty(&next).map_err(|error| error.to_string())?;
    let path = file_path();
    let new_file = path.with_extension("json.new");
    std::fs::write(&new_file, text)
        .and_then(|_| std::fs::rename(&new_file, &path))
        .map_err(|error| format!("Could not save the settings: {error}"))?;
    Ok(next)
}

fn merged(settings: &Settings, patch: Value) -> Result<Settings, String> {
    let mut all = serde_json::to_value(settings).map_err(|error| error.to_string())?;
    let fields = patch.as_object().ok_or("The change is not an object.")?;
    for (name, value) in fields {
        all[name] = value.clone();
    }
    serde_json::from_value(all).map_err(|error| format!("That value does not fit: {error}"))
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    #[test]
    fn an_old_file_still_works() {
        let settings = parse(r#"{"brain":"claude-cli","model":"haiku","effort":"low","followUpMinutes":3}"#);
        assert_eq!(settings.brain, "claude");
        assert_eq!(settings.choice("claude").model, "haiku");
        assert_eq!(settings.follow_up_minutes, 3);
        assert_eq!(settings.access, "auto");
    }

    #[test]
    fn a_patch_changes_only_its_fields() {
        let changed = merged(&Settings::default(), json!({ "access": "ask", "idleAfterSeconds": 20 })).unwrap_or_default();
        assert_eq!((changed.access.as_str(), changed.idle_after_seconds, changed.sounds), ("ask", 20, true));
        assert!(merged(&Settings::default(), json!({ "sounds": "loud" })).is_err());
    }
}
