# Aya

A small island at the top of the screen that controls Windows apps by voice or text, without
screenshots. It drives the pc-control host (`control/`), which reads apps through
UI Automation, and uses the AI you choose: Claude, Codex, OpenCode, Antigravity or an API.

- Right Ctrl twice: open Aya and talk hands-free (each short pause sends), or close her.
- Quiet for 8 seconds (`idleAfterSeconds`): she rests with the microphone closed. Right Ctrl once: listen again.
- Right Ctrl held: push-to-talk, sent as one request on release.
- Esc twice or the stop button: stop. Using the mouse or keyboard makes her wait, not stop.
- Tray icon: type, talk, stop, start with Windows, settings, quit.
- Settings: `%APPDATA%\Aya\settings.json` (brain, model, effort, work folder, voice, and more).

Listens on `127.0.0.1:10170` for the host: `start`, `step`, `approval`, `done` in; `stop`, `approve`,
`deny` out. Voice runs in `voice/`.

## Run

    cd src-tauri
    cargo build
    target\debug\aya.exe

## Installer

    .\build-installer.ps1

## Credit

The island idea comes from [Coucou](https://github.com/Louis-CFM/coucou) by Louis Raillé
(MIT, see `LICENSE-coucou-MIT`). Aya's own icon (the orb, `src-tauri/icons/aya-icon.svg`) replaced
the Coucou icon on 2026-12-20; regenerate the sizes with `cargo tauri icon icons/aya-icon.svg`.
Speech uses [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) with NVIDIA NeMo and
Kokoro models (Kokoro is an optional download; see each model's licence).
