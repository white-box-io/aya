// The island window: transparent, always on top and never stealing focus except while the user
// types into it. It keeps one fixed size, so nothing jumps; a window region cut to the content
// lets clicks beside Aya reach the windows below.

use std::ptr::null_mut;
use std::sync::Mutex;

use tauri::{Monitor, WebviewWindow};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, RECT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{CreateRectRgn, SetWindowRgn};
use windows_sys::Win32::UI::Shell::{DefSubclassProc, SetWindowSubclass};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    GetWindowLongPtrW, SetWindowLongPtrW, SetWindowPos, ShowWindow, GWL_EXSTYLE, HWND_TOPMOST, SWP_NOACTIVATE,
    SWP_NOMOVE, SWP_NOSIZE, SWP_NOZORDER, SW_HIDE, SW_SHOWNOACTIVATE, WM_NCACTIVATE, WM_NCPAINT, WS_EX_NOACTIVATE,
    WS_EX_TOOLWINDOW,
};

use crate::backdrop;
use crate::glass::{self, Glass};

const TOP_GAP: f64 = 10.0;
const WINDOW_WIDTH: f64 = 420.0;
const WINDOW_HEIGHT: f64 = 480.0;

/// What the page shows now, in CSS pixels.
#[derive(Clone, Copy)]
struct Content {
    width: f64,
    height: f64,
    glass: Option<Glass>,
}

static CONTENT: Mutex<Content> = Mutex::new(Content { width: 220.0, height: 130.0, glass: None });

/// Aya's window on the screen under the mouse, in physical pixels.
struct Spot {
    left: i32,
    top: i32,
    width: i32,
    height: i32,
    scale: f64,
}

impl Spot {
    fn content_box(&self, content: &Content) -> RECT {
        let width = (content.width * self.scale).round() as i32;
        let left = (self.width - width) / 2;
        RECT { left, top: 0, right: left + width, bottom: (content.height * self.scale).round() as i32 }
    }
}

fn native_handle(window: &WebviewWindow) -> Option<HWND> {
    window.hwnd().ok().map(|handle| handle.0 as HWND)
}

pub fn prepare(window: &WebviewWindow) {
    set_no_activate(window, true);
    if let Some(handle) = native_handle(window) {
        unsafe {
            let style = GetWindowLongPtrW(handle, GWL_EXSTYLE);
            SetWindowLongPtrW(handle, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW as isize);
        }
        never_paint_title_bar(handle);
    }
    place(window);
}

// The window library keeps an invisible title bar. In a window cut to a region, Windows paints it as
// a pale box the moment Aya is clicked, so the messages that paint it stop here.
fn never_paint_title_bar(handle: HWND) {
    unsafe { SetWindowSubclass(handle, Some(without_title_bar), 1, 0) };
}

unsafe extern "system" fn without_title_bar(
    handle: HWND,
    message: u32,
    wparam: WPARAM,
    lparam: LPARAM,
    _id: usize,
    _data: usize,
) -> LRESULT {
    // Sent by old Windows theming to draw the caption; they have no public names.
    const DRAW_CAPTION: u32 = 0xAE;
    const DRAW_FRAME: u32 = 0xAF;
    const DO_NOT_REPAINT: LPARAM = -1;
    match message {
        WM_NCPAINT | DRAW_CAPTION | DRAW_FRAME => 0,
        WM_NCACTIVATE => DefSubclassProc(handle, message, wparam, DO_NOT_REPAINT),
        _ => DefSubclassProc(handle, message, wparam, lparam),
    }
}

fn set_no_activate(window: &WebviewWindow, no_activate: bool) {
    let Some(handle) = native_handle(window) else { return };
    unsafe {
        let style = GetWindowLongPtrW(handle, GWL_EXSTYLE);
        let flag = WS_EX_NOACTIVATE as isize;
        let next = if no_activate { style | flag } else { style & !flag };
        SetWindowLongPtrW(handle, GWL_EXSTYLE, next);
    }
}

// Aya always lives on the main screen. Following the mouse made her jump between screens.
fn home_monitor(window: &WebviewWindow) -> Option<Monitor> {
    window.primary_monitor().ok().flatten()
}

fn spot(window: &WebviewWindow) -> Option<Spot> {
    let monitor = home_monitor(window)?;
    let scale = monitor.scale_factor();
    let physical = |value: f64| (value * scale).round() as i32;
    let width = physical(WINDOW_WIDTH);
    Some(Spot {
        left: monitor.position().x + (monitor.size().width as i32 - width) / 2,
        top: monitor.position().y + physical(TOP_GAP),
        width,
        height: physical(WINDOW_HEIGHT),
        scale,
    })
}

fn place(window: &WebviewWindow) {
    let (Some(spot), Some(handle)) = (spot(window), native_handle(window)) else { return };
    let content = *CONTENT.lock().unwrap();
    let shown = spot.content_box(&content);
    unsafe {
        SetWindowPos(handle, null_mut(), spot.left, spot.top, spot.width, spot.height, SWP_NOACTIVATE | SWP_NOZORDER);
        // Windows owns the region after this call.
        SetWindowRgn(handle, CreateRectRgn(shown.left, shown.top, shown.right, shown.bottom), 1);
    }
    if !window.is_visible().unwrap_or(false) {
        return;
    }
    match content.glass {
        Some(pill) => glass::place(handle, pill, spot.left + spot.width / 2, spot.top, spot.scale),
        None => glass::leave(),
    }
}

pub fn show(window: &WebviewWindow) {
    if window.is_visible().unwrap_or(false) {
        return;
    }
    place(window);
    let Some(handle) = native_handle(window) else { return };
    unsafe {
        ShowWindow(handle, SW_SHOWNOACTIVATE);
        // Above other always-on-top windows too, not only normal ones.
        SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE);
    }
}

pub fn hide(window: &WebviewWindow) {
    glass::hide();
    set_no_activate(window, true);
    // `show` uses ShowWindow directly, so the library thinks Aya is hidden and its own hide does nothing.
    if let Some(handle) = native_handle(window) {
        unsafe { ShowWindow(handle, SW_HIDE) };
    }
}

pub fn fit(window: &WebviewWindow, width: f64, height: f64, glass: Option<Glass>) {
    *CONTENT.lock().unwrap() =
        Content { width: width.clamp(120.0, WINDOW_WIDTH), height: height.clamp(80.0, WINDOW_HEIGHT), glass };
    place(window);
}

pub fn backdrop_is_dark(window: &WebviewWindow) -> bool {
    let Some(spot) = spot(window) else { return false };
    let shown = spot.content_box(&CONTENT.lock().unwrap());
    backdrop::is_dark(RECT {
        left: spot.left + shown.left,
        top: spot.top,
        right: spot.left + shown.right,
        bottom: spot.top + shown.bottom,
    })
}

pub fn set_typing(window: &WebviewWindow, typing: bool) {
    set_no_activate(window, !typing);
    if typing {
        let _ = window.set_focus();
    }
}
