#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod files;
mod game;
mod manage;
mod mirror;
mod preflight;
mod process;
mod room;
mod room_check;
mod runs;
mod session;
mod settings;
mod steam;
mod updater;

use game::Game;
use serde::Serialize;
use std::{
    env,
    path::PathBuf,
    sync::atomic::{AtomicU8, Ordering},
    thread,
};
use tauri::{AppHandle, Emitter, Manager, WebviewWindow};

const IDLE: u8 = 0;
const PLAYING: u8 = 1;
const UPDATING: u8 = 2;
const MANAGING: u8 = 3;
static OPERATION: AtomicU8 = AtomicU8::new(IDLE);

struct OperationGuard;

impl OperationGuard {
    fn start(operation: u8) -> Result<Self, u8> {
        OPERATION.compare_exchange(IDLE, operation, Ordering::SeqCst, Ordering::SeqCst)?;
        Ok(Self)
    }
}

impl Drop for OperationGuard {
    fn drop(&mut self) {
        OPERATION.store(IDLE, Ordering::SeqCst);
    }
}

#[cfg(test)]
#[test]
fn launcher_operations_exclude_each_other() {
    let playing = OperationGuard::start(PLAYING).unwrap();
    assert_eq!(OperationGuard::start(UPDATING).err(), Some(PLAYING));
    assert_eq!(manage_files().err().as_deref(), Some("Close the game first."));
    drop(playing);

    let updating = OperationGuard::start(UPDATING).unwrap();
    assert_eq!(OperationGuard::start(PLAYING).err(), Some(UPDATING));
    drop(updating);

    let managing = manage_files().unwrap();
    assert_eq!(OperationGuard::start(PLAYING).err(), Some(MANAGING));
    assert_eq!(OperationGuard::start(UPDATING).err(), Some(MANAGING));
    drop(managing);

    assert!(OperationGuard::start(PLAYING).is_ok());
}

#[derive(Serialize)]
struct GameStatus {
    key: &'static str,
    name: &'static str,
    build: Option<String>,
    tested: bool,
    unity_version: Option<String>,
    issues: Vec<preflight::Issue>,
}

#[derive(Serialize)]
struct SlotStatus {
    id: u8,
    current: Option<Game>,
    room: Option<room::Room>,
    hk_goal_completed: bool,
    ss_goal_completed: bool,
    double_steel_soul: bool,
    steel_soul_defeated: bool,
    steel_soul_defeated_game: Option<String>,
    steel_soul_defeated_scene: Option<String>,
    hk_stats: runs::GameStats,
    ss_stats: runs::GameStats,
    travels: u32,
    epithet: String,
    feats: Vec<runs::Feat>,
    deadliest_area: String,
    favourite_area: String,
    error: Option<String>,
}

#[derive(Serialize)]
struct Status {
    games: Vec<GameStatus>,
    slots: Vec<SlotStatus>,
    steam_running: bool,
    version: &'static str,
}

#[tauri::command(async)]
fn status() -> Result<Status, String> {
    let playing = OPERATION.load(Ordering::SeqCst) == PLAYING;
    let games = Game::ALL.map(|game| match steam::find(game) {
        Some(install) => {
            let tested = install.build == game.tested_build();
            let mut report = preflight::inspect(game, &install);
            if !playing && process::is_running(game.exe()) {
                report.issues.insert(
                    0,
                    preflight::Issue {
                        severity: preflight::Severity::Error,
                        code: "already_running",
                        summary: "already running".into(),
                        detail: format!("{} is already running. Close it before starting a run.", game.name()),
                    },
                );
            }
            GameStatus {
                key: game.key(),
                name: game.name(),
                build: Some(install.build),
                tested,
                unity_version: report.unity_version,
                issues: report.issues,
            }
        }
        None => GameStatus {
            key: game.key(),
            name: game.name(),
            build: None,
            tested: false,
            unity_version: None,
            issues: vec![preflight::Issue {
                severity: preflight::Severity::Error,
                code: "not_installed",
                summary: "not found in Steam".into(),
                detail: format!(
                    "{} was not found in Steam. Install it in Steam, then focus or reopen this window.",
                    game.name()
                ),
            }],
        },
    });
    let mut slots = Vec::new();
    for id in runs::SLOTS {
        let mut errors = Vec::new();
        let dir = runs::dir(id);
        let current = match dir.as_ref().map(|d| runs::load(d)) {
            Ok(Ok(run)) => run.map(|run| run.current),
            Ok(Err(e)) => {
                errors.push(format!("run.json: {e}"));
                None
            }
            Err(e) => {
                errors.push(e.to_string());
                None
            }
        };
        let room = match dir.as_ref().map(|d| room::load(d)) {
            Ok(Ok(room)) => room,
            Ok(Err(e)) => {
                errors.push(format!("ap.json: {e}"));
                None
            }
            Err(e) => {
                if errors.is_empty() {
                    errors.push(e.to_string());
                }
                None
            }
        };
        let goals = dir.as_ref().map(|d| runs::load_goals(d)).unwrap_or_default();
        let error = if errors.is_empty() { None } else { Some(errors.join("; ")) };
        slots.push(SlotStatus {
            id,
            current,
            room,
            hk_goal_completed: goals.hk_goal_completed,
            ss_goal_completed: goals.ss_goal_completed,
            double_steel_soul: goals.double_steel_soul,
            steel_soul_defeated: goals.steel_soul_defeated,
            steel_soul_defeated_game: (!goals.steel_soul_defeated_game.is_empty()).then_some(goals.steel_soul_defeated_game),
            steel_soul_defeated_scene: (!goals.steel_soul_defeated_scene.is_empty()).then_some(goals.steel_soul_defeated_scene),
            hk_stats: goals.hk_stats,
            ss_stats: goals.ss_stats,
            travels: goals.travels,
            epithet: goals.epithet,
            feats: goals.feats,
            deadliest_area: goals.deadliest_area,
            favourite_area: goals.favourite_area,
            error,
        });
    }
    Ok(Status { games: games.into(), slots, steam_running: steam::is_running(), version: env!("CARGO_PKG_VERSION") })
}

