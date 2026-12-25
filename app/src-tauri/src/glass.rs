// Aya's glass pill: blur, tint, rim and shadow, drawn by Windows composition in its own window
// directly below the page, which only draws the text. A web page cannot blur other windows, and
// keeping the whole body here lets it move on springs without ever drifting from the page.

use std::cell::RefCell;
use std::ffi::c_void;
use std::ptr::{null, null_mut};

use serde::Deserialize;
use windows::core::{Interface, Result, HSTRING};
use windows::Foundation::{PropertyValue, TimeSpan};
use windows::System::DispatcherQueueController;
use windows::Win32::System::WinRT::Composition::ICompositorDesktopInterop;
use windows::Win32::System::WinRT::{
    CreateDispatcherQueueController, DispatcherQueueOptions, DQTAT_COM_NONE, DQTYPE_THREAD_CURRENT,
};
use windows::UI::Composition::Desktop::DesktopWindowTarget;
use windows::UI::Composition::{CompositionPropertySet, Compositor, ContainerVisual};
use windows_numerics::Vector3;
use windows_sys::core::w;
use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::System::LibraryLoader::{GetModuleHandleW, GetProcAddress};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, IsWindowVisible, RegisterClassW, SetWindowPos, ShowWindow, SWP_NOACTIVATE,
    SWP_SHOWWINDOW, SW_HIDE, WNDCLASSW, WS_EX_LAYERED, WS_EX_NOACTIVATE, WS_EX_NOREDIRECTIONBITMAP,
    WS_EX_TOOLWINDOW, WS_EX_TOPMOST, WS_EX_TRANSPARENT, WS_POPUP,
};

use crate::glass_look::{self, CANVAS_HEIGHT, CANVAS_WIDTH, PILL_TOP};

/// The pill the page wants, in CSS pixels. `y` is its distance from the top of Aya's window.
#[derive(Clone, Copy, Deserialize)]
pub struct Glass {
    pub y: f64,
    pub width: f64,
    pub height: f64,
    pub radius: f64,
    pub dark: bool,
    /// The user asked Windows for less motion.
    pub still: bool,
}

const DROP_SIZE: f32 = 36.0;
const SPRING_DAMPING: f32 = 0.55;
const SPRING_PERIOD_MS: i64 = 55;
const FADE_MS: i64 = 160;

struct GlassWindow {
    handle: HWND,
    compositor: Compositor,
    motion: CompositionPropertySet,
    root: ContainerVisual,
    light: ContainerVisual,
    dark: ContainerVisual,
    _target: DesktopWindowTarget,
    _queue: Option<DispatcherQueueController>,
}

// Only the main thread touches the glass: setup and Tauri's plain commands both run there.
thread_local! {
    static GLASS: RefCell<Option<GlassWindow>> = const { RefCell::new(None) };
}

pub fn create() {
    match build() {
        Ok(glass) => GLASS.with(|slot| *slot.borrow_mut() = Some(glass)),
        Err(error) => crate::log::write("glass", &format!("no glass: {error}")),
    }
}

pub fn is_ready() -> bool {
    GLASS.with(|slot| slot.borrow().is_some())
}

pub fn hide() {
    with_glass(|glass| {
        unsafe { ShowWindow(glass.handle, SW_HIDE) };
        Ok(())
    });
}

// The pill shrinks back to a drop and fades; `hide` follows once the page has faded too.
pub fn leave() {
    with_glass(|glass| {
        glass.fade(&glass.root, 0.0)?;
        glass.spring("width", DROP_SIZE)?;
        glass.spring("height", DROP_SIZE)
    });
}

// `centre` and `top` place Aya's window on the screen, in physical pixels.
pub fn place(aya_window: HWND, pill: Glass, centre: i32, top: i32, scale: f64) {
    with_glass(|glass| {
        let physical = |value: f64| (value * scale).round() as i32;
        let width = physical(CANVAS_WIDTH as f64);
        let appearing = unsafe { IsWindowVisible(glass.handle) } == 0;
        glass.root.SetScale(Vector3 { X: scale as f32, Y: scale as f32, Z: 1.0 })?;
        let (light, dark) = if pill.dark { (0.0, 1.0) } else { (1.0, 0.0) };
        if appearing {
            glass.set("width", DROP_SIZE)?;
            glass.set("height", DROP_SIZE)?;
            set_opacity(&glass.light, light)?;
            set_opacity(&glass.dark, dark)?;
            set_opacity(&glass.root, 0.0)?;
        } else {
            glass.fade(&glass.light, light)?;
            glass.fade(&glass.dark, dark)?;
        }
        glass.set("radius", pill.radius as f32)?;
        glass.fade(&glass.root, 1.0)?;
        if pill.still {
            glass.set("width", pill.width as f32)?;
            glass.set("height", pill.height as f32)?;
        } else {
            glass.spring("width", pill.width as f32)?;
            glass.spring("height", pill.height as f32)?;
        }
        unsafe {
            SetWindowPos(
                glass.handle,
                aya_window,
                centre - width / 2,
                top + physical(pill.y - PILL_TOP as f64),
                width,
                physical(CANVAS_HEIGHT as f64),
                SWP_NOACTIVATE | SWP_SHOWWINDOW,
            );
        }
        Ok(())
    });
}

