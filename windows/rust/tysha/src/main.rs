//! Tysha for Windows in Rust, the try of DM-TECH-004. What each word starts is in launch.rs.

// Like Tysha.exe in C# since DM-APP-006: a double click and the login show no black window. The diagnosis still prints where
// its output is redirected.
#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg(windows)]
fn main() {
    std::process::exit(tysha_program::launch::run());
}

#[cfg(not(windows))]
fn main() {
    eprintln!("Tysha.exe runs on Windows only.");
}
