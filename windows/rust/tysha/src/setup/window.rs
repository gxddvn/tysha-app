//! The window of the installation as Windows knows it: how it is made and shown, and what happens to it. It is the only window
//! of Tysha that may become the active one and have the keyboard, and only opened_by_hand.rs gets to it: the Tysha that turns
//! off the headphones must never show one, or Claude would lose the keyboard. core/tests/program_boundary.rs checks both.

use crate::ui::mailbox;
use crate::ui::provider::{self, Seen};
use crate::ui::window::{WM_MOUSELEAVE, instance, point, tell_when_it_leaves};
use std::cell::RefCell;
use std::sync::Arc;
use tysha_core::menu_placement::Area;
use tysha_core::setup_layout::Action;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, RECT, WPARAM};
use windows::Win32::UI::Accessibility::{UiaReturnRawElementProvider, UiaRootObjectId};
use windows::Win32::UI::Input::KeyboardAndMouse::{
    GetKeyState, ReleaseCapture, SetCapture, VIRTUAL_KEY, VK_ESCAPE, VK_RETURN, VK_SHIFT, VK_SPACE, VK_TAB,
};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, GetWindowRect, HTCAPTION, HTCLIENT, HTNOWHERE, IDC_ARROW, IDI_APPLICATION, LoadCursorW,
    LoadIconW, RegisterClassExW, SC_KEYMENU, SW_SHOWNORMAL, ShowWindow, WM_CLOSE, WM_DESTROY, WM_GETOBJECT, WM_KEYDOWN,
    WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MOUSEMOVE, WM_MOVE, WM_NCHITTEST, WM_SYSCOMMAND, WNDCLASSEXW, WS_EX_APPWINDOW,
    WS_EX_LAYERED, WS_MINIMIZEBOX, WS_POPUP, WS_SYSMENU,
};
use windows::core::{Error, PCWSTR, Result, w};

/// The check on GitHub finds the window by it.
const CLASS: PCWSTR = w!("Tysha.Setup");

pub type Mailbox = mailbox::Mailbox<Note>;

pub enum Note {
    /// The pointer over the window, in its pixels.
    Moved(i32, i32),
    Left,
    Pressed(i32, i32),
    Released(i32, i32),
    Key(Key),
    /// Narrator, or the check on GitHub, has pressed a button.
    Invoked(Action),
    /// Narrator has brought the keyboard to a button.
    Focused(Action),
    /// The person has moved the window.
    Placed,
    /// Alt+F4, or Close on the taskbar.
    Close,
    /// The work that a page only tells about is over.
    WorkIsDone,
}

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Key {
    Tab { is_back: bool },
    Enter,
    Space,
    Escape,
}

/// What the procedure of the window has to know at once.
struct Here {
    mailbox: Arc<Mailbox>,
    seen: Arc<Seen>,
    /// In pixels of the window.
    panel: Area,
    buttons: Vec<Area>,
}

thread_local! {
    static HERE: RefCell<Option<Here>> = const { RefCell::new(None) };
}

/// Made, but not shown.
pub fn create() -> Result<HWND> {
    // SAFETY: the names are constants of this program and the procedure one of its functions.
    unsafe {
        let program = instance()?;
        let class = WNDCLASSEXW {
            cbSize: size_of::<WNDCLASSEXW>() as u32,
            lpfnWndProc: Some(procedure),
            hInstance: program,
            // The icon of Tysha.exe has the number of IDI_APPLICATION (build.rs).
            hIcon: LoadIconW(Some(program), IDI_APPLICATION).unwrap_or_default(),
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            lpszClassName: CLASS,
            ..Default::default()
        };
        if RegisterClassExW(&class) == 0 {
            return Err(Error::from_thread());
        }
        // The page draws its own edge, corners and shadow.
        let style = WS_POPUP | WS_SYSMENU | WS_MINIMIZEBOX;
        CreateWindowExW(WS_EX_APPWINDOW | WS_EX_LAYERED, CLASS, w!("Tysha"), style, 0, 0, 0, 0, None, None, Some(program), None)
    }
}

/// From now on the window answers.
pub fn listen(mailbox: Arc<Mailbox>, seen: Arc<Seen>) {
    HERE.set(Some(Here { mailbox, seen, panel: Area::default(), buttons: Vec::new() }));
}

pub fn stop_listening() {
    HERE.set(None);
}