fn with_glass(action: impl FnOnce(&GlassWindow) -> Result<()>) {
    GLASS.with(|slot| {
        if let Some(Err(error)) = slot.borrow().as_ref().map(action) {
            crate::log::write("glass", &error.to_string());
        }
    });
}

impl GlassWindow {
    fn set(&self, name: &str, value: f32) -> Result<()> {
        self.motion.StopAnimation(&HSTRING::from(name))?;
        self.motion.InsertScalar(&HSTRING::from(name), value)
    }

    fn spring(&self, name: &str, value: f32) -> Result<()> {
        let spring = self.compositor.CreateSpringScalarAnimation()?;
        spring.SetDampingRatio(SPRING_DAMPING)?;
        spring.SetPeriod(milliseconds(SPRING_PERIOD_MS))?;
        spring.SetFinalValue(&PropertyValue::CreateSingle(value)?.cast::<windows::Foundation::IReference<f32>>()?)?;
        self.motion.StartAnimation(&HSTRING::from(name), &spring)
    }

    fn fade(&self, visual: &ContainerVisual, opacity: f32) -> Result<()> {
        let fade = self.compositor.CreateScalarKeyFrameAnimation()?;
        fade.InsertKeyFrame(1.0, opacity)?;
        fade.SetDuration(milliseconds(FADE_MS))?;
        visual.StartAnimation(&HSTRING::from("Opacity"), &fade)
    }
}

fn set_opacity(visual: &ContainerVisual, opacity: f32) -> Result<()> {
    visual.StopAnimation(&HSTRING::from("Opacity"))?;
    visual.SetOpacity(opacity)
}

fn milliseconds(count: i64) -> TimeSpan {
    TimeSpan { Duration: count * 10_000 }
}

fn build() -> Result<GlassWindow> {
    let queue = unsafe {
        CreateDispatcherQueueController(DispatcherQueueOptions {
            dwSize: std::mem::size_of::<DispatcherQueueOptions>() as u32,
            threadType: DQTYPE_THREAD_CURRENT,
            apartmentType: DQTAT_COM_NONE,
        })
    }
    .ok();
    let handle = create_window();
    allow_backdrop(handle);

    let compositor = Compositor::new()?;
    let interop: ICompositorDesktopInterop = compositor.cast()?;
    let target = unsafe { interop.CreateDesktopWindowTarget(windows::Win32::Foundation::HWND(handle), false)? };

    let motion = compositor.CreatePropertySet()?;
    for name in ["width", "height", "radius"] {
        motion.InsertScalar(&HSTRING::from(name), DROP_SIZE)?;
    }
    let root = compositor.CreateContainerVisual()?;
    let light = glass_look::build(&compositor, &motion, &glass_look::LIGHT)?;
    let dark = glass_look::build(&compositor, &motion, &glass_look::DARK)?;
    root.Children()?.InsertAtTop(&light)?;
    root.Children()?.InsertAtTop(&dark)?;
    target.SetRoot(&root)?;
    Ok(GlassWindow { handle, compositor, motion, root, light, dark, _target: target, _queue: queue })
}

fn create_window() -> HWND {
    unsafe {
        let instance = GetModuleHandleW(null());
        let class_name = w!("AyaGlass");
        let mut class: WNDCLASSW = std::mem::zeroed();
        class.lpfnWndProc = Some(DefWindowProcW);
        class.hInstance = instance;
        class.lpszClassName = class_name;
        RegisterClassW(&class);
        // Layered and transparent together let every click fall through to the window below.
        let style = WS_EX_TOOLWINDOW
            | WS_EX_NOACTIVATE
            | WS_EX_TOPMOST
            | WS_EX_LAYERED
            | WS_EX_TRANSPARENT
            | WS_EX_NOREDIRECTIONBITMAP;
        CreateWindowExW(
            style,
            class_name,
            w!(""),
            WS_POPUP,
            0,
            0,
            10,
            10,
            null_mut(),
            null_mut(),
            instance,
            null(),
        )
    }
}

#[repr(C)]
struct AccentPolicy {
    state: u32,
    flags: u32,
    tint: u32,
    animation: u32,
}

#[repr(C)]
struct CompositionAttribute {
    attribute: u32,
    data: *mut c_void,
    size: usize,
}

const ACCENT_POLICY_ATTRIBUTE: u32 = 19;
const HOST_BACKDROP: u32 = 5;

// Desktop windows see an empty backdrop until this undocumented Windows setting allows it.
fn allow_backdrop(window: HWND) {
    type SetCompositionAttribute = unsafe extern "system" fn(HWND, *mut CompositionAttribute) -> i32;
    unsafe {
        let user32 = GetModuleHandleW(w!("user32.dll"));
        let Some(address) = GetProcAddress(user32, c"SetWindowCompositionAttribute".as_ptr().cast()) else { return };
        let set_attribute: SetCompositionAttribute = std::mem::transmute(address);
        let mut policy = AccentPolicy { state: HOST_BACKDROP, flags: 0, tint: 0, animation: 0 };
        let mut attribute = CompositionAttribute {
            attribute: ACCENT_POLICY_ATTRIBUTE,
            data: (&mut policy as *mut AccentPolicy).cast(),
            size: std::mem::size_of::<AccentPolicy>(),
        };
        set_attribute(window, &mut attribute);
    }
}
