// The titles of the user's open windows, front one first. Sent with each request, so the AI can act at
// once instead of spending a round trip on asking what is open.

use windows_sys::core::BOOL;
use windows_sys::Win32::Foundation::{HWND, LPARAM};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    EnumWindows, GetWindow, GetWindowLongW, GetWindowTextW, GetWindowThreadProcessId, IsIconic, IsWindowVisible,
    GWL_EXSTYLE, GW_OWNER, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW,
};

const MOST_WINDOWS: usize = 12;
const LONGEST_TITLE: usize = 120;

pub fn titles() -> Vec<String> {
    let mut titles: Vec<String> = Vec::new();
    unsafe { EnumWindows(Some(visit), &mut titles as *mut Vec<String> as LPARAM) };
    titles
}

unsafe extern "system" fn visit(window: HWND, data: LPARAM) -> BOOL {
    let titles = &mut *(data as *mut Vec<String>);
    if is_app_window(window) {
        let title = title_of(window);
        if !title.is_empty() && title != "Program Manager" {
            titles.push(if IsIconic(window) != 0 { format!("{title} (minimized)") } else { title });
        }
    }
    (titles.len() < MOST_WINDOWS) as BOOL
}

unsafe fn is_app_window(window: HWND) -> bool {
    let mut program = 0;
    GetWindowThreadProcessId(window, &mut program);
    let style = GetWindowLongW(window, GWL_EXSTYLE) as u32;
    IsWindowVisible(window) != 0
        && GetWindow(window, GW_OWNER).is_null()
        && style & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) == 0
        && program != std::process::id()
}

unsafe fn title_of(window: HWND) -> String {
    let mut letters = [0u16; 300];
    let length = GetWindowTextW(window, letters.as_mut_ptr(), letters.len() as i32).max(0) as usize;
    String::from_utf16_lossy(&letters[..length]).replace(['\r', '\n'], " ").chars().take(LONGEST_TITLE).collect()
}
