//! What each word Tysha.exe is started with starts. The same as Launch.cs.

use crate::{background, discord_diagnosis, microphone_diagnosis, watchdog};
use std::io::{self, Write};
use tysha_core::launch_command::LaunchCommand;
use windows::Win32::System::Console::{ATTACH_PARENT_PROCESS, AttachConsole};

/// How Tysha.exe ends. The same as ExitCodes in Watchdog.cs.
pub const STOPPED: u8 = 0;
pub const FAILED: u8 = 1;
/// EX_USAGE, the same as on the Mac.
pub const UNKNOWN_ARGUMENTS: u8 = 64;

pub fn run() -> u8 {
    let arguments: Vec<String> = std::env::args_os().skip(1).map(|word| word.to_string_lossy().into_owned()).collect();
    match LaunchCommand::parse(&arguments) {
        LaunchCommand::PrintVersion => {
            // Not println!: without a console and without a pipe it would end the program with a panic.
            let _ = writeln!(io::stdout(), "Tysha {}", tysha_core::VERSION);
            STOPPED
        }
        LaunchCommand::Unknown(arguments) => {
            let _ = writeln!(io::stderr(), "Tysha: unknown arguments: {arguments}");
            UNKNOWN_ARGUMENTS
        }
        LaunchCommand::MicrophoneState => microphone_diagnosis::run(false, None),
        LaunchCommand::MicrophoneWatch(seconds) => {
            // Tysha.exe has no console of its own, so Ctrl+C in the terminal would not reach a watch that runs until it: it
            // joins the console of the terminal. Only then, so that every other diagnosis prints exactly as before.
            if seconds.is_none() {
                // SAFETY: only asks Windows. It refuses when the parent has no console: then there is no Ctrl+C to hear either.
                let _ = unsafe { AttachConsole(ATTACH_PARENT_PROCESS) };
            }
            microphone_diagnosis::run(true, seconds)
        }
        command @ (LaunchCommand::DiscordState
        | LaunchCommand::DiscordOff
        | LaunchCommand::DiscordOn
        | LaunchCommand::DiscordWatch(_)) => discord_diagnosis::run(&command),
        LaunchCommand::Run => background::run(),
        LaunchCommand::Watchdog => watchdog::run(),
        LaunchCommand::OpenedByHand | LaunchCommand::Install | LaunchCommand::Uninstall | LaunchCommand::Remove => {
            let _ = writeln!(io::stderr(), "Tysha: not in the Rust try yet (DM-TECH-004)");
            FAILED
        }
    }
}