#[tauri::command]
fn play(app: AppHandle, slot: u8) -> Result<(), String> {
    if !steam::is_running() {
        return Err("Start Steam first.".into());
    }
    let guard = OperationGuard::start(PLAYING).map_err(|active| {
        match active {
            UPDATING => "An update is currently being installed.",
            MANAGING => "Wait for the launcher operation to finish.",
            _ => "A run is already open.",
        }
    })?;
    thread::spawn(move || {
        let main = app.get_webview_window("main");
        let result = payload(&app).and_then(|payload| {
            // Test runs started with HKSS_DEV_PLAY travel without the fullscreen, always-on-top cover.
            let cover = if std::env::var_os("HKSS_DEV_PLAY").is_some() { None } else { app.get_webview_window("cover") };
            let screen = Windows { cover };
            if let Some(main) = &main {
                let _ = main.hide();
            }
            session::play(slot, &payload, &screen)
        });
        drop(guard);
        if let Err(e) = &result {
            eprintln!("{e}");
        }
        if let Some(main) = &main {
            let _ = main.show();
            let _ = main.set_focus();
        }
        let _ = app.emit("session-ended", result.err());
        if env::var_os("HKSS_DEV_PLAY").is_some() {
            app.exit(0);
        }
    });
    Ok(())
}

/// Holds exclusive access while changing launcher or run files.
fn manage_files() -> Result<OperationGuard, String> {
    OperationGuard::start(MANAGING).map_err(|active| match active {
        PLAYING => "Close the game first.".into(),
        UPDATING => "Wait for the update to finish first.".into(),
        _ => "Wait for the launcher operation to finish.".into(),
    })
}

#[tauri::command]
async fn test_connection(room: room::Room) -> Result<room_check::CheckResult, String> {
    let _guard = manage_files()?;
    room_check::check(room).await
}

#[tauri::command]
fn save_room(slot: u8, room: room::Room) -> Result<(), String> {
    let _guard = manage_files()?;
    let room = room.validated()?;
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    room::save(&dir, &room).map_err(|e| format!("The room could not be saved: {e}"))
}

#[tauri::command]
fn clear_room(slot: u8) -> Result<(), String> {
    let _guard = manage_files()?;
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    room::clear(&dir).map_err(|e| format!("The room could not be removed: {e}"))
}

#[tauri::command(async)]
fn delete_run(slot: u8) -> Result<(), String> {
    let _guard = manage_files()?;
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    manage::delete_run(&dir).map_err(|e| format!("Run {slot} could not be deleted: {e}"))
}

#[tauri::command(async)]
fn reset_run(slot: u8) -> Result<(), String> {
    let _guard = manage_files()?;
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    manage::reset_run(&dir).map_err(|e| format!("Run {slot} could not be reset: {e}"))
}

#[tauri::command]
fn set_double_steel_soul(slot: u8, enabled: bool) -> Result<(), String> {
    let _guard = manage_files()?;
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    runs::set_double_steel_soul(&dir, enabled)
        .map_err(|e| format!("Run {slot} Double Steel Soul setting could not be saved: {e}"))
}

#[tauri::command(async)]
fn remove_game_folders() -> Result<(), String> {
    let _guard = manage_files()?;
    manage::remove_game_folders(&runs::home()).map_err(|e| format!("The modded game folders could not be removed: {e}"))
}

#[tauri::command(async)]
fn export_diagnostics(slot: u8) -> Result<String, String> {
    let dir = runs::dir(slot).map_err(|e| e.to_string())?;
    let path = manage::diagnostics(&runs::home(), &dir, slot).map_err(|e| format!("The report could not be written: {e}"))?;
    let _ = std::process::Command::new("explorer").arg("/select,").arg(&path).spawn();
    Ok(path.display().to_string())
}