/// Where a page and its buttons are now, in pixels of the window.
pub fn set_places(panel: Area, buttons: Vec<Area>) {
    HERE.with_borrow_mut(|here| {
        if let Some(here) = here {
            (here.panel, here.buttons) = (panel, buttons);
        }
    });
}

pub fn show(window: HWND) {
    // SAFETY: the window is ours. It becomes the active one, as any window of a program that a person has just opened.
    let _ = unsafe { ShowWindow(window, SW_SHOWNORMAL) };
}

/// In pixels of the screen, with its shadow.
pub fn place(window: HWND) -> Option<Area> {
    let mut rect = RECT::default();
    // SAFETY: Windows only writes the rectangle.
    unsafe { GetWindowRect(window, &mut rect) }.ok()?;
    Some(crate::ui::system_look::area(rect))
}

fn leave(note: Note) {
    HERE.with_borrow(|here| {
        if let Some(here) = here {
            here.mailbox.leave(note);
        }
    });
}

/// A button, or a place to move the window by: anywhere else on the page.
fn what_is_at(window: HWND, at: (i32, i32)) -> u32 {
    let Some(place) = place(window) else { return HTNOWHERE };
    let (x, y) = (f64::from(at.0) - place.left, f64::from(at.1) - place.top);
    HERE.with_borrow(|here| match here {
        Some(here) if here.buttons.iter().any(|button| button.contains(x, y)) => HTCLIENT,
        Some(here) if here.panel.contains(x, y) => HTCAPTION,
        _ => HTNOWHERE,
    })
}

fn key(code: WPARAM, data: LPARAM) -> Option<Key> {
    // A key that is held down since the page before must not answer this one.
    let is_repeated = data.0 & 1 << 30 != 0;
    Some(match VIRTUAL_KEY(code.0 as u16) {
        // SAFETY: only asks Windows.
        VK_TAB => Key::Tab { is_back: unsafe { GetKeyState(i32::from(VK_SHIFT.0)) } < 0 },
        _ if is_repeated => return None,
        VK_RETURN => Key::Enter,
        VK_SPACE => Key::Space,
        VK_ESCAPE => Key::Escape,
        _ => return None,
    })
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let (x, y) = point(lparam);
    match message {
        WM_NCHITTEST => return LRESULT(what_is_at(window, (x, y)) as isize),
        WM_MOUSEMOVE => {
            tell_when_it_leaves(window);
            leave(Note::Moved(x, y));
        }
        WM_MOUSELEAVE => leave(Note::Left),
        WM_LBUTTONDOWN => {
            // SAFETY: the window is of this thread. Holds the pointer until the button comes up.
            unsafe { SetCapture(window) };
            leave(Note::Pressed(x, y));
        }
        WM_LBUTTONUP => {
            // SAFETY: lets go of what WM_LBUTTONDOWN has taken.
            let _ = unsafe { ReleaseCapture() };
            leave(Note::Released(x, y));
        }
        WM_KEYDOWN => {
            if let Some(key) = key(wparam, lparam) {
                leave(Note::Key(key));
            }
        }
        // Alt alone would wait for a letter of a menu, and this window has none.
        WM_SYSCOMMAND if wparam.0 as u32 & 0xFFF0 == SC_KEYMENU && lparam.0 == 0 => {}
        WM_MOVE => leave(Note::Placed),
        // Not the default, which would destroy the window: whoever has asked closes it.
        WM_CLOSE => leave(Note::Close),
        WM_GETOBJECT if lparam.0 as i32 == UiaRootObjectId => {
            let seen = HERE.with_borrow(|here| here.as_ref().map(|here| here.seen.clone()));
            // SAFETY: Windows has asked this window, and the answer counts its own references.
            return match seen {
                Some(seen) => unsafe { UiaReturnRawElementProvider(window, wparam, lparam, &provider::root(&seen)) },
                None => unsafe { DefWindowProcW(window, message, wparam, lparam) },
            };
        }
        WM_DESTROY => {
            // SAFETY: how UI Automation is told that the window is going, so that it lets go of the provider.
            unsafe { UiaReturnRawElementProvider(window, WPARAM(0), LPARAM(0), None) };
        }
        // SAFETY: passes on what Windows has given. Moving the window is done in here.
        _ => return unsafe { DefWindowProcW(window, message, wparam, lparam) },
    }
    LRESULT(0)
}
