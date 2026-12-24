//! The normal run, "--run": joins the microphone, the logic and Discord and works in the background until it is stopped. The
//! same as Background.cs and the case .run of main.swift. The watchdog starts it and decides by its exit code whether to start
//! it again (exit_codes, DM-APP-006).

use crate::dictation_driver::{self, DictationDriver, Driver};
use crate::discord_headphones::DiscordHeadphones;
use crate::microphone_thread::{Callbacks, MicrophoneThread, OnEvent, OnProblem};
use crate::stop_requests::StopRequests;
use crate::{log, menu, own_folder};
use std::path::Path;
use std::process;
use std::sync::Arc;
use std::sync::mpsc::channel;
use std::thread;
use std::time::Duration;
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::log_file::LogFile;
use tysha_core::microphone_listener::{IMicrophoneSource, LookSource};
use tysha_core::settings::Settings;
use tysha_core::watchdog::exit_codes;

/// `open` is how the microphone is seen, `watching` what the first line of the log says that Tysha watches. `with_driver` gets
/// the driver once it runs. Tysha.exe passes the audio sessions of Windows and nothing else: only the check on GitHub, a
/// program of its own, passes another microphone.
///
/// Returns only when the run cannot start: 0 when another Tysha is running, 1 on a failure. Otherwise the program ends from
/// the driver, with 0, or with 2 when Windows ends the session.
pub fn run<S: IMicrophoneSource>(
    settings: &Settings,
    open: impl FnMut(OnEvent, OnProblem) -> Result<S, String> + Send + 'static,
    watching: &str,
    with_driver: impl FnOnce(&Driver),
) -> i32 {
    let folder = match own_folder::create(settings) {
        Ok(folder) => folder,
        Err(failure) => return fail(&format!("cannot use the folder of Tysha, {failure}")),
    };
    log::use_file(LogFile::new(folder.join(format!("{}.log", settings.name)), settings.largest_log_bytes));
    // On this thread, which lives as long as the program: the mutex belongs to it.
    match own_folder::take(settings.mutex_name) {
        Ok(true) => {}
        Ok(false) => {
            log::write("another Tysha is already running, this one stops");
            // Not a failure: the watchdog would start it again and again.
            return exit_codes::STOPPED;
        }
        Err(failure) => return fail(&format!("cannot use the folder of Tysha, {}", failure.message())),
    }
    // The program ends right after it, and nobody sees its output. The watchdog starts it again.
    std::panic::set_hook(Box::new(|failure| log::write(format!("problem: Tysha failed, {failure}"))));

    log::write(format!("Tysha {} started, watching {watching}", tysha_core::VERSION));
    match start(settings, &folder, open) {
        Ok((driver, microphone)) => {
            with_driver(&driver);
            // This thread holds the mutex. The driver ends the program.
            let _microphone = microphone;
            loop {
                thread::park();
            }
        }
        Err(problem) => fail(&problem),
    }
}

fn fail(problem: &str) -> i32 {
    log::write(format!("problem: {problem}"));
    exit_codes::FAILED
}

fn start<S: IMicrophoneSource>(
    settings: &Settings,
    folder: &Path,
    open: impl FnMut(OnEvent, OnProblem) -> Result<S, String> + Send + 'static,
) -> Result<(Driver, MicrophoneThread), String> {
    let (driver, inbox) = dictation_driver::open().map_err(|failure| format!("cannot start, {}", failure.message()))?;
    let of_discord = driver.clone();
    let discord = DiscordHeadphones::new(
        settings,
        Arc::new(|problem: &str| log::write(format!("problem: {problem}"))),
        None,
        Some(Box::new(move |reading| of_discord.seen(reading))),
    )
    .map_err(|failure| format!("cannot start the thread of Discord, {failure}"))?;
    // The icon must not stay next to the clock when the program ends.
    let on_quit = Box::new(|| {
        menu::remove();
        process::exit(StopRequests::exit_code());
    });
    let logic = DictationDriver::new(settings, folder, discord, (driver.clone(), inbox), on_quit)
        .map_err(|failure| format!("cannot use the folder of Tysha, {failure}"))?;

    // Before anything slow: a request to stop that comes while Tysha still starts must not be lost.
    let requests = StopRequests::hear(settings, driver.clone());
    // The icon next to the clock and its menu, on a thread of their own. Before the driver starts, so that they hear its first
    // status.
    let (of_pause, of_resume, of_quit) = (driver.clone(), driver.clone(), driver.clone());
    let choices = menu::Choices {
        on_pause: Box::new(move || of_pause.pause()),
        on_resume: Box::new(move || of_resume.resume()),
        on_quit: Box::new(move || {
            log::write("the owner quits Tysha from the menu");
            of_quit.quit();
        }),
        on_close_request: Box::new(move || requests.stop()),
    };
    let menu = menu::start(folder, logic.status(), choices)
        .map_err(|failure| {
            log::write(format!("problem: cannot show the icon next to the clock, Tysha works without it, {}", failure.message()));
        })
        .ok();

    let (looked, has_looked) = channel::<()>();
    let (of_change, of_visible) = (driver.clone(), driver.clone());
    let callbacks = Callbacks {
        on_change: Box::new(move |change, source| {
            let what = if change == ListeningChange::Started { "started" } else { "stopped" };
            let source = match source {
                LookSource::Launch => "launch",
                LookSource::Event => "event",
                LookSource::Poll => "poll",
            };
            log::write(format!("Claude {what} listening ({source})"));
            of_change.claude(change);
        }),
        on_visible: Box::new(move |is_visible| of_visible.microphone(is_visible)),
        on_problem: Arc::new(|problem: &str| log::write(format!("problem: {problem}"))),
        on_event: None,
        on_first_look: Some(Box::new(move || drop(looked))),
    };
    let microphone = MicrophoneThread::start(settings, callbacks, open, |_, _| {})
        .map_err(|failure| format!("cannot start the thread of the microphone, {failure}"))?;
    // The first look tells whether a dictation is going on, before the logic puts back what the last run left off. A
    // microphone that does not answer must not keep the headphones off, so not longer than this.
    let _ = has_looked.recv_timeout(Duration::from_secs(5));
    let on_status = Box::new(move |status| {
        if let Some(menu) = &menu {
            menu.show(status);
        }
    });
    logic.start(on_status).map_err(|failure| format!("cannot start the thread of the logic, {failure}"))?;
    Ok((driver, microphone))
}

/// Claude's packages and the folder of its old installation, as the first line of the log names them.
pub fn claude(settings: &Settings) -> String {
    let folders = settings.claude_folders.iter().map(|folder| format!("%LOCALAPPDATA%\\{folder}"));
    settings.claude_package_families.iter().map(ToString::to_string).chain(folders).collect::<Vec<_>>().join(", ")
}
