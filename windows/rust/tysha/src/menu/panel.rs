//! The small window next to the icon, the same as MenuPanel.cs and MenuPanel.swift.
//!
//! It never becomes the active window, and Tysha never becomes the active program: if Claude lost the keyboard in the middle
//! of a dictation, the dictation could break off. The window has WS_EX_NOACTIVATE, answers a click with MA_NOACTIVATE and is
//! shown without activation; it has no children and does not listen to the keyboard at all, like the menu of the Mac.

use super::bitmap::Bitmap;
use super::mailbox::{Mailbox, Note};
use super::provider::{self, Element, Seen};
use super::text::TextEngine;
use super::{leave, system_look, window};
use crate::log;
use std::cell::{Cell, RefCell};
use std::sync::Arc;
use tysha_core::menu_layout::{Action, Item, Layout, MenuState, Pointer, SHADOW_ROOM, Words, build};
use tysha_core::menu_paint;
use tysha_core::menu_placement::{self, Area};
use tysha_core::raster::{Mask, Pixels};
use windows::Win32::Foundation::{COLORREF, HWND, LPARAM, LRESULT, POINT, SIZE, WPARAM};
use windows::Win32::Graphics::Gdi::{AC_SRC_ALPHA, AC_SRC_OVER, BLENDFUNCTION};
use windows::Win32::UI::Accessibility::{
    HWINEVENTHOOK, SetWinEventHook, UiaReturnRawElementProvider, UiaRootObjectId, UnhookWinEvent,
};
use windows::Win32::UI::Input::KeyboardAndMouse::{
    GetCapture, ReleaseCapture, SetCapture, TME_LEAVE, TRACKMOUSEEVENT, TrackMouseEvent,
};
use windows::Win32::UI::WindowsAndMessaging::{
    CallNextHookEx, DefWindowProcW, DestroyWindow, EVENT_SYSTEM_FOREGROUND, HHOOK, HWND_TOPMOST, MA_NOACTIVATE, MSLLHOOKSTRUCT,
    SWP_NOACTIVATE, SWP_NOMOVE, SWP_NOSIZE, SWP_SHOWWINDOW, SetWindowPos, SetWindowsHookExW, ULW_ALPHA, UnhookWindowsHookEx,
    UpdateLayeredWindow, WH_MOUSE_LL, WINEVENT_OUTOFCONTEXT, WINEVENT_SKIPOWNPROCESS, WM_CLOSE, WM_DESTROY, WM_GETOBJECT,
    WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MBUTTONDOWN, WM_MOUSEACTIVATE, WM_MOUSEMOVE, WM_RBUTTONDOWN, WM_XBUTTONDOWN, WS_EX_LAYERED,
    WS_EX_TOPMOST,
};
use windows::core::{Error, Result};

/// The pointer has left the window. The `windows` crate keeps it with the controls of Windows, which Tysha does not use.
const WM_MOUSELEAVE: u32 = 0x02A3;

thread_local! {
    /// What UI Automation may see of the open menu: the procedure of its window answers with it.
    static SEEN: RefCell<Option<Arc<Seen>>> = const { RefCell::new(None) };
}

pub fn register() -> Result<()> {
    window::register(window::MENU_CLASS, procedure)
}

/// The menu while it is open. Dropped, it is closed.
pub struct Panel {
    window: HWND,
    text: TextEngine,
    seen: Arc<Seen>,
    layout: Layout,
    /// Pixels for one point, as the menu was drawn last.
    scale: f64,
    /// Where the menu is on the screen, without its shadow, in pixels.
    place: Area,
    pointer: Pointer,
    /// Where the pointer is in the menu, in points; None when it is elsewhere.
    pointed_at: Option<(f64, f64)>,
    is_shown: bool,
    mouse_hook: Option<HHOOK>,
    foreground_hook: HWINEVENTHOOK,
}

