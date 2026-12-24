//! What touches Windows and Discord. Tysha.exe is main.rs, which only starts it. A library, so that the check with a fake
//! microphone (windows/rust/fake-microphone) is the same program with another way to see the microphone.

#![cfg(windows)]

mod audio_sessions;
pub mod background;
mod claude_processes;
mod consent_store;
pub mod dictation_driver;
mod discord_diagnosis;
mod discord_headphones;
mod discord_system;
mod event;
mod installation;
pub mod launch;
mod log;
mod menu;
mod microphone_diagnosis;
pub mod microphone_thread;
mod opened_by_hand;
pub mod own_folder;
mod registry;
mod running;
mod setup;
mod shortcut;
mod stop_requests;
mod ui;
mod uia_discord;
mod watchdog;
