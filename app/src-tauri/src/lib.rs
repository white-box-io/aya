// Aya: a small island at the top of the screen that listens, thinks and drives Windows apps
// through the pc-control host. The island idea comes from Coucou (MIT, Louis Raillé).

mod autostart;
mod backdrop;
mod brain;
mod connect;
mod credentials;
mod glass;
mod glass_look;
mod glass_tint;
mod guide;
mod hotkeys;
mod host_link;
mod log;
mod paths;
mod personality;
mod process;
mod settings;
mod settings_window;
mod tray;
mod voice;
mod window;

use tauri::{AppHandle, Emitter, Manager, WebviewWindow};

#[tauri::command]
fn show_aya(window: WebviewWindow) {
    window::show(&window);
}

#[tauri::command]
fn backdrop_is_dark(window: WebviewWindow) -> bool {
    window::backdrop_is_dark(&window)
}

#[tauri::command]
fn hide_aya(window: WebviewWindow) {
    window::hide(&window);
}

#[tauri::command]
fn fit_aya(window: WebviewWindow, width: f64, height: f64, glass: Option<glass::Glass>) {
    window::fit(&window, width, height, glass);
}

#[tauri::command]
fn glass_ready() -> bool {
    glass::is_ready()
}

#[tauri::command]
fn set_typing(window: WebviewWindow, typing: bool) {
    window::set_typing(&window, typing);
}

#[tauri::command]
fn watch_mouse(on: bool) {
    hotkeys::watch_mouse(on);
}

#[tauri::command]
fn reply_to_host(line: String, app: AppHandle) {
    log::write("to-host", &line);
    host_link::reply(&app, &line);
}

#[tauri::command]
fn voice_send(line: String, app: AppHandle) {
    log::write("to-voice", &line);
    app.state::<voice::Voice>().send(&line);
}

#[tauri::command]
fn brain_ask(prompt: String, app: AppHandle) {
    log::write("ask", &prompt);
    guide::clear(&app);
    brain::ask(app, prompt);
}

#[tauri::command]
fn log_line(text: String) {
    log::write("page", &text);
}

#[tauri::command]
fn brain_warm(app: AppHandle) {
    std::thread::spawn(move || brain::warm(&app));
}

#[tauri::command]
fn brain_end(app: AppHandle) {
    brain::end_if_idle(&app);
}

#[tauri::command]
fn stop_all(app: AppHandle) {
    log::write("stop-all", "");
    guide::clear(&app);
    host_link::reply(&app, "stop");
    brain::stop(&app);
    app.state::<voice::Voice>().send(r#"{"cmd":"hush"}"#);
}

#[tauri::command]
fn aya_settings() -> settings::Settings {
    settings::load()
}

pub fn run() {
    tauri::Builder::default()
        .manage(host_link::HostConnection::default())
        .manage(brain::BrainState::default())
        .manage(guide::Guide::default())
        .invoke_handler(tauri::generate_handler![
            show_aya,
            backdrop_is_dark,
            hide_aya,
            fit_aya,
            glass_ready,
            set_typing,
            watch_mouse,
            reply_to_host,
            voice_send,
            brain_ask,
            brain_warm,
            brain_end,
            stop_all,
            log_line,
            aya_settings,
            settings_window::open_settings,
            settings_window::save_settings,
            settings_window::brain_list,
            settings_window::brain_models,
            settings_window::api_models,
            settings_window::save_key,
            settings_window::delete_key,
            settings_window::connect_info,
            settings_window::new_connect_key,
            settings_window::memory_facts,
            settings_window::forget_fact,
            settings_window::personality_text,
            settings_window::save_personality,
            settings_window::pc_info,
            settings_window::set_autostart,
            settings_window::pick_folder,
            settings_window::open_memory_folder,
            settings_window::open_page
        ])
        .setup(|app| {
            let handle = app.handle().clone();
            if let Some(window) = app.get_webview_window("main") {
                window::prepare(&window);
                glass::create();
            }
            host_link::start(handle.clone());
            app.manage(voice::Voice::start(&handle));
            connect::start(&handle);
            let hotkey_handle = handle.clone();
            hotkeys::start(move |hotkey| {
                log::write("hotkey", hotkey.name());
                let _ = hotkey_handle.emit("hotkey", hotkey.name());
            });
            tray::build(app)?;
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("Aya failed to start")
        .run(|_, event| {
            // Closing the settings window must not end Aya; only Quit does.
            if let tauri::RunEvent::ExitRequested { api, code: None, .. } = event {
                api.prevent_exit();
            }
        });
}
