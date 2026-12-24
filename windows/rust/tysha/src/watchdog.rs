//! "--watchdog", as far as the measurements of DM-TECH-004 need it: a second process that starts "Tysha.exe --run" and waits
//! until it ends. Whether to start it again, as Watchdog.cs decides, comes with the whole port.

use crate::launch::{FAILED, STOPPED};
use crate::{log, own_folder};
use std::process::{Command, Stdio};
use tysha_core::launch_command::LaunchCommand;
use tysha_core::settings::Settings;

pub fn run() -> u8 {
    let settings = Settings::default();
    // On this thread, which lives as long as the program: the mutex belongs to it.
    match own_folder::take(settings.watchdog_mutex_name) {
        Ok(true) => {}
        Ok(false) => return STOPPED,
        Err(failure) => {
            log::write(format!("problem: the watchdog cannot start, {}", failure.message()));
            return FAILED;
        }
    }
    let tysha = std::env::current_exe().and_then(|program| {
        let quiet = Stdio::null;
        Command::new(program).arg(LaunchCommand::RUN_WORD).stdin(quiet()).stdout(quiet()).stderr(quiet()).spawn()
    });
    // The stop event and the end of the session reach Tysha itself, and the watchdog ends after it.
    match tysha.and_then(|mut tysha| tysha.wait()) {
        Ok(_) => STOPPED,
        Err(failure) => {
            log::write(format!("problem: the watchdog cannot start Tysha, {failure}"));
            FAILED
        }
    }
}
