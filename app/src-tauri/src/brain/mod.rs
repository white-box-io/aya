// The AI that turns requests into pc-control scripts: the one chosen in the settings, or the next one
// when that reaches its limit.
//
// Events sent to the page as "brain-event":
//   {kind:"tool", name}
//   {kind:"text", text}
//   {kind:"result", text, error}   one per request
//   {kind:"switched", brain, name}  another AI took over

pub mod catalog;
mod events;
mod launch;

use std::collections::{HashMap, VecDeque};
use std::io::{BufRead, BufReader, Read, Write};
use std::process::{Child, ChildStdin};
use std::sync::{Mutex, MutexGuard};
use std::thread;
use std::time::{Duration, Instant};

use serde_json::{json, Value};
use tauri::{AppHandle, Emitter, Manager};

use crate::settings::Settings;
use crate::{log, process, settings};
use events::BrainEvent;

// After a switch, the chosen AI gets another chance after this long.
const TRY_AGAIN_AFTER: Duration = Duration::from_secs(60 * 60);

struct Running {
    brain: String,
    process_id: u32,
    input: Option<ChildStdin>,
    last_text: String,
}

#[derive(Default)]
struct Work {
    running: Option<Running>,
    /// Requests without an answer yet, oldest first.
    waiting: VecDeque<String>,
    /// How many of those the running AI already has.
    sent: usize,
    conversations: HashMap<String, (String, Instant)>,
    /// AIs that reached their limit, and when.
    limited: Vec<(String, Instant)>,
}

#[derive(Default)]
pub struct BrainState(Mutex<Work>);

fn work(app: &AppHandle) -> MutexGuard<'_, Work> {
    app.state::<BrainState>().inner().0.lock().unwrap()
}

impl Work {
    fn chosen_brain(&mut self, settings: &Settings) -> String {
        self.limited.retain(|(_, at)| at.elapsed() < TRY_AGAIN_AFTER);
        let limited: Vec<String> = self.limited.iter().map(|(brain, _)| brain.clone()).collect();
        if !settings.switch_on_limit || !limited.contains(&settings.brain) {
            return settings.brain.clone();
        }
        catalog::next(settings, &limited).unwrap_or_else(|| settings.brain.clone())
    }

    fn recent_conversation(&self, brain: &str, settings: &Settings) -> Option<String> {
        let limit = Duration::from_secs(settings.follow_up_minutes * 60);
        self.conversations.get(brain).filter(|(_, at)| at.elapsed() < limit).map(|(id, _)| id.clone())
    }

    fn is_current(&self, process_id: u32) -> bool {
        self.running.as_ref().is_some_and(|running| running.process_id == process_id)
    }

    fn end_running(&mut self) {
        self.sent = 0;
        if let Some(running) = self.running.take() {
            drop(running.input);
            process::kill_tree(running.process_id);
        }
    }
}

// Starts an AI that stays open before the first request, so that one is quick. Cheap to call often.
pub fn warm(app: &AppHandle) {
    let settings = settings::load();
    let mut work = work(app);
    let brain = work.chosen_brain(&settings);
    if work.running.is_none() && launch::stays_open(&brain) {
        // A failure shows up again, with its message, on the first request.
        let _ = start(app, &mut work, &settings, &brain, "");
    }
}

pub fn ask(app: AppHandle, prompt: String) {
    work(&app).waiting.push_back(prompt);
    send_waiting(&app);
}

// Ends the current work at once. The next request continues the same conversation.
pub fn stop(app: &AppHandle) {
    let mut work = work(app);
    work.waiting.clear();
    work.end_running();
}

// Ends the process when the Aya session closes, or when new settings need a fresh start.
pub fn end_if_idle(app: &AppHandle) {
    let mut work = work(app);
    if work.waiting.is_empty() {
        work.end_running();
    }
}

// The user picked an AI by hand: forget which ones were at their limit.
pub fn choose_again(app: &AppHandle) {
    work(app).limited.clear();
}

fn send_waiting(app: &AppHandle) {
    let settings = settings::load();
    let failure = {
        let mut work = work(app);
        try_sending(app, &mut work, &settings).err()
    };
    if let Some(message) = failure {
        finish(app, message, true);
    }
}

fn try_sending(app: &AppHandle, work: &mut Work, settings: &Settings) -> Result<(), String> {
    let brain = work.chosen_brain(settings);
    if work.sent == 0 && work.running.as_ref().is_some_and(|running| running.brain != brain) {
        work.end_running();
    }
    let Some(oldest) = work.waiting.front().cloned() else { return Ok(()) };
    if work.running.is_none() {
        start(app, work, settings, &brain, &oldest)?;
        if !launch::stays_open(&brain) {
            work.sent = 1;
        }
    }
    let unsent: Vec<String> = work.waiting.iter().skip(work.sent).cloned().collect();
    let Some(running) = work.running.as_mut().filter(|running| launch::stays_open(&running.brain)) else { return Ok(()) };
    for prompt in unsent {
        let line = launch::request_line(&running.brain, settings, &prompt);
        let input = running.input.as_mut().ok_or("The AI has no input.")?;
        if writeln!(input, "{line}").and_then(|_| input.flush()).is_err() {
            work.end_running();
            return Err(format!("{} is not running. Try again.", catalog::name(settings, &brain)));
        }
        work.sent += 1;
    }
    Ok(())
}

