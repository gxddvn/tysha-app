//! Tysha for Windows in Rust, the try of DM-TECH-004. What each word starts is in launch.rs.

// Like Tysha.exe in C# since DM-APP-006: a double click and the login show no black window. The diagnosis still prints where
// its output is redirected.
#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg(windows)]
mod audio_sessions;
#[cfg(windows)]
mod background;
#[cfg(windows)]
mod claude_processes;
#[cfg(windows)]
mod consent_store;
#[cfg(windows)]
mod discord_diagnosis;
#[cfg(windows)]
mod discord_headphones;
#[cfg(windows)]
mod discord_system;
#[cfg(windows)]
mod event;
#[cfg(windows)]
mod launch;
#[cfg(windows)]
mod log;
#[cfg(windows)]
mod menu;
#[cfg(windows)]
mod microphone_diagnosis;
#[cfg(windows)]
mod microphone_thread;
#[cfg(windows)]
mod own_folder;
#[cfg(windows)]
mod stop_requests;
#[cfg(windows)]
mod uia_discord;
#[cfg(windows)]
mod watchdog;

#[cfg(windows)]
fn main() -> std::process::ExitCode {
    std::process::ExitCode::from(launch::run())
}

#[cfg(not(windows))]
fn main() {
    eprintln!("Tysha.exe runs on Windows only.");
}
