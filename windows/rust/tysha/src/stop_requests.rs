//! Lets Tysha end in order: on taskkill without /F, when the owner logs off or turns the computer off, and when the
//! installation or the watchdog sets the stop event. Windows tells the first two only to a window, so Tysha has one of its
//! own, on a thread of its own. The window is never shown and cannot be activated: it only hears messages. The same as
//! StopRequests.cs, but without the one try to put the headphones back, which comes with the logic of a dictation.

use crate::event::Event;
use crate::launch::STOPPED;
use crate::log;
use crate::menu::window;
use std::cell::OnceCell;
use std::sync::mpsc::{Sender, channel};
use std::thread;
use std::time::Duration;
use tysha_core::settings::Settings;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows::Win32::System::Threading::{INFINITE, WaitForSingleObject};
use windows::Win32::UI::WindowsAndMessaging::{
    DefWindowProcW, DispatchMessageW, GetMessageW, MSG, WINDOW_EX_STYLE, WM_CLOSE, WM_ENDSESSION, WM_QUERYENDSESSION,
};
use windows::core::{PCWSTR, w};

/// The checks on GitHub find the running Tysha by it.
const CLASS: PCWSTR = w!("Tysha.StopRequests");
/// The same as ExitCodes.EndOfSession: if somebody cancels that end, the watchdog starts Tysha again.
const END_OF_SESSION: u8 = 2;

thread_local! {
    static STOP: OnceCell<Sender<u8>> = const { OnceCell::new() };
}

fn ask_to_stop(code: u8) {
    STOP.with(|stop| {
        if let Some(stop) = stop.get() {
            let _ = stop.send(code);
        }
    });
}

/// `stop` gets how the program must end. Returns when the window is there, or cannot be.
pub fn hear(settings: &Settings, stop: Sender<u8>) {
    match Event::named(settings.stop_event_name) {
        Ok(event) => {
            let stop = stop.clone();
            let _ = thread::Builder::new().name("stop event".into()).spawn(move || {
                // SAFETY: the event lives as long as this thread.
                unsafe { WaitForSingleObject(event.handle(), INFINITE) };
                let _ = stop.send(STOPPED);
            });
        }
        Err(failure) => log::write(format!("problem: cannot hear the installation, {}", failure.message())),
    }
    let (ready, is_ready) = channel::<()>();
    let _ = thread::Builder::new().name("stop requests".into()).spawn(move || {
        STOP.with(|of_window| of_window.set(stop).ok());
        let window = window::register(CLASS, procedure).and_then(|()| window::create(CLASS, "Tysha", WINDOW_EX_STYLE(0)));
        if let Err(failure) = window {
            log::write(format!("problem: cannot hear the end of the session, {}", failure.message()));
            return;
        }
        drop(ready);
        let mut message = MSG::default();
        // SAFETY: Windows only writes the message, and the message is as Windows has given it.
        while unsafe { GetMessageW(&mut message, None, 0, 0) }.0 > 0 {
            // Also for a window that Windows itself has made on this thread, for example that of the input method.
            if message.message == WM_CLOSE {
                ask_to_stop(STOPPED);
            } else {
                unsafe { DispatchMessageW(&message) };
            }
        }
    });
    let _ = is_ready.recv_timeout(Duration::from_secs(5));
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        // taskkill without /F. Not the default: that would destroy the window.
        WM_CLOSE => ask_to_stop(STOPPED),
        WM_QUERYENDSESSION => {
            ask_to_stop(END_OF_SESSION);
            return LRESULT(1);
        }
        WM_ENDSESSION if wparam.0 != 0 => ask_to_stop(END_OF_SESSION),
        // SAFETY: passes on what Windows has given.
        _ => return unsafe { DefWindowProcW(window, message, wparam, lparam) },
    }
    LRESULT(0)
}
