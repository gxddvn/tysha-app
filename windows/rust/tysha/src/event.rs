//! An event of Windows: one thread waits for it, another one sets it.

use std::time::Duration;
use windows::Win32::Foundation::{CloseHandle, HANDLE, WAIT_OBJECT_0};
use windows::Win32::System::Threading::{CreateEventW, INFINITE, ResetEvent, SetEvent, WaitForSingleObject};
use windows::core::HSTRING;

/// Closed when dropped.
pub struct Event(HANDLE);

// SAFETY: a handle of an event may be used from any thread.
unsafe impl Send for Event {}
unsafe impl Sync for Event {}

impl Event {
    pub fn new(stays_set: bool) -> windows::core::Result<Self> {
        // SAFETY: only asks Windows for a new event.
        unsafe { CreateEventW(None, stays_set, false, None) }.map(Self)
    }

    /// The one of this name, which other programs may set or wait for; it stays set.
    pub fn named(name: &str) -> windows::core::Result<Self> {
        // SAFETY: the name lives longer than the call.
        unsafe { CreateEventW(None, true, false, &HSTRING::from(name)) }.map(Self)
    }

    pub fn handle(&self) -> HANDLE {
        self.0
    }

    pub fn set(&self) {
        // SAFETY: the handle is open as long as this event lives.
        let _ = unsafe { SetEvent(self.0) };
    }

    /// For one that stays set.
    pub fn reset(&self) {
        // SAFETY: as above.
        let _ = unsafe { ResetEvent(self.0) };
    }

    /// Whether it was set in this time; None waits for ever.
    pub fn wait(&self, longest: Option<Duration>) -> bool {
        // SAFETY: as above.
        unsafe { WaitForSingleObject(self.0, longest.map_or(INFINITE, |time| time.as_millis() as u32)) == WAIT_OBJECT_0 }
    }
}

impl Drop for Event {
    fn drop(&mut self) {
        // SAFETY: nobody uses the handle after this.
        let _ = unsafe { CloseHandle(self.0) };
    }
}