impl Panel {
    /// `icon` is where the icon is, in pixels of the screen.
    pub fn open(state: &MenuState, icon: Area, mailbox: &Arc<Mailbox>) -> Result<Self> {
        let text = TextEngine::new()?;
        let window = window::create(window::MENU_CLASS, "Tysha", WS_EX_LAYERED | WS_EX_TOPMOST)?;
        let seen = Seen::new(window, mailbox.clone());
        SEEN.set(Some(seen.clone()));
        let mut panel = Self {
            window,
            text,
            seen,
            layout: Layout { width: 0.0, height: 0.0, items: Vec::new(), buttons: Vec::new(), cover: None },
            scale: 1.0,
            place: Area::new(0.0, 0.0, 0.0, 0.0),
            pointer: Pointer::default(),
            pointed_at: None,
            is_shown: false,
            mouse_hook: None,
            foreground_hook: HWINEVENTHOOK::default(),
        };
        panel.draw(state, icon)?;
        panel.watch_for_the_end();
        Ok(panel)
    }

    /// Lays the menu out anew and keeps the side towards the taskbar in its place, next to the icon.
    pub fn draw(&mut self, state: &MenuState, icon: Area) -> Result<()> {
        let scale = system_look::scale();
        let failed: Cell<Option<Error>> = Cell::new(None);
        let text = &self.text;
        let measure = |words: &Words| {
            text.measure(words).unwrap_or_else(|failure| {
                failed.set(Some(failure));
                (0.0, 0.0)
            })
        };
        let mut layout = build(state, &self.pointer, &measure);
        // Another button may have come under the pointer that did not move.
        let over = self.pointed_at.and_then(|(x, y)| layout.button_at(x, y)).map(|button| button.action);
        if over != self.pointer.over {
            self.pointer.over = over;
            layout = build(state, &self.pointer, &measure);
        }
        let write = |words: &Words, at: (f64, f64)| {
            text.write(words, at, scale).unwrap_or_else(|failure| {
                failed.set(Some(failure));
                Mask::empty()
            })
        };
        let pixels = menu_paint::paint(&layout, scale, &write);
        let (screen, work_area) = system_look::screen_of(icon);
        let size = (layout.width * scale, layout.height * scale);
        let place = menu_placement::place(icon, screen, work_area, size, scale, SHADOW_ROOM);
        let elements = elements(&layout, &measure, place, scale);
        if let Some(failure) = failed.take() {
            return Err(failure);
        }
        self.put(&pixels, (place.left - SHADOW_ROOM * scale, place.top - SHADOW_ROOM * scale))?;
        self.seen.update(place, elements);
        (self.layout, self.scale, self.place) = (layout, scale, place);
        Ok(())
    }

    /// The pixels, the size and the place of the window at once, so that nothing is seen in between.
    fn put(&mut self, pixels: &Pixels, at: (f64, f64)) -> Result<()> {
        let (width, height) = (pixels.width as i32, pixels.height as i32);
        let mut bitmap = Bitmap::new(width, height)?;
        bitmap.pixels().copy_from_slice(&pixels.argb);
        let place = POINT { x: at.0.round() as i32, y: at.1.round() as i32 };
        let size = SIZE { cx: width, cy: height };
        let blend = BLENDFUNCTION {
            BlendOp: AC_SRC_OVER as u8,
            BlendFlags: 0,
            SourceConstantAlpha: 255,
            AlphaFormat: AC_SRC_ALPHA as u8,
        };
        // SAFETY: the window is ours, and everything the pointers name lives longer than the calls.
        unsafe {
            UpdateLayeredWindow(
                self.window,
                None,
                Some(&place),
                Some(&size),
                Some(bitmap.context()),
                Some(&POINT::default()),
                COLORREF(0),
                Some(&blend),
                ULW_ALPHA,
            )?;
            if !self.is_shown {
                // Above the taskbar, and without becoming the active window. The only place of Tysha.exe that shows a window.
                let how = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW;
                SetWindowPos(self.window, Some(HWND_TOPMOST), 0, 0, 0, 0, how)?;
                self.is_shown = true;
            }
        }
        Ok(())
    }

