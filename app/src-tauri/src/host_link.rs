// Link to the pc-control host: it connects to 127.0.0.1:10170 and sends one JSON object per line
// (start, step, approval, done, remembered, forgotten, guiding, guided). Aya answers with stop, approve or deny.
// Several AIs can be connected at once; the answer goes to the one that is running or asking.

use std::io::{BufRead, BufReader, Write};
use std::net::{TcpListener, TcpStream};
use std::sync::Mutex;
use std::thread;

use tauri::{AppHandle, Emitter, Manager};

const HOST_PORT: u16 = 10170;

#[derive(Default)]
pub struct HostConnection(Mutex<Option<TcpStream>>);

pub fn reply(app: &AppHandle, line: &str) {
    if let Some(stream) = app.state::<HostConnection>().0.lock().unwrap().as_mut() {
        let _ = writeln!(stream, "{line}");
    }
}

pub fn start(app: AppHandle) {
    let listener = match TcpListener::bind(("127.0.0.1", HOST_PORT)) {
        Ok(listener) => listener,
        Err(_) => {
            // Another Aya already owns the port: this copy has nothing to do.
            app.exit(0);
            return;
        }
    };
    thread::spawn(move || {
        for stream in listener.incoming().flatten() {
            let _ = stream.set_nodelay(true);
            let app_for_connection = app.clone();
            thread::spawn(move || handle_host(app_for_connection, stream));
        }
    });
}

fn handle_host(app: AppHandle, stream: TcpStream) {
    let Ok(writer) = stream.try_clone() else { return };
    for line in BufReader::new(stream).lines().map_while(Result::ok) {
        let message: serde_json::Value = serde_json::from_str(&line).unwrap_or_default();
        match message["type"].as_str() {
            Some("guiding") => crate::guide::show(&app, &message),
            Some("guided") => crate::guide::clear(&app),
            _ => {}
        }
        if takes_answers(&line) {
            if let Ok(writer) = writer.try_clone() {
                *app.state::<HostConnection>().0.lock().unwrap() = Some(writer);
            }
        }
        crate::log::write("host", &line);
        let _ = app.emit("host-message", line);
    }
}

fn takes_answers(line: &str) -> bool {
    let message: serde_json::Value = serde_json::from_str(line).unwrap_or_default();
    matches!(message["type"].as_str(), Some("start" | "step" | "approval"))
}

#[cfg(test)]
mod tests {
    use super::takes_answers;

    #[test]
    fn notes_do_not_take_over_the_answers() {
        assert!(takes_answers(r#"{"type":"approval","text":"Send?"}"#));
        assert!(!takes_answers(r#"{"type":"remembered","text":"Uses Chrome"}"#));
        assert!(!takes_answers("not json"));
    }
}