#[derive(Serialize)]
struct LauncherSettings {
    #[serde(flatten)]
    settings: settings::Settings,
    /// Installed memory, so the menu can say whether instant travel suits this PC.
    memory_mb: Option<u64>,
}

#[tauri::command]
fn launcher_settings() -> LauncherSettings {
    LauncherSettings {
        settings: settings::load(&runs::home()),
        memory_mb: process::system_memory_mb().map(|(total, _)| total),
    }
}

#[tauri::command]
fn save_launcher_settings(settings: settings::Settings) -> Result<(), String> {
    let _guard = manage_files()?;
    settings::save(&runs::home(), &settings).map_err(|e| format!("The settings could not be saved: {e}"))
}

#[tauri::command]
async fn check_update() -> Result<Option<updater::UpdateInfo>, String> {
    updater::check_latest(env!("CARGO_PKG_VERSION")).await
}

#[tauri::command]
async fn install_update(app: AppHandle, info: updater::UpdateInfo) -> Result<(), String> {
    let _guard = OperationGuard::start(UPDATING).map_err(|active| {
        match active {
            PLAYING => "Close the game before installing an update.",
            MANAGING => "Wait for the launcher operation to finish.",
            _ => "An update is already in progress.",
        }
    })?;

    let app_for_progress = app.clone();
    let installer_path = updater::download_and_verify(&runs::home(), &info, move |progress| {
        let _ = app_for_progress.emit("update-progress", progress);
    })
    .await?;

    updater::launch_installer(&installer_path)?;
    app.exit(0);
    Ok(())
}

#[tauri::command]
fn open_releases() {
    let _ = std::process::Command::new("explorer").arg(RELEASES).spawn();
}

const RELEASES: &str = "https://github.com/Decryptu/hkss-decrypted/releases/latest";

/// BepInEx and the plugins: next to the installed launcher, or a folder from `tools/build-payload.ps1`.
fn payload(app: &AppHandle) -> Result<PathBuf, String> {
    let dir = match env::var_os("HKSS_PAYLOAD") {
        Some(dir) => PathBuf::from(dir),
        None => app.path().resource_dir().map_err(|e| e.to_string())?.join("payload"),
    };
    dir.join("bepinex").is_dir().then_some(dir.clone()).ok_or(format!("The mod files are missing from {}", dir.display()))
}

struct Windows {
    cover: Option<WebviewWindow>,
}

impl session::Screen for Windows {
    fn raise_cover(&self, to: Game) {
        let Some(cover) = &self.cover else { return };
        let _ = cover.emit("cover-raise", to.key());
        let _ = cover.set_fullscreen(true);
        let _ = cover.set_always_on_top(true);
        let _ = cover.show();
        let _ = cover.set_focus();
    }

    fn lower_cover(&self) {
        if let Some(cover) = &self.cover {
            let _ = cover.emit("cover-lower", ());
        }
    }

    fn hide_cover(&self) {
        if let Some(cover) = &self.cover {
            let _ = cover.hide();
        }
    }
}

fn main() {
    let _home_lock = match runs::lock_launcher(&runs::home()) {
        Ok(lock) => lock,
        Err(e) => {
            use windows_sys::Win32::UI::WindowsAndMessaging::{MessageBoxW, MB_ICONERROR, MB_OK};
            let detail = if e.raw_os_error() == Some(32) {
                "HKSS Launcher is already open for this data folder.".to_string()
            } else {
                format!("Could not open the launcher data folder: {e}")
            };
            let title: Vec<u16> = "HKSS Launcher".encode_utf16().chain([0]).collect();
            let message: Vec<u16> = detail.encode_utf16().chain([0]).collect();
            unsafe {
                MessageBoxW(std::ptr::null_mut(), message.as_ptr(), title.as_ptr(), MB_OK | MB_ICONERROR);
            }
            return;
        }
    };

    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![
            status,
            play,
            test_connection,
            save_room,
            clear_room,
            delete_run,
            reset_run,
            set_double_steel_soul,
            launcher_settings,
            save_launcher_settings,
            remove_game_folders,
            export_diagnostics,
            check_update,
            install_update,
            open_releases
        ])
        .on_window_event(|window, event| {
            // The hidden cover must not keep the launcher alive, and closing it must not orphan a game.
            if let tauri::WindowEvent::CloseRequested { api, .. } = event {
                if window.label() == "cover" || OPERATION.load(Ordering::SeqCst) == PLAYING {
                    api.prevent_close();
                } else {
                    window.app_handle().exit(0);
                }
            }
        })
        .setup(|app| {
            updater::cleanup_stale_updates(&runs::home());
            session::end_left_behind();
            // Development: HKSS_DEV_PLAY=<slot> starts a run without a click and exits when it ends.
            if let Some(slot) = env::var("HKSS_DEV_PLAY").ok().and_then(|slot| slot.parse().ok()) {
                play(app.handle().clone(), slot)?;
            }
            Ok(())
        })
        .run(tauri::generate_context!())
        .expect("the launcher could not start");
}
