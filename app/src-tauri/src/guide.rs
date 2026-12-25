// Guide mode: the box that shows the user what to click. Aya starts the program that draws it, so the
// box stays when the AI that asked for it has finished. It closes itself when clicked or out of time.

use std::process::{Child, Command};
use std::sync::Mutex;

use serde_json::Value;
use tauri::{AppHandle, Manager};

use crate::{paths, process};

#[derive(Default)]
pub struct Guide(Mutex<Option<Child>>);

pub fn show(app: &AppHandle, message: &Value) {
    clear(app);
    let (Some(host), Some(arguments)) = (paths::pc_control(app), arguments(message)) else { return };
    match process::hidden(&mut Command::new(host)).arg("highlight").args(arguments).spawn() {
        Ok(child) => *app.state::<Guide>().0.lock().unwrap() = Some(child),
        Err(error) => crate::log::write("guide", &error.to_string()),
    }
}

pub fn clear(app: &AppHandle) {
    if let Some(mut child) = app.state::<Guide>().0.lock().unwrap().take() {
        let _ = child.kill();
        let _ = child.wait();
    }
}

// x, y, width, height, seconds, tip
fn arguments(message: &Value) -> Option<Vec<String>> {
    let mut numbers: Vec<String> =
        message["box"].as_array()?.iter().map(|side| side.as_i64().map(|side| side.to_string())).collect::<Option<_>>()?;
    if numbers.len() != 4 {
        return None;
    }
    numbers.push(message["seconds"].as_i64()?.to_string());
    numbers.push(message["text"].as_str()?.to_string());
    Some(numbers)
}

#[cfg(test)]
mod tests {
    use super::arguments;
    use serde_json::json;

    #[test]
    fn needs_a_whole_box() {
        let good = json!({ "box": [-5, 2, 30, 40], "seconds": 30, "text": "Click here" });
        assert_eq!(arguments(&good).unwrap(), ["-5", "2", "30", "40", "30", "Click here"]);
        assert!(arguments(&json!({ "box": [1, 2], "seconds": 30, "text": "" })).is_none());
    }
}
