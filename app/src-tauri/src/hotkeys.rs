// Global keys and mouse, read with low-level hooks so nothing is registered or swallowed:
// - Right Ctrl tapped twice: open Aya and start listening, or close her.
// - Right Ctrl tapped once: listen again after she went idle.
// - Right Ctrl held: push-to-talk, sent as one request on release.
// - Esc pressed twice: stop.
// - Real mouse movement during a run: the user takes control back.
// Input sent by Aya itself is marked as injected and ignored.

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Mutex, OnceLock};
use std::thread;
use std::time::{Duration, Instant};

use windows_sys::Win32::Foundation::{LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{VK_ESCAPE, VK_RCONTROL};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    CallNextHookEx, GetMessageW, SetWindowsHookExW, HC_ACTION, KBDLLHOOKSTRUCT, LLKHF_INJECTED, LLMHF_INJECTED,
    MSG, MSLLHOOKSTRUCT, WH_KEYBOARD_LL, WH_MOUSE_LL, WM_KEYDOWN, WM_KEYUP, WM_MOUSEMOVE, WM_SYSKEYDOWN,
    WM_SYSKEYUP,
};

const DOUBLE_TAP_WINDOW: Duration = Duration::from_millis(400);
const LONGEST_TAP: Duration = Duration::from_millis(350);
// Held this long (with no other key) it is push-to-talk, not a tap or a Ctrl shortcut.
const HOLD_TO_TALK: Duration = Duration::from_millis(250);
// A deliberate move, not a nudge of the desk: 140 px from where the mouse was when watching began,
// and only after a short grace period so the click that started the run does not count.
const TAKE_OVER_DISTANCE: i32 = 140;
const TAKE_OVER_GRACE: Duration = Duration::from_millis(1200);

#[derive(Debug, PartialEq)]
pub enum Hotkey {
    Talk,
    Tap,
    HoldStart,
    HoldEnd,
    Stop,
    MouseTakeOver,
}

impl Hotkey {
    pub fn name(&self) -> &'static str {
        match self {
            Hotkey::Talk => "talk",
            Hotkey::Tap => "tap",
            Hotkey::HoldStart => "hold",
            Hotkey::HoldEnd => "release",
            Hotkey::Stop => "stop",
            Hotkey::MouseTakeOver => "mouse",
        }
    }
}

struct KeyState {
    right_control_down_at: Option<Instant>,
    other_key_while_held: bool,
    holding_to_talk: bool,
    last_right_control_tap: Option<Instant>,
    last_escape: Option<Instant>,
    escape_held: bool,
    mouse_anchor: Option<(i32, i32)>,
    watching_since: Option<Instant>,
}

static STATE: Mutex<KeyState> = Mutex::new(KeyState {
    right_control_down_at: None,
    other_key_while_held: false,
    holding_to_talk: false,
    last_right_control_tap: None,
    last_escape: None,
    escape_held: false,
    mouse_anchor: None,
    watching_since: None,
});
static WATCHING_MOUSE: AtomicBool = AtomicBool::new(false);
static SINK: OnceLock<Box<dyn Fn(Hotkey) + Send + Sync>> = OnceLock::new();

pub fn start(sink: impl Fn(Hotkey) + Send + Sync + 'static) {
    let _ = SINK.set(Box::new(sink));
    thread::spawn(|| unsafe {
        SetWindowsHookExW(WH_KEYBOARD_LL, Some(keyboard_hook), std::ptr::null_mut(), 0);
        SetWindowsHookExW(WH_MOUSE_LL, Some(mouse_hook), std::ptr::null_mut(), 0);
        let mut message: MSG = std::mem::zeroed();
        while GetMessageW(&mut message, std::ptr::null_mut(), 0, 0) > 0 {}
    });
}

pub fn watch_mouse(on: bool) {
    let mut state = STATE.lock().unwrap();
    if on && WATCHING_MOUSE.load(Ordering::SeqCst) {
        return;
    }
    state.mouse_anchor = None;
    state.watching_since = on.then(Instant::now);
    WATCHING_MOUSE.store(on, Ordering::SeqCst);
}

fn fire(hotkey: Hotkey) {
    if let Some(sink) = SINK.get() {
        sink(hotkey);
    }
}

