// Tray icon: type or talk to Aya, stop, start with Windows, open settings, quit.

use tauri::menu::{CheckMenuItem, Menu, MenuItem, PredefinedMenuItem};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::{App, AppHandle, Emitter};

use crate::{autostart, settings_window};

pub fn build(app: &App) -> tauri::Result<()> {
    let type_item = MenuItem::with_id(app, "type", "Type to Aya", true, None::<&str>)?;
    let talk_item = MenuItem::with_id(app, "talk", "Talk to Aya (Right Ctrl twice)", true, None::<&str>)?;
    let stop_item = MenuItem::with_id(app, "stop", "Stop (Esc twice)", true, None::<&str>)?;
    let login_item = CheckMenuItem::with_id(app, "login", "Start with Windows", true, autostart::is_on(), None::<&str>)?;
    let settings_item = MenuItem::with_id(app, "settings", "Settings", true, None::<&str>)?;
    let quit_item = MenuItem::with_id(app, "quit", "Quit Aya", true, None::<&str>)?;
    let menu = Menu::with_items(
        app,
        &[
            &type_item,
            &talk_item,
            &stop_item,
            &PredefinedMenuItem::separator(app)?,
            &login_item,
            &settings_item,
            &PredefinedMenuItem::separator(app)?,
            &quit_item,
        ],
    )?;
    let mut builder = TrayIconBuilder::with_id("aya")
        .tooltip("Aya")
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_menu_event(move |app, event| match event.id.as_ref() {
            "quit" => app.exit(0),
            "settings" => settings_window::open(app),
            "login" => {
                autostart::set(!autostart::is_on());
                let _ = login_item.set_checked(autostart::is_on());
            }
            action => send_to_page(app, action),
        })
        .on_tray_icon_event(|tray, event| {
            if let TrayIconEvent::Click { button: MouseButton::Left, button_state: MouseButtonState::Up, .. } = event {
                send_to_page(tray.app_handle(), "type");
            }
        });
    if let Some(icon) = app.default_window_icon() {
        builder = builder.icon(icon.clone());
    }
    builder.build(app)?;
    Ok(())
}

fn send_to_page(app: &AppHandle, action: &str) {
    let _ = app.emit("tray", action);
}
