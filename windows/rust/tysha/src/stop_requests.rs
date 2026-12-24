//! Lets Tysha put everything back before it ends, like StopSignals.swift: on taskkill without /F, when the owner logs off or
//! turns the computer off, and when the installation or the watchdog sets the stop event. The same as StopRequests.cs, without
//! Ctrl+C: Tysha.exe has no console. Windows tells the first two only to a window, so Tysha has one of its own, on a thread of
//! its own. The window is never shown and cannot be activated: it only hears messages.
//!
//! taskkill asks only one window of a program, and which one is its own business. So a request to close any window of Tysha is
//! one to stop: this thread and the thread of the menu both pass it on.
//!
//! At the end of the session Windows waits for every program about 5 s before it offers the owner to close it. Tysha uses that
//! time for its one try, as the Mac does when launchd stops it (DM-RES-003). taskkill /F and a crash give no time at all: then
//! the mark on the disk lets the next run put the headphones back.

use crate::dictation_driver::Driver;
use crate::event::Event;
use crate::log;
use crate::ui::window;
use std::cell::OnceCell;
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::channel;
use std::thread;
use std::time::Duration;
use tysha_core::settings::Settings;
use tysha_core::watchdog::exit_codes;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows::Win32::System::Shutdown::ShutdownBlockReasonCreate;
use windows::Win32::UI::WindowsAndMessaging::{
    DefWindowProcW, DispatchMessageW, GetMessageW, MSG, WINDOW_EX_STYLE, WM_CLOSE, WM_ENDSESSION, WM_QUERYENDSESSION,
};
use windows::core::{PCWSTR, w};

/// The checks on GitHub find the running Tysha by it.
const CLASS: PCWSTR = w!("Tysha.StopRequests");

static IS_END_OF_SESSION: AtomicBool = AtomicBool::new(false);

thread_local! {
    static REQUESTS: OnceCell<StopRequests> = const { OnceCell::new() };
}

#[derive(Clone)]
pub struct StopRequests {
    driver: Driver,
    is_asked: Arc<AtomicBool>,
    quit_time: Duration,
}

impl StopRequests {
    /// How the program ends after the one try: 2 when Windows ends the session, otherwise 0. If another program or the owner
    /// cancels that end, the watchdog starts Tysha again (DM-APP-006).
    pub fn exit_code() -> i32 {
        if IS_END_OF_SESSION.load(Ordering::SeqCst) { exit_codes::END_OF_SESSION } else { exit_codes::STOPPED }
    }

    /// Returns when the window is there, or cannot be.
    pub fn hear(settings: &Settings, driver: Driver) -> Self {
        let requests = Self {
            driver,
            is_asked: Arc::new(AtomicBool::new(false)),
            quit_time: Duration::from_secs_f64(settings.quit_seconds),
        };
        let of_event = requests.clone();
        let heard = Event::named(settings.stop_event_name).map_err(|failure| failure.message()).and_then(|event| {
            let wait = move || {
                event.wait(None);
                of_event.stop();
            };
            thread::Builder::new().name("stop event".into()).spawn(wait).map_err(|failure| failure.to_string())
        });
        if let Err(failure) = heard {
            log::write(format!("problem: cannot hear the installation, {failure}"));
        }

        let (ready, is_ready) = channel::<()>();
        let of_window = requests.clone();
        let started = thread::Builder::new().name("stop requests".into()).spawn(move || {
            REQUESTS.with(|requests| requests.set(of_window.clone()).ok());
            let window = window::register(CLASS, procedure).and_then(|()| window::create(CLASS, "Tysha", WINDOW_EX_STYLE(0)));
            if let Err(failure) = window {
                log::write(format!(
                    "problem: cannot hear the end of the session, the next run will put the headphones back, {}",
                    failure.message()
                ));
                return;
            }
            drop(ready);
            let mut message = MSG::default();
            // SAFETY: Windows only writes the message, and the message is as Windows has given it.
            while unsafe { GetMessageW(&mut message, None, 0, 0) }.0 > 0 {
                // Also for a window that Windows itself has made on this thread, for example that of the input method.
                if message.message == WM_CLOSE {
                    of_window.stop();
                } else {
                    unsafe { DispatchMessageW(&message) };
                }
            }
        });
        if let Err(failure) = started {
            log::write(format!("problem: cannot hear the end of the session, {failure}"));
        }
        let _ = is_ready.recv_timeout(Duration::from_secs(5));
        requests
    }

    /// The first request starts the one try; later ones only wait for it. The log does not say which request it was, the same
    /// as on the Mac.
    pub fn stop(&self) {
        if !self.is_asked.swap(true, Ordering::SeqCst) {
            self.driver.quit();
        }
    }

    fn end_of_session(&self) {
        IS_END_OF_SESSION.store(true, Ordering::SeqCst);
        self.stop();
        self.driver.stopped.wait(Some(self.quit_time));
    }
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let asked = |ask: fn(&StopRequests)| {
        REQUESTS.with(|requests| {
            if let Some(requests) = requests.get() {
                ask(requests);
            }
        });
    };
    match message {
        // taskkill without /F. Not the default: that would destroy the window, and Tysha would no longer hear the end of the
        // session.
        WM_CLOSE => asked(StopRequests::stop),
        WM_QUERYENDSESSION => {
            // Now, while Discord is still there: at WM_ENDSESSION it may be ending too.
            // SAFETY: the window belongs to this thread, and Windows copies the text.
            let _ = unsafe { ShutdownBlockReasonCreate(window, w!("Tysha is turning the headphones in Discord back on")) };
            asked(StopRequests::end_of_session);
            return LRESULT(1);
        }
        WM_ENDSESSION => {
            if wparam.0 != 0 {
                asked(StopRequests::end_of_session);
            }
        }
        // SAFETY: passes on what Windows has given.
        _ => return unsafe { DefWindowProcW(window, message, wparam, lparam) },
    }
    LRESULT(0)
}
