// A small event log at %APPDATA%\Aya\aya.log: hotkeys, voice, host and brain events, one line each.
// Used to find out what really happened when something goes wrong. Starts over when it passes 1 MB.

use std::fs::OpenOptions;
use std::io::Write;
use std::sync::Mutex;
use std::time::{SystemTime, UNIX_EPOCH};

use crate::paths;

const MAX_BYTES: u64 = 1_000_000;
static WRITE_LOCK: Mutex<()> = Mutex::new(());

pub fn write(source: &str, text: &str) {
    let _guard = WRITE_LOCK.lock();
    let path = paths::data_folder().join("aya.log");
    let too_big = std::fs::metadata(&path).map(|meta| meta.len() > MAX_BYTES).unwrap_or(false);
    let file = OpenOptions::new().create(true).append(!too_big).write(true).truncate(too_big).open(&path);
    if let Ok(mut file) = file {
        let millis = SystemTime::now().duration_since(UNIX_EPOCH).map(|time| time.as_millis()).unwrap_or(0);
        let _ = writeln!(file, "{millis} {source} {}", text.replace('\n', " "));
    }
}
