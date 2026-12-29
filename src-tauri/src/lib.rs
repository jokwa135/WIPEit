#[cfg(all(not(debug_assertions), not(feature = "custom-protocol")))]
compile_error!(
    "Release builds of WIPEit must enable --features custom-protocol (or use `tauri build`) so web/dist is embedded instead of devUrl."
);

pub mod cleaner;
pub mod cli;
pub mod fs_scrub;
pub mod inspector;
pub mod isleit;
pub mod models;
pub mod office;
pub mod pdf;
pub mod profiles;
pub mod rewrite;
pub mod tools;
pub mod verifier;

use std::fs;
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;

use tauri::{AppHandle, Emitter, Manager, State};

use crate::cleaner::{expand_input_paths, run_batch};
use crate::inspector::inspect_file;
use crate::isleit::IsleItClient;
use crate::models::{
    BatchSummary, CleanFileResult, CleanOptions, CleanPreset, CustomProfile, InspectReport,
    RewriteMode, RewriteProfile, ToolsDiagnostics,
};
use crate::profiles::{
    build_preset, delete_custom_profile, load_custom_profiles, save_custom_profile,
};
use crate::rewrite::resolve_profile;
use crate::tools::ToolPaths;
use crate::verifier::{export_report_json, export_report_markdown};

pub struct AppState {
    pub tools: ToolPaths,
    pub cancel: Arc<AtomicBool>,
    pub isleit: IsleItClient,
}

#[tauri::command]
fn get_app_version() -> String {
    env!("CARGO_PKG_VERSION").to_string()
}

#[tauri::command]
fn get_tools_diagnostics(state: State<'_, AppState>) -> ToolsDiagnostics {
    state.tools.diagnostics()
}

#[tauri::command]
fn get_preset_options(preset: CleanPreset) -> CleanOptions {
    build_preset(preset)
}

#[tauri::command]
fn get_rewrite_profile(mode: RewriteMode, custom: Option<RewriteProfile>) -> RewriteProfile {
    resolve_profile(mode, custom)
}

#[tauri::command]
fn list_custom_profiles() -> Vec<CustomProfile> {
    load_custom_profiles()
}

#[tauri::command]
fn save_profile(profile: CustomProfile) -> Result<Vec<CustomProfile>, String> {
    save_custom_profile(profile)
}

#[tauri::command]
fn remove_profile(name: String) -> Result<Vec<CustomProfile>, String> {
    delete_custom_profile(&name)
}

#[tauri::command]
async fn expand_paths(paths: Vec<String>) -> Vec<String> {
    let raw: Vec<PathBuf> = paths.into_iter().map(PathBuf::from).collect();
    expand_input_paths(&raw)
        .into_iter()
        .map(|p| p.to_string_lossy().to_string())
        .collect()
}

#[tauri::command]
async fn inspect_single_file(
    state: State<'_, AppState>,
    path: String,
) -> Result<InspectReport, String> {
    let tools = state.tools.clone();
    tauri::async_runtime::spawn_blocking(move || inspect_file(&tools, &PathBuf::from(path)))
        .await
        .map_err(|e| e.to_string())?
}

#[tauri::command]
async fn inspect_files(
    state: State<'_, AppState>,
    paths: Vec<String>,
) -> Result<Vec<InspectReport>, String> {
    let tools = state.tools.clone();
    tauri::async_runtime::spawn_blocking(move || {
        let mut out = Vec::with_capacity(paths.len());
        for p in paths {
            if let Ok(rep) = inspect_file(&tools, &PathBuf::from(&p)) {
                out.push(rep);
            }
        }
        Ok(out)
    })
    .await
    .map_err(|e| e.to_string())?
}

#[tauri::command]
async fn start_wipe_batch(
    app: AppHandle,
    state: State<'_, AppState>,
    paths: Vec<String>,
    options: CleanOptions,
) -> Result<BatchSummary, String> {
    state.cancel.store(false, Ordering::SeqCst);
    let tools = state.tools.clone();
    let cancel = Arc::clone(&state.cancel);
    let isleit = state.isleit.clone();
    let input_paths: Vec<PathBuf> = paths.into_iter().map(PathBuf::from).collect();

    tauri::async_runtime::spawn_blocking(move || {
        run_batch(&tools, &input_paths, &options, cancel, Some(&isleit), move |ev| {
            let _ = app.emit("wipe-progress", ev);
        })
    })
    .await
    .map_err(|e| e.to_string())
}

#[tauri::command]
fn cancel_wipe_batch(state: State<'_, AppState>) {
    state.cancel.store(true, Ordering::SeqCst);
    state.isleit.clear_widget();
}

#[tauri::command]
fn export_verification_report(
    results: Vec<CleanFileResult>,
    format: String,
    output_path: String,
) -> Result<String, String> {
    let content = if format.eq_ignore_ascii_case("md") || format.eq_ignore_ascii_case("markdown") {
        export_report_markdown(&results)
    } else {
        export_report_json(&results)?
    };
    fs::write(&output_path, content).map_err(|e| e.to_string())?;
    Ok(output_path)
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let tools = ToolPaths::discover();
    let isleit = IsleItClient::new();
    let isleit_exit = isleit.clone();

    let state = AppState {
        tools,
        cancel: Arc::new(AtomicBool::new(false)),
        isleit,
    };

    let app = tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_opener::init())
        .manage(state)
        .setup(|app| {
            let st = app.state::<AppState>();
            let client = st.isleit.clone();
            std::thread::spawn(move || {
                client.register_plugin();
            });
            if let Ok(query) = std::env::var("WIPEIT_START_QUERY") {
                if !query.is_empty() {
                    if let Some(win) = app.get_webview_window("main") {
                        let js = format!(
                            "window.location.replace(window.location.origin + '/?{}');",
                            query.replace('\'', "")
                        );
                        let _ = win.eval(&js);
                    }
                }
            }
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            get_app_version,
            get_tools_diagnostics,
            get_preset_options,
            get_rewrite_profile,
            list_custom_profiles,
            save_profile,
            remove_profile,
            expand_paths,
            inspect_single_file,
            inspect_files,
            start_wipe_batch,
            cancel_wipe_batch,
            export_verification_report,
        ])
        .build(tauri::generate_context!())
        .expect("error while building WIPEit application");

    app.run(move |_app_handle, event| {
        if let tauri::RunEvent::Exit = event {
            isleit_exit.clear_widget();
        }
    });
}