    /// Whether a click at this point of the screen closes the menu.
    pub fn closes_on_click(&self, x: i32, y: i32, icon: Area) -> bool {
        menu_placement::closes_on_click(f64::from(x), f64::from(y), self.place, Some(icon))
    }

    /// The pointer has moved over the window, or has left it. True when the menu must be drawn anew.
    pub fn moved(&mut self, to: Option<(i32, i32)>) -> bool {
        self.pointed_at = to.map(|at| self.in_points(at));
        let before = self.pointer;
        self.pointer.over = self.button_at(self.pointed_at);
        // SAFETY: only asks Windows.
        if to.is_none() && unsafe { GetCapture() } != self.window {
            // Gone without holding on to the pointer: the press is over.
            self.pointer.held = None;
        }
        self.pointer != before
    }

    pub fn pressed(&mut self, at: (i32, i32)) {
        self.moved(Some(at));
        self.pointer.held = self.pointer.over;
    }

    /// The button that was clicked: the press began on it and ended on it.
    pub fn released(&mut self, at: (i32, i32)) -> Option<Action> {
        self.moved(Some(at));
        let held = self.pointer.held.take();
        held.filter(|_| held == self.pointer.over)
    }

    fn button_at(&self, at: Option<(f64, f64)>) -> Option<Action> {
        at.and_then(|(x, y)| self.layout.button_at(x, y)).map(|button| button.action)
    }

    fn in_points(&self, at: (i32, i32)) -> (f64, f64) {
        (f64::from(at.0) / self.scale - SHADOW_ROOM, f64::from(at.1) / self.scale - SHADOW_ROOM)
    }

    /// A click anywhere else, another program or another desktop closes the menu.
    fn watch_for_the_end(&mut self) {
        // SAFETY: both procedures are functions of this program, and Drop takes the hooks away. Windows calls them on this
        // thread while it reads its messages, which it always does.
        unsafe {
            match SetWindowsHookExW(WH_MOUSE_LL, Some(mouse_happened), window::instance().ok(), 0) {
                Ok(hook) => self.mouse_hook = Some(hook),
                Err(failure) => {
                    log::write(format!("problem: the menu will not close by a click elsewhere, {}", failure.message()))
                }
            }
            self.foreground_hook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND,
                EVENT_SYSTEM_FOREGROUND,
                None,
                Some(foreground_changed),
                0,
                0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS,
            );
        }
    }
}

impl Drop for Panel {
    fn drop(&mut self) {
        self.seen.clear();
        // SAFETY: the hooks and the window are of this thread, and nobody uses them after this.
        unsafe {
            if let Some(hook) = self.mouse_hook {
                let _ = UnhookWindowsHookEx(hook);
            }
            if !self.foreground_hook.is_invalid() {
                let _ = UnhookWinEvent(self.foreground_hook);
            }
            let _ = DestroyWindow(self.window);
        }
        SEEN.set(None);
    }
}

/// The buttons, and the words that are not on a button: those are its name already.
fn elements(layout: &Layout, measure: &dyn Fn(&Words) -> (f64, f64), place: Area, scale: f64) -> Vec<Element> {
    let on_screen = |area: Area| {
        Area::new(
            place.left + area.left * scale,
            place.top + area.top * scale,
            place.left + area.right * scale,
            place.top + area.bottom * scale,
        )
    };
    let words = layout.items.iter().filter_map(|item| match item {
        Item::Words { words, x, y, .. } if !layout.buttons.iter().any(|button| button.area.contains(*x + 1.0, *y + 1.0)) => {
            let (width, height) = measure(words);
            Some((words.text.clone(), Area::new(*x, *y, x + width, y + height)))
        }
        _ => None,
    });
    let words = words.enumerate().map(|(index, (name, area))| Element {
        id: 100 + index as i32,
        name,
        help: String::new(),
        is_chosen: false,
        area: on_screen(area),
        action: None,
    });
    let buttons = layout.buttons.iter().map(|button| Element {
        id: id(button.action),
        name: button.name.clone(),
        help: button.help.clone(),
        is_chosen: button.is_chosen,
        area: on_screen(button.area),
        action: Some(button.action),
    });
    words.chain(buttons).collect()
}