fn start(app: &AppHandle, work: &mut Work, settings: &Settings, brain: &str, prompt: &str) -> Result<(), String> {
    let conversation = work.recent_conversation(brain, settings);
    let mut prepared = launch::prepare(app, settings, brain, conversation.as_deref(), prompt)?;
    let name = catalog::name(settings, brain);
    let mut child = process::hidden(&mut prepared.command).spawn().map_err(|error| format!("Could not start {name}: {error}"))?;
    let mut input = child.stdin.take().ok_or("The AI has no input.")?;
    let _ = input.write_all(prepared.first_input.as_bytes()).and_then(|_| input.flush());
    work.sent = 0;
    work.running = Some(Running {
        brain: brain.to_string(),
        process_id: child.id(),
        // Closing the input tells the once-per-request AIs that the request is complete.
        input: launch::stays_open(brain).then_some(input),
        last_text: String::new(),
    });
    let app = app.clone();
    let brain = brain.to_string();
    thread::spawn(move || follow(app, child, brain, name));
    Ok(())
}

// Reads what the AI says until it ends.
fn follow(app: AppHandle, mut child: Child, brain: String, name: String) {
    let process_id = child.id();
    let errors = child.stderr.take();
    let error_reader = thread::spawn(move || {
        let mut text = Vec::new();
        if let Some(mut errors) = errors {
            let _ = errors.read_to_end(&mut text);
        }
        String::from_utf8_lossy(&text).into_owned()
    });
    let mut answered = false;
    if let Some(output) = child.stdout.take() {
        for line in BufReader::new(output).lines().map_while(Result::ok) {
            let Ok(line) = serde_json::from_str::<Value>(&line) else { continue };
            for event in events::read(&brain, &line) {
                if !work(&app).is_current(process_id) {
                    break;
                }
                let is_answer = matches!(event, BrainEvent::Answer { .. });
                if is_answer && answered && !launch::stays_open(&brain) {
                    continue;
                }
                answered |= is_answer;
                handle(&app, &brain, event);
            }
        }
    }
    let _ = child.wait();
    let has_unanswered = {
        let mut work = work(&app);
        // A stop or a switch already removed this process: nothing more to say.
        if !work.is_current(process_id) {
            return;
        }
        work.running = None;
        let unanswered = work.sent > 0;
        work.sent = 0;
        unanswered
    };
    if has_unanswered {
        let errors = error_reader.join().unwrap_or_default();
        let last_line = errors.lines().rev().find(|line| !line.trim().is_empty()).unwrap_or("").trim().to_string();
        let text = if last_line.is_empty() { format!("{name} stopped.") } else { format!("{name} stopped: {last_line}") };
        finish_for(&app, &brain, text, true);
    } else {
        send_waiting(&app);
    }
}

fn handle(app: &AppHandle, brain: &str, event: BrainEvent) {
    match event {
        BrainEvent::Conversation(id) => {
            work(app).conversations.insert(brain.to_string(), (id, Instant::now()));
        }
        BrainEvent::Tool(name) => emit(app, json!({ "kind": "tool", "name": name })),
        BrainEvent::Text(text) => {
            if let Some(running) = work(app).running.as_mut() {
                running.last_text = text.clone();
            }
            emit(app, json!({ "kind": "text", "text": text }));
        }
        BrainEvent::Answer { text, failed } => {
            let last_text = work(app).running.as_mut().map(|running| std::mem::take(&mut running.last_text)).unwrap_or_default();
            finish_for(app, brain, if text.is_empty() { last_text } else { text }, failed);
        }
    }
}

fn finish_for(app: &AppHandle, brain: &str, text: String, failed: bool) {
    let settings = settings::load();
    if failed && settings.switch_on_limit && events::is_usage_limit(&text) && switch(app, &settings, brain) {
        send_waiting(app);
        return;
    }
    finish(app, text, failed);
}

// Hands the unanswered requests to the next AI. False when there is none left.
fn switch(app: &AppHandle, settings: &Settings, brain: &str) -> bool {
    let next = {
        let mut work = work(app);
        work.limited.retain(|(limited, _)| limited != brain);
        work.limited.push((brain.to_string(), Instant::now()));
        let limited: Vec<String> = work.limited.iter().map(|(brain, _)| brain.clone()).collect();
        let Some(next) = catalog::next(settings, &limited) else { return false };
        work.end_running();
        next
    };
    emit(app, json!({ "kind": "switched", "brain": next, "name": catalog::name(settings, &next) }));
    true
}

fn finish(app: &AppHandle, text: String, failed: bool) {
    {
        let mut work = work(app);
        work.waiting.pop_front();
        work.sent = work.sent.saturating_sub(1);
    }
    let text = if text.is_empty() { "Done.".to_string() } else { text };
    emit(app, json!({ "kind": "result", "text": text, "error": failed }));
}

fn emit(app: &AppHandle, event: Value) {
    log::write("brain", &event.to_string());
    let _ = app.emit("brain-event", event);
}
