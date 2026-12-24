//! What each word Tysha.exe is started with starts. The same as Launch.cs.

use crate::background;
use crate::dictation_driver::Driver;
use crate::installation::Installation;
use crate::microphone_thread::{OnEvent, OnProblem, audio_sessions};
use crate::{discord_diagnosis, microphone_diagnosis, opened_by_hand, watchdog};
use std::fmt::Display;
use std::io::{self, Write};
use tysha_core::language::Language;
use tysha_core::launch_command::LaunchCommand;
use tysha_core::microphone_listener::IMicrophoneSource;
use tysha_core::opening::InstallationProblem;
use tysha_core::settings::Settings;
use tysha_core::texts::Texts;
use tysha_core::watchdog::exit_codes;
use windows::Win32::System::Console::{ATTACH_PARENT_PROCESS, AttachConsole};

/// Tysha.exe: its only microphone is the audio sessions of Windows. Returns the exit code.
pub fn run() -> i32 {
    let settings = Settings::default();
    let watching = background::claude(&settings);
    run_with(audio_sessions(settings, false), &watching, |_| {})
}

/// For the check with a fake microphone, which passes its own. `open` is how "--run" sees the microphone, `watching` what the
/// first line of its log says that Tysha watches, and `with_driver` gets its driver once it runs.
pub fn run_with<S: IMicrophoneSource>(
    open: impl FnMut(OnEvent, OnProblem) -> Result<S, String> + Send + 'static,
    watching: &str,
    with_driver: impl FnOnce(&Driver),
) -> i32 {
    let arguments: Vec<String> = std::env::args_os().skip(1).map(|word| word.to_string_lossy().into_owned()).collect();
    let settings = Settings::default();
    match LaunchCommand::parse(&arguments) {
        LaunchCommand::OpenedByHand => opened_by_hand::handle(&settings),
        LaunchCommand::Remove => opened_by_hand::remove(&settings),
        LaunchCommand::Run => background::run(&settings, open, watching, with_driver),
        LaunchCommand::Watchdog => watchdog::run(&settings),
        LaunchCommand::Install => ended(install(&settings)),
        LaunchCommand::Uninstall => ended(uninstall(&settings)),
        LaunchCommand::PrintVersion => {
            print(format!("Tysha {}", tysha_core::VERSION));
            exit_codes::STOPPED
        }
        LaunchCommand::MicrophoneState => microphone_diagnosis::run(false, None),
        LaunchCommand::MicrophoneWatch(seconds) => {
            hear_ctrl_c(seconds);
            microphone_diagnosis::run(true, seconds)
        }
        command @ (LaunchCommand::DiscordState
        | LaunchCommand::DiscordOff
        | LaunchCommand::DiscordOn
        | LaunchCommand::DiscordWatch(_)) => discord_diagnosis::run(&command),
        LaunchCommand::Unknown(arguments) => {
            print_error(format!("Tysha: unknown arguments: {arguments}"));
            exit_codes::UNKNOWN_ARGUMENTS
        }
    }
}

/// "--install": the windows without the windows, as scripts/tysha.sh install on the Mac.
fn install(settings: &Settings) -> Result<(), InstallationProblem> {
    let installation = Installation::new(settings)?;
    installation.install(|| {})?;
    print(format!("installed {}", installation.places.program));
    Ok(())
}

/// "--uninstall", also the QuietUninstallString of Settings → Apps.
fn uninstall(settings: &Settings) -> Result<(), InstallationProblem> {
    let installation = Installation::new(settings)?;
    let removed = installation.remove()?;
    if removed.leaves_headphones_off {
        print(Texts::new(Language::English).removed_text(true));
    }
    for thing in &removed.things {
        print(format!("removed {thing}"));
    }
    if removed.things.is_empty() {
        print("Tysha is not installed, there is nothing to remove.");
    }
    if removed.is_removed_later { installation.remove_program_after_this_process() } else { Ok(()) }
}

fn ended(result: Result<(), InstallationProblem>) -> i32 {
    let Err(problem) = result else { return exit_codes::STOPPED };
    print_error(Texts::new(Language::English).problem(&problem));
    exit_codes::FAILED
}

/// Tysha.exe has no console of its own, so Ctrl+C in the terminal would not reach a watch that runs until it: it joins the
/// console of the terminal. Only then, so that every other diagnosis prints exactly as before.
fn hear_ctrl_c(seconds: Option<u32>) {
    if seconds.is_none() {
        // SAFETY: only asks Windows. It refuses when the parent has no console: then there is no Ctrl+C to hear either.
        let _ = unsafe { AttachConsole(ATTACH_PARENT_PROCESS) };
    }
}

/// Not println!: without a console and without a pipe it would end the program with a panic.
fn print(line: impl Display) {
    let _ = writeln!(io::stdout(), "{line}");
}

fn print_error(line: impl Display) {
    let _ = writeln!(io::stderr(), "{line}");
}
