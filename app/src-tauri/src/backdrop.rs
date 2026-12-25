// How bright the screen is around Aya, so her glass can turn light or dark to match.

use std::ptr::null_mut;

use windows_sys::Win32::Foundation::RECT;
use windows_sys::Win32::Graphics::Gdi::{
    CreateCompatibleBitmap, CreateCompatibleDC, DeleteDC, DeleteObject, GetDC, GetPixel, ReleaseDC, SelectObject,
    SetStretchBltMode, StretchBlt, HALFTONE, SRCCOPY,
};

const STRIP_WIDTH: i32 = 48;
const DARK_BELOW: u32 = 128;

// Looks at a strip on each side of Aya's window, never at Aya herself.
pub fn is_dark(aya: RECT) -> bool {
    let left = average_brightness(aya.left - STRIP_WIDTH, aya.top, STRIP_WIDTH, aya.bottom - aya.top);
    let right = average_brightness(aya.right, aya.top, STRIP_WIDTH, aya.bottom - aya.top);
    (left + right) / 2 < DARK_BELOW
}

fn average_brightness(x: i32, y: i32, width: i32, height: i32) -> u32 {
    unsafe {
        let screen = GetDC(null_mut());
        let memory = CreateCompatibleDC(screen);
        let bitmap = CreateCompatibleBitmap(screen, 1, 1);
        let previous = SelectObject(memory, bitmap);
        SetStretchBltMode(memory, HALFTONE as _);
        StretchBlt(memory, 0, 0, 1, 1, screen, x, y, width, height, SRCCOPY);
        let pixel = GetPixel(memory, 0, 0);
        SelectObject(memory, previous);
        DeleteObject(bitmap);
        DeleteDC(memory);
        ReleaseDC(null_mut(), screen);
        let (red, green, blue) = (pixel & 0xFF, (pixel >> 8) & 0xFF, (pixel >> 16) & 0xFF);
        (red * 213 + green * 715 + blue * 72) / 1000
    }
}
