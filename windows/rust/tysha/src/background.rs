//! The background run of the try, "--run": the icon with its menu, the microphone and Discord as the normal run has them, but
//! without the logic of a dictation. It writes that Claude listens and turns nothing off. For the measurements of DM-TECH-004:
//! the normal run comes with the whole port, if the owner chooses it. The rest is as in Background.cs.

use crate::discord_headphones::DiscordHeadphones;
use crate::launch::{FAILED, STOPPED};
use crate::microphone_thread::{Callbacks, MicrophoneThread, audio_sessions};
use crate::{log, menu, own_folder, stop_requests};
use std::path::PathBuf;
use std::sync::mpsc::{Sender, channel};
use std::sync::{Arc, Mutex, OnceLock, PoisonError};
use tysha_core::discord_reading::{DiscordReading, UnknownReason};
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::log_file::LogFile;
use tysha_core::microphone_listener::LookSource;
use tysha_core::settings::Settings;
use tysha_core::status::{Message, Status};

/// What the menu shows, in place of the driver of the normal run.
struct Trial {
    status: Mutex<Status>,
    menu: OnceLock<menu::Menu>,
}

impl Trial {
    fn status(&self) -> Status {
        *self.status.lock().unwrap_or_else(PoisonError::into_inner)
    }

    fn change(&self, change: impl FnOnce(&mut Status)) {
        let (before, after) = {
            let mut status = self.status.lock().unwrap_or_else(PoisonError::into_inner);
            let before = *status;
            change(&mut status);
            status.message = match (status.is_paused, status.can_reach_discord) {
                (true, true) => Message::Sleeps,
                (true, false) => Message::SleepsWithoutAccess,
                (false, true) => Message::Waiting,
                (false, false) => Message::NeedsAccess,
            };
            (before, *status)
        };
        if before != after
            && let Some(menu) = self.menu.get()
        {
            menu.show(after);
        }
    }

    fn pause(&self, is_paused: bool) {
        log::write(if is_paused { "paused by the owner, will turn nothing off" } else { "resumed by the owner" });
        self.change(|status| status.is_paused = is_paused);
    }
}

pub fn run() -> u8 {
    let settings = Settings::default();
    let folder = match own_folder::create(&settings) {
        Ok(folder) => folder,
        Err(failure) => {
            log::write(format!("problem: cannot use the folder of Tysha, {failure}"));
            return FAILED;
        }
    };
    log::use_file(LogFile::new(folder.join(format!("{}.log", settings.name)), settings.largest_log_bytes));
    // On this thread, which lives as long as the program: the mutex belongs to it.
    match own_folder::take(settings.mutex_name) {
        Ok(true) => {}
        Ok(false) => {
            log::write("another Tysha is already running, this one stops");
            // Not a failure: the watchdog would start it again and again.
            return STOPPED;
        }
        Err(failure) => {
            log::write(format!("problem: cannot use the folder of Tysha, {}", failure.message()));
            return FAILED;
        }
    }
    // The program ends right after it, and nobody sees its output.
    std::panic::set_hook(Box::new(|failure| log::write(format!("problem: Tysha failed, {failure}"))));

    log::write(format!("Tysha {} started, watching {}", tysha_core::VERSION, claude(&settings)));
    log::write("this is the try in Rust (DM-TECH-004): it only watches and turns nothing off");
    let (stop, stopped) = channel();
    let code = match work(&settings, folder, &stop) {
        // Until somebody asks it to stop: the owner, the stop event, taskkill or the end of the session.
        Ok(parts) => {
            let code = stopped.recv().unwrap_or(FAILED);
            menu::remove();
            drop(parts);
            code
        }
        Err(problem) => {
            log::write(format!("problem: {problem}"));
            menu::remove();
            FAILED
        }
    };
    log::write("Tysha stopped");
    code
}

/// Everything that works on threads of its own until it is dropped.
fn work(settings: &Settings, folder: PathBuf, stop: &Sender<u8>) -> Result<(MicrophoneThread, DiscordHeadphones), String> {
    let trial = Arc::new(Trial {
        status: Mutex::new(Status { message: Message::Waiting, is_paused: false, can_reach_discord: true }),
        menu: OnceLock::new(),
    });
    let of_discord = trial.clone();
    let discord = DiscordHeadphones::new(
        settings,
        Arc::new(|problem: &str| log::write(format!("problem: {problem}"))),
        None,
        Some(Box::new(move |reading: &DiscordReading| {
            // Only a Discord that runs as administrator is out of reach. Behind a locked screen nothing is known, so what was
            // known before still counts.
            let reason = reading.headphones.reason();
            if reason != Some(UnknownReason::ScreenLocked) {
                of_discord.change(|status| status.can_reach_discord = reason != Some(UnknownReason::DiscordElevated));
            }
        })),
    )
    .map_err(|failure| format!("cannot start the thread of Discord, {failure}"))?;

    // Before anything slow: a request to stop that comes while Tysha still starts must not be lost.
    stop_requests::hear(settings, stop.clone());
    let (of_pause, of_resume) = (trial.clone(), trial.clone());
    let (of_quit, of_close) = (stop.clone(), stop.clone());
    let choices = menu::Choices {
        on_pause: Box::new(move || of_pause.pause(true)),
        on_resume: Box::new(move || of_resume.pause(false)),
        on_quit: Box::new(move || {
            log::write("the owner quits Tysha from the menu");
            let _ = of_quit.send(STOPPED);
        }),
        on_close_request: Box::new(move || {
            let _ = of_close.send(STOPPED);
        }),
    };
    match menu::start(&folder, trial.status(), choices) {
        Ok(menu) => {
            let _ = trial.menu.set(menu);
        }
        Err(failure) => {
            log::write(format!("problem: cannot show the icon next to the clock, Tysha works without it, {}", failure.message()))
        }
    }

    let callbacks = Callbacks {
        on_change: Box::new(|change, source| {
            let what = if change == ListeningChange::Started { "started" } else { "stopped" };
            let source = match source {
                LookSource::Launch => "launch",
                LookSource::Event => "event",
                LookSource::Poll => "poll",
            };
            log::write(format!("Claude {what} listening ({source})"));
        }),
        on_visible: Box::new(|_| {}),
        on_problem: Arc::new(|problem: &str| log::write(format!("problem: {problem}"))),
        on_event: None,
        on_first_look: None,
    };
    let microphone = MicrophoneThread::start(settings, callbacks, audio_sessions(settings.clone(), false), |_, _| {})
        .map_err(|failure| format!("cannot start the thread of the microphone, {failure}"))?;
    discord.keep_ready();
    Ok((microphone, discord))
}

/// Claude's packages and the folder of its old installation, as the first line of the log names them.
fn claude(settings: &Settings) -> String {
    let folders = settings.claude_folders.iter().map(|folder| format!("%LOCALAPPDATA%\\{folder}"));
    settings.claude_package_families.iter().map(ToString::to_string).chain(folders).collect::<Vec<_>>().join(", ")
}
