//! What can happen to the icon and the menu.

use tysha_core::menu_layout::Action;
use tysha_core::status::Status;

pub type Mailbox = crate::ui::mailbox::Mailbox<Note>;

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
