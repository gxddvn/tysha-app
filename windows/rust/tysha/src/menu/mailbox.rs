//! What has happened to the icon and the menu, one after another. Windows calls the procedures of the windows and the hooks
//! in the middle of other calls, and UI Automation asks on threads of its own: all of them only leave a note here and wake
//! the thread of the menu, which does the work when nothing else is going on.

use crate::event::Event;
use std::collections::VecDeque;
use std::sync::{Mutex, MutexGuard, PoisonError};
use tysha_core::menu_layout::Action;
use tysha_core::status::Status;

#[derive(Clone, Debug)]
pub enum Note {
    /// The message about the icon, as Windows has sent it.
    Icon {
        wparam: usize,
        lparam: isize,
    },
    /// Explorer has started again, and the icon is gone.
    TaskbarCreated,
    /// Windows has changed its colours.
    ThemeChanged,
    /// The pointer over the window of the menu, in its pixels.
    Moved(i32, i32),
    Left,
    Pressed(i32, i32),
    Released(i32, i32),
    /// A button of the mouse went down anywhere, in pixels of the screen.
    ClickedAnywhere(i32, i32),
    /// Another program has become the active one.
    ForegroundChanged,
    /// Narrator, or the check on GitHub, has pressed a button.
    Invoked(Action),
    Status(Status),
    /// Somebody has asked a window of this thread to close.
    CloseRequested,
}

pub struct Mailbox {
    notes: Mutex<VecDeque<Note>>,
    pub wake: Event,
}

impl Mailbox {
    pub fn new() -> windows::core::Result<Self> {
        Ok(Self { notes: Mutex::new(VecDeque::new()), wake: Event::new(false)? })
    }

    fn notes(&self) -> MutexGuard<'_, VecDeque<Note>> {
        self.notes.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// From any thread.
    pub fn leave(&self, note: Note) {
        self.notes().push_back(note);
        self.wake.set();
    }

    pub fn next(&self) -> Option<Note> {
        self.notes().pop_front()
    }
}
