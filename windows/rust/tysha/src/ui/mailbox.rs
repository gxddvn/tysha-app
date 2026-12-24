//! What has happened to a window of Tysha, one after another. Windows calls the procedures of the windows and the hooks in the
//! middle of other calls, and UI Automation asks on threads of its own: all of them only leave a note here and wake the thread
//! of the window, which does the work when nothing else is going on.

use crate::event::Event;
use std::collections::VecDeque;
use std::sync::{Mutex, MutexGuard, PoisonError};
use windows::Win32::System::Threading::INFINITE;
use windows::Win32::UI::WindowsAndMessaging::{
    DispatchMessageW, MSG, MWMO_INPUTAVAILABLE, MsgWaitForMultipleObjectsEx, PM_REMOVE, PeekMessageW, QS_ALLINPUT,
    TranslateMessage, WM_CLOSE,
};

pub struct Mailbox<N> {
    notes: Mutex<VecDeque<N>>,
    wake: Event,
}

impl<N> Mailbox<N> {
    pub fn new() -> windows::core::Result<Self> {
        Ok(Self { notes: Mutex::new(VecDeque::new()), wake: Event::new(false)? })
    }

    fn notes(&self) -> MutexGuard<'_, VecDeque<N>> {
        self.notes.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// From any thread.
    pub fn leave(&self, note: N) {
        self.notes().push_back(note);
        self.wake.set();
    }

    pub fn next(&self) -> Option<N> {
        self.notes().pop_front()
    }

    /// Forgets what nobody has looked at yet.
    pub fn clear(&self) {
        self.notes().clear();
    }

    /// Waits until there is a note or a message, and gives the messages to the windows of this thread. A request to close any
    /// of them is a note: also for a window that Windows itself has made on this thread, for example that of the input
    /// method.
    pub fn wait(&self, close: impl Fn() -> N) {
        // SAFETY: the event lives as long as this.
        unsafe { MsgWaitForMultipleObjectsEx(Some(&[self.wake.handle()]), INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) };
        let mut message = MSG::default();
        // SAFETY: Windows only writes the message.
        while unsafe { PeekMessageW(&mut message, None, 0, 0, PM_REMOVE) }.as_bool() {
            if message.message == WM_CLOSE {
                self.leave(close());
            } else {
                // SAFETY: the message is as Windows has given it. Translated first: without that Alt+Space would not open the
                // menu of the window of the installation. No other window of Tysha ever has the keyboard.
                unsafe {
                    let _ = TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
            }
        }
    }
}
