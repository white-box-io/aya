// Runs the voice sidecar (speech to text, speech, chimes) and passes its events to the page.

use std::io::{BufRead, BufReader, Write};
use std::process::{ChildStdin, Command, Stdio};
use std::sync::Mutex;
use std::thread;

use tauri::{AppHandle, Emitter};

use crate::{log, paths, process};

pub struct Voice {
    input: Mutex<Option<ChildStdin>>,
}

impl Voice {
    pub fn start(app: &AppHandle) -> Voice {
        let input = match (paths::voice_program(app), paths::voice_models(app)) {
            (Some(program), Some(models)) => spawn(app, program, models),
            _ => {
                let _ = app.emit("voice-event", r#"{"ev":"error","text":"Voice engine is not installed."}"#);
                None
            }
        };
        Voice { input: Mutex::new(input) }
    }

    pub fn send(&self, line: &str) {
        if let Some(input) = self.input.lock().unwrap().as_mut() {
            let _ = writeln!(input, "{line}");
            let _ = input.flush();
        }
    }
}

fn spawn(app: &AppHandle, program: std::path::PathBuf, models: std::path::PathBuf) -> Option<ChildStdin> {
    let mut command = Command::new(program);
    command.arg(models).stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null());
    let mut child = process::hidden(&mut command).spawn().ok()?;
    let output = child.stdout.take()?;
    let input = child.stdin.take();
    let app = app.clone();
    thread::spawn(move || {
        for line in BufReader::new(output).lines().map_while(Result::ok) {
            if !line.contains(r#""ev":"level""#) && !line.contains(r#""ev":"partial""#) {
                log::write("voice", &line);
            }
            let _ = app.emit("voice-event", line);
        }
        let _ = app.emit("voice-event", r#"{"ev":"error","text":"Voice engine stopped."}"#);
        let _ = child.wait();
    });
    input
}
