//! What each word Tysha.exe is started with starts. The same as Launch.cs.

use tysha_core::launch_command::LaunchCommand;
use tysha_core::settings::Settings;

/// How Tysha.exe ends. The same as ExitCodes in Watchdog.cs.
pub const STOPPED: u8 = 0;
pub const FAILED: u8 = 1;
/// EX_USAGE, the same as on the Mac.
pub const UNKNOWN_ARGUMENTS: u8 = 64;

pub fn run() -> u8 {
    let arguments: Vec<String> = std::env::args_os().skip(1).map(|word| word.to_string_lossy().into_owned()).collect();
    let _settings = Settings::default();
    match LaunchCommand::parse(&arguments) {
        LaunchCommand::PrintVersion => {
            println!("Tysha {}", tysha_core::VERSION);
            STOPPED
        }
        LaunchCommand::Unknown(arguments) => {
            eprintln!("Tysha: unknown arguments: {arguments}");
            UNKNOWN_ARGUMENTS
        }
        _ => {
            eprintln!("Tysha: not in the Rust try yet (DM-TECH-004)");
            FAILED
        }
    }
}