fn id(action: Action) -> i32 {
    match action {
        Action::Theme => 1,
        Action::Details => 2,
        Action::Languages => 3,
        // One button with two faces.
        Action::Pause | Action::Resume => 4,
        Action::Quit => 5,
        Action::Choose(language) => 10 + language as i32,
    }
}

/// Windows calls it for every button of the mouse anywhere, and the pointer waits for the answer: it only leaves a note.
unsafe extern "system" fn mouse_happened(code: i32, message: WPARAM, data: LPARAM) -> LRESULT {
    if code >= 0 && [WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_MBUTTONDOWN, WM_XBUTTONDOWN].contains(&(message.0 as u32)) {
        // SAFETY: with these messages Windows gives this structure.
        let point = unsafe { (*(data.0 as *const MSLLHOOKSTRUCT)).pt };
        leave(Note::ClickedAnywhere(point.x, point.y));
    }
    // SAFETY: passes on what Windows has given.
    unsafe { CallNextHookEx(None, code, message, data) }
}

unsafe extern "system" fn foreground_changed(_: HWINEVENTHOOK, _: u32, _: HWND, _: i32, _: i32, _: u32, _: u32) {
    leave(Note::ForegroundChanged);
}

/// The two signed numbers of 16 bits in which Windows gives a point.
fn point(lparam: LPARAM) -> (i32, i32) {
    (i32::from(lparam.0 as u16 as i16), i32::from((lparam.0 >> 16) as u16 as i16))
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
        WM_MOUSEMOVE => {
            let mut leaving = TRACKMOUSEEVENT {
                cbSize: size_of::<TRACKMOUSEEVENT>() as u32,
                dwFlags: TME_LEAVE,
                hwndTrack: window,
                dwHoverTime: 0,
            };
            // SAFETY: the structure knows its size. Asked again with every move: Windows forgets it once it has told.
            let _ = unsafe { TrackMouseEvent(&mut leaving) };
            let (x, y) = point(lparam);
            leave(Note::Moved(x, y));
        }
        WM_MOUSELEAVE => leave(Note::Left),
        WM_LBUTTONDOWN => {
            // SAFETY: the window is of this thread. Holds the pointer, not the keyboard, until the button comes up.
            unsafe { SetCapture(window) };
            let (x, y) = point(lparam);
            leave(Note::Pressed(x, y));
        }
        WM_LBUTTONUP => {
            // SAFETY: lets go of what WM_LBUTTONDOWN has taken.
            let _ = unsafe { ReleaseCapture() };
            let (x, y) = point(lparam);
            leave(Note::Released(x, y));
        }
        WM_CLOSE => leave(Note::CloseRequested),
        WM_GETOBJECT if lparam.0 as i32 == UiaRootObjectId => {
            if let Some(seen) = SEEN.with_borrow(Clone::clone) {
                // SAFETY: Windows has asked this window, and the answer counts its own references.
                return unsafe { UiaReturnRawElementProvider(window, wparam, lparam, &provider::root(&seen)) };
            }
            // SAFETY: passes on what Windows has given.
            return unsafe { DefWindowProcW(window, message, wparam, lparam) };
        }
        WM_DESTROY => {
            // SAFETY: how UI Automation is told that the window is going, so that it lets go of the provider.
            unsafe { UiaReturnRawElementProvider(window, WPARAM(0), LPARAM(0), None) };
        }
        // SAFETY: passes on what Windows has given.
        _ => return unsafe { DefWindowProcW(window, message, wparam, lparam) },
    }
    LRESULT(0)
}
