//! "--watchdog": what Windows starts at login (DM-APP-006). Windows has no launchd, so this small second process does its
//! part: it starts "Tysha.exe --run", waits until it ends, and decides by its exit code whether to start it again, as
//! KeepAlive with SuccessfulExit = false does on the Mac. WatchdogLogic decides; this only runs it. The same as Watchdog.cs.
//!
//! Its hidden window hears the end of the session as Tysha's does. Tysha stops already when Windows asks whether the session
//! may end; if another program or the owner cancels that end, Windows tells the watchdog, and it starts Tysha again. The
//! window is never shown and cannot be activated.

use crate::discord_headphones::SteadyClock;
use crate::event::Event;
use crate::running::{self, StartedProcess};
use crate::ui::window;
use crate::{installation, log, own_folder};
use std::cell::OnceCell;
use std::path::{Path, PathBuf};
use std::sync::mpsc::channel;
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use std::thread;
use std::time::Duration;
use tysha_core::headphones_switch::Clock;
use tysha_core::launch_command::LaunchCommand;
use tysha_core::log_file::LogFile;
use tysha_core::settings::Settings;
use tysha_core::watchdog::{WatchdogLogic, WatchdogStep, exit_codes};
use windows::Win32::Foundation::{HANDLE, HWND, LPARAM, LRESULT, WAIT_OBJECT_0, WPARAM};
use windows::Win32::System::Threading::{INFINITE, WaitForMultipleObjects};
use windows::Win32::UI::WindowsAndMessaging::{
    DefWindowProcW, DispatchMessageW, GetMessageW, MSG, WINDOW_EX_STYLE, WM_CLOSE, WM_ENDSESSION, WM_QUERYENDSESSION,
};
use windows::core::{PCWSTR, w};

/// The check on GitHub finds the watchdog by it.
const CLASS: PCWSTR = w!("Tysha.Watchdog");

/// What the window and the loop share.
struct Shared {
    logic: Mutex<WatchdogLogic>,
    wake: Event,
    stop: Event,
    clock: SteadyClock,
}

impl Shared {
    fn logic(&self) -> MutexGuard<'_, WatchdogLogic> {
        self.logic.lock().unwrap_or_else(PoisonError::into_inner)
    }
}

thread_local! {
    static SHARED: OnceCell<Arc<Shared>> = const { OnceCell::new() };
}

pub fn run(settings: &Settings) -> i32 {
    match own_folder::create(settings) {
        Ok(folder) => {
            log::use_file(LogFile::new(folder.join(format!("{}.log", settings.name)), settings.largest_log_bytes));
        }
        // Tysha itself says the same once it starts, so the watchdog goes on without a log.
        Err(failure) => log::write(format!("problem: cannot use the folder of Tysha, {failure}")),
    }
    // On this thread, which lives as long as the program: the mutex belongs to it.
    match own_folder::take(settings.watchdog_mutex_name) {
        Ok(true) => {}
        Ok(false) => {
            log::write("another Tysha is already running, this watchdog stops");
            return exit_codes::STOPPED;
        }
        Err(failure) => return fail(&failure.message()),
    }
    std::panic::set_hook(Box::new(|failure| log::write(format!("problem: the watchdog failed, {failure}"))));
    let events = Event::new(false).and_then(|wake| Ok((wake, running::stop_event(settings)?)));
    let (wake, stop) = match events {
        Ok(events) => events,
        Err(failure) => return fail(&failure.message()),
    };
    // The program this watchdog runs from: the installed one, when Windows has started it.
    let program = match installation::own() {
        Ok(program) => program,
        Err(failure) => return fail(&failure.to_string()),
    };
    let shared = Arc::new(Shared { logic: Mutex::new(WatchdogLogic::new(settings)), wake, stop, clock: SteadyClock::new() });
    start_window(settings, &shared);
    Watchdog { shared, program, is_stop_seen: false }.watch()
}

fn fail(problem: &str) -> i32 {
    log::write(format!("problem: the watchdog cannot start, {problem}"));
    exit_codes::FAILED
}

struct Watchdog {
    shared: Arc<Shared>,
    program: PathBuf,
    is_stop_seen: bool,
}

impl Watchdog {
    fn watch(&mut self) -> i32 {
        loop {
            let started_at = self.now();
            let directory = self.program.parent().unwrap_or(Path::new("")).to_owned();
            let tysha = StartedProcess::start(&self.program.to_string_lossy(), LaunchCommand::RUN_WORD, false, &directory);
            self.shared.logic().started();
            let code = match tysha {
                Ok(tysha) => Some(self.wait_for(&tysha)),
                Err(failure) => {
                    log::write(format!("problem: the watchdog cannot start Tysha, {failure}"));
                    None
                }
            };

            let now = self.now();
            // A start that failed counts as a crash: tried again in 10 s.
            let mut step = self.shared.logic().ended(code.unwrap_or(-1), now - started_at, now);
            if let (Some(code), WatchdogStep::StartAgain { at }) = (code, step) {
                log::write(format!("problem: Tysha ended with {code}, the watchdog starts it again{}", self.time_until(at)));
            }
            let mut has_waited_for_the_session = false;
            loop {
                let until = match step {
                    WatchdogStep::End => return exit_codes::STOPPED,
                    WatchdogStep::StartAgain { at } if at <= self.now() => break,
                    WatchdogStep::StartAgain { at } => at,
                    WatchdogStep::WaitForTheSession { until } => {
                        has_waited_for_the_session = true;
                        until
                    }
                };
                let milliseconds = ((until - self.now()).max(0.0) * 1000.0).ceil() as u32;
                if self.wait(None, milliseconds) == Some(Woken::Stop) {
                    self.stop_wanted();
                }
                let now = self.now();
                step = self.shared.logic().next(now);
            }
            if has_waited_for_the_session {
                log::write("the session goes on, the watchdog starts Tysha again");
            }
        }
    }