unsafe extern "system" fn keyboard_hook(code: i32, message: WPARAM, data: LPARAM) -> LRESULT {
    if code == HC_ACTION as i32 {
        let key = &*(data as *const KBDLLHOOKSTRUCT);
        if key.flags & LLKHF_INJECTED == 0 {
            let message = message as u32;
            let is_down = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
            let is_up = message == WM_KEYUP || message == WM_SYSKEYUP;
            if let Some(hotkey) = on_key(key.vkCode as u16, is_down, is_up) {
                fire(hotkey);
            }
        }
    }
    CallNextHookEx(std::ptr::null_mut(), code, message, data)
}

// The hook must return fast, so the "still held?" check runs on its own short-lived thread.
fn start_hold_timer(pressed_at: Instant) {
    thread::spawn(move || {
        thread::sleep(HOLD_TO_TALK);
        let mut state = STATE.lock().unwrap();
        let same_press = state.right_control_down_at == Some(pressed_at);
        if same_press && !state.other_key_while_held && !state.holding_to_talk {
            state.holding_to_talk = true;
            drop(state);
            fire(Hotkey::HoldStart);
        }
    });
}

fn on_key(virtual_key: u16, is_down: bool, is_up: bool) -> Option<Hotkey> {
    let mut state = STATE.lock().unwrap();
    let now = Instant::now();
    if virtual_key == VK_RCONTROL {
        if is_down && state.right_control_down_at.is_none() {
            state.right_control_down_at = Some(now);
            state.other_key_while_held = false;
            start_hold_timer(now);
        } else if is_up {
            let pressed_at = state.right_control_down_at.take();
            if state.holding_to_talk {
                state.holding_to_talk = false;
                state.last_right_control_tap = None;
                return Some(Hotkey::HoldEnd);
            }
            let was_tap = !state.other_key_while_held
                && pressed_at.is_some_and(|pressed| now - pressed <= LONGEST_TAP);
            if !was_tap {
                state.last_right_control_tap = None;
                return None;
            }
            let is_second_tap = state
                .last_right_control_tap
                .is_some_and(|last| now - last <= DOUBLE_TAP_WINDOW);
            state.last_right_control_tap = if is_second_tap { None } else { Some(now) };
            return Some(if is_second_tap { Hotkey::Talk } else { Hotkey::Tap });
        }
        return None;
    }
    if is_down {
        state.other_key_while_held = true;
        state.last_right_control_tap = None;
    }
    if virtual_key == VK_ESCAPE {
        if is_up {
            state.escape_held = false;
            return None;
        }
        if is_down && !state.escape_held {
            state.escape_held = true;
            let is_second = state.last_escape.is_some_and(|last| now - last <= DOUBLE_TAP_WINDOW);
            state.last_escape = if is_second { None } else { Some(now) };
            if is_second {
                return Some(Hotkey::Stop);
            }
        }
    }
    None
}

unsafe extern "system" fn mouse_hook(code: i32, message: WPARAM, data: LPARAM) -> LRESULT {
    if code == HC_ACTION as i32 && message as u32 == WM_MOUSEMOVE && WATCHING_MOUSE.load(Ordering::Relaxed) {
        let mouse = &*(data as *const MSLLHOOKSTRUCT);
        if mouse.flags & LLMHF_INJECTED == 0 && moved_far(mouse.pt.x, mouse.pt.y) {
            WATCHING_MOUSE.store(false, Ordering::SeqCst);
            fire(Hotkey::MouseTakeOver);
        }
    }
    CallNextHookEx(std::ptr::null_mut(), code, message, data)
}

fn moved_far(x: i32, y: i32) -> bool {
    let mut state = STATE.lock().unwrap();
    let in_grace = state.watching_since.is_some_and(|since| since.elapsed() < TAKE_OVER_GRACE);
    if in_grace {
        state.mouse_anchor = Some((x, y));
        return false;
    }
    match state.mouse_anchor {
        None => {
            state.mouse_anchor = Some((x, y));
            false
        }
        Some((anchor_x, anchor_y)) => (x - anchor_x).abs() + (y - anchor_y).abs() > TAKE_OVER_DISTANCE,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const LETTER_C: u16 = 0x43;

    #[test]
    fn taps_and_shortcuts() {
        let press = || on_key(VK_RCONTROL, true, false);
        let lift = || on_key(VK_RCONTROL, false, true);

        press();
        assert_eq!(lift(), Some(Hotkey::Tap));
        press();
        assert_eq!(lift(), Some(Hotkey::Talk));

        press();
        on_key(LETTER_C, true, false);
        on_key(LETTER_C, false, true);
        assert_eq!(lift(), None, "Ctrl+C is not a tap");
    }
}