    fn wait_for(&mut self, tysha: &StartedProcess) -> i32 {
        loop {
            match self.wait(Some(tysha.ended()), INFINITE) {
                Some(Woken::Ended) => break,
                // Tysha has heard it too and is stopping: only wait for it.
                Some(Woken::Stop) => self.stop_wanted(),
                Some(Woken::Changed) => {}
                // Windows cannot wait, which does not happen with handles that are open. Not at once again.
                None => thread::sleep(Duration::from_secs(1)),
            }
        }
        // A stop that came together with the end: nothing may start again.
        if !self.is_stop_seen && self.shared.stop.wait(Some(Duration::ZERO)) {
            self.stop_wanted();
        }
        tysha.exit_code()
    }

    /// What came first; None when the time is over.
    fn wait(&self, ended: Option<HANDLE>, milliseconds: u32) -> Option<Woken> {
        let mut handles = Vec::with_capacity(3);
        handles.extend(ended.map(|ended| (ended, Woken::Ended)));
        handles.push((self.shared.wake.handle(), Woken::Changed));
        if !self.is_stop_seen {
            handles.push((self.shared.stop.handle(), Woken::Stop));
        }
        let only: Vec<HANDLE> = handles.iter().map(|(handle, _)| *handle).collect();
        // SAFETY: the events live as long as this, and the process as long as the caller has it.
        let which = unsafe { WaitForMultipleObjects(&only, false, milliseconds) };
        handles.get(which.0.wrapping_sub(WAIT_OBJECT_0.0) as usize).map(|(_, woken)| *woken)
    }

    fn stop_wanted(&mut self) {
        self.is_stop_seen = true;
        self.shared.logic().stop_wanted();
    }

    fn now(&self) -> f64 {
        self.shared.clock.seconds()
    }

    /// When the start is not at once.
    fn time_until(&self, at: f64) -> String {
        let seconds = at - self.now();
        if seconds >= 0.5 { format!(" in {:.0} s", seconds.ceil()) } else { String::new() }
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum Woken {
    Ended,
    Changed,
    Stop,
}

// The window

fn start_window(settings: &Settings, shared: &Arc<Shared>) {
    let (ready, is_ready) = channel::<()>();
    let (shared, title) = (shared.clone(), settings.name);
    let started = thread::Builder::new().name("watchdog window".into()).spawn(move || {
        SHARED.with(|of_window| of_window.set(shared).ok());
        let window = window::register(CLASS, procedure).and_then(|()| window::create(CLASS, title, WINDOW_EX_STYLE(0)));
        if let Err(failure) = window {
            log::write(format!("problem: the watchdog cannot hear the end of the session, {}", failure.message()));
            return;
        }
        drop(ready);
        let mut message = MSG::default();
        // SAFETY: Windows only writes the message, and the message is as Windows has given it.
        while unsafe { GetMessageW(&mut message, None, 0, 0) }.0 > 0 {
            if message.message == WM_CLOSE {
                // Also for a window that Windows itself has made on this thread: taskkill asks only one of them.
                close();
            } else {
                unsafe { DispatchMessageW(&message) };
            }
        }
    });
    if let Err(failure) = started {
        log::write(format!("problem: the watchdog cannot hear the end of the session, {failure}"));
    }
    let _ = is_ready.recv_timeout(Duration::from_secs(5));
}

fn with_shared(work: impl FnOnce(&Shared)) {
    SHARED.with(|shared| {
        if let Some(shared) = shared.get() {
            work(shared);
            shared.wake.set();
        }
    });
}

/// taskkill without /F: Tysha is asked to stop too, as launchctl bootout does on the Mac.
fn close() {
    with_shared(|shared| {
        shared.logic().stop_wanted();
        shared.stop.set();
    });
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        WM_CLOSE => close(),
        WM_QUERYENDSESSION => {
            // Yes at once: the watchdog has nothing to put back.
            with_shared(|shared| shared.logic().session_ending());
            return LRESULT(1);
        }
        WM_ENDSESSION => with_shared(|shared| {
            let now = shared.clock.seconds();
            shared.logic().session_ended(wparam.0 != 0, now);
        }),
        // SAFETY: passes on what Windows has given.
        _ => return unsafe { DefWindowProcW(window, message, wparam, lparam) },
    }
    LRESULT(0)
}
