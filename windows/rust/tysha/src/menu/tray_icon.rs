//! The icon next to the clock, through Shell_NotifyIcon of Windows. Its messages come to a hidden window of its own on the
//! thread of the menu. A click only says where the icon is: what opens is the business of the menu. The same as TrayIcon.cs.

use super::leave;
use super::note::Note;
use crate::log;
use crate::ui::window;
use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::{Mutex, MutexGuard, PoisonError};
use std::time::{Duration, Instant};
use tysha_core::menu_icon;
use tysha_core::menu_placement::Area;
use tysha_core::status::Mood;
use tysha_core::theme::Theme;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, WPARAM};
use windows::Win32::UI::Shell::{
    NIF_ICON, NIF_MESSAGE, NIF_SHOWTIP, NIF_TIP, NIM_ADD, NIM_DELETE, NIM_MODIFY, NIM_SETVERSION, NOTIFY_ICON_MESSAGE,
    NOTIFYICON_VERSION_4, NOTIFYICONDATAW, NOTIFYICONIDENTIFIER, Shell_NotifyIconGetRect, Shell_NotifyIconW,
};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateIconFromResourceEx, DefWindowProcW, DestroyIcon, GetCursorPos, GetSystemMetrics, HICON, LR_DEFAULTCOLOR,
    RegisterWindowMessageW, SM_CXSMICON, WINDOW_EX_STYLE, WM_CLOSE, WM_CONTEXTMENU, WM_LBUTTONUP, WM_RBUTTONUP, WM_SETTINGCHANGE,
};
use windows::core::{PCWSTR, Result, w};

/// WM_APP + 1: how Windows tells about the icon. The checks on GitHub send it too, to open the menu without the taskbar.
const CALLBACK_MESSAGE: u32 = 0x8001;
const ID: u32 = 1;
/// NIN_SELECT and NINF_KEY with it: a click, or Enter on the icon.
const SELECTED: u32 = 0x0400;
const KEY_SELECTED: u32 = 0x0401;

/// The message that explorer sends to every window when it starts again, for example after a crash: then the icon is gone.
static TASKBAR_CREATED: AtomicU32 = AtomicU32::new(0);

/// The icon as Windows has it. The end of the program takes it away from another thread.
struct Added {
    /// The window of the icon that is next to the clock now.
    window: Option<isize>,
    /// For good: a status that comes later must not add the icon again.
    is_removed: bool,
}

static ADDED: Mutex<Added> = Mutex::new(Added { window: None, is_removed: false });

fn added() -> MutexGuard<'static, Added> {
    ADDED.lock().unwrap_or_else(PoisonError::into_inner)
}

/// Takes the icon away, so that none is left next to the clock when Tysha ends. Safe from any thread and more than once.
pub fn remove() {
    let mut added = added();
    added.is_removed = true;
    if let Some(window) = added.window.take() {
        notify(NIM_DELETE, &data(HWND(window as *mut _), HICON::default(), ""));
    }
}

pub struct TrayIcon {
    window: HWND,
    picture: HICON,
    tip: String,
    /// Whether Windows speaks to the icon as Windows Vista and later do. If not, it sends plain clicks.
    is_version_4: bool,
    last_click: Option<Instant>,
}

impl TrayIcon {
    pub fn new() -> Result<Self> {
        // SAFETY: only asks Windows for the number of a message.
        TASKBAR_CREATED.store(unsafe { RegisterWindowMessageW(w!("TaskbarCreated")) }, Ordering::Relaxed);
        window::register(window::TRAY_CLASS, procedure)?;
        let window = window::create(window::TRAY_CLASS, "Tysha", WINDOW_EX_STYLE(0))?;
        Ok(Self { window, picture: HICON::default(), tip: String::new(), is_version_4: false, last_click: None })
    }

    /// `taskbar` is the theme of the taskbar, `tip` what Windows shows when the pointer rests on the icon.
    pub fn show(&mut self, mood: Mood, taskbar: Theme, tip: &str) {
        let old = self.picture;
        match draw(mood, taskbar) {
            Ok(picture) => self.picture = picture,
            Err(failure) => {
                log::write(format!("problem: cannot draw the icon next to the clock, {}", failure.message()));
                return;
            }
        }
        self.tip = tip.to_owned();
        let is_added = added().window.is_some();
        if !is_added || !notify(NIM_MODIFY, &self.data()) {
            self.add();
        }
        if !old.is_invalid() {
            // SAFETY: the icon next to the clock has the new picture by now, nobody uses the old one.
            let _ = unsafe { DestroyIcon(old) };
        }
    }

    pub fn add(&mut self) {
        {
            let mut added = added();
            if added.is_removed {
                return;
            }
            added.window = notify(NIM_ADD, &self.data()).then_some(self.window.0 as isize);
            if added.window.is_none() {
                // Explorer is not there yet, and TaskbarCreated will come.
                log::write("problem: the icon next to the clock could not be added, waiting for the taskbar");
                return;
            }
        }
        let mut version = self.data();
        version.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        self.is_version_4 = notify(NIM_SETVERSION, &version);
        if !self.is_version_4 {
            log::write("problem: Windows speaks to the icon next to the clock in the old way, a click is taken from the mouse");
        }
    }

    /// Where the icon is now, in pixels; None when Windows does not say, for example while it is hidden under the arrow.
    pub fn place(&self) -> Option<Area> {
        let identifier = NOTIFYICONIDENTIFIER {
            cbSize: size_of::<NOTIFYICONIDENTIFIER>() as u32,
            hWnd: self.window,
            uID: ID,
            ..Default::default()
        };
        // SAFETY: the structure lives longer than the call.
        unsafe { Shell_NotifyIconGetRect(&identifier) }.ok().map(super::system_look::area)
    }

    /// The point of the icon, in pixels, if this message is a click with any button, or Enter on it.
    pub fn clicked(&mut self, wparam: usize, lparam: isize) -> Option<(f64, f64)> {
        let happened = lparam as u32 & 0xFFFF;
        let is_click = if self.is_version_4 {
            [SELECTED, KEY_SELECTED, WM_CONTEXTMENU].contains(&happened)
        } else {
            [WM_LBUTTONUP, WM_RBUTTONUP].contains(&happened)
        };
        if !is_click {
            return None;
        }
        // Windows may tell one press of Enter twice, or a click and then Enter: one is enough.
        if self.last_click.is_some_and(|last| last.elapsed() < Duration::from_millis(150)) {
            return None;
        }
        self.last_click = Some(Instant::now());
        if self.is_version_4 {
            // Two signed numbers of 16 bits.
            return Some((f64::from(wparam as u16 as i16), f64::from((wparam >> 16) as u16 as i16)));
        }
        // The old way does not tell where the icon is, so the pointer does.
        let mut pointer = POINT::default();
        // SAFETY: Windows only writes the point.
        unsafe { GetCursorPos(&mut pointer) }.ok()?;
        Some((f64::from(pointer.x), f64::from(pointer.y)))
    }

    fn data(&self) -> NOTIFYICONDATAW {
        data(self.window, self.picture, &self.tip)
    }
}

impl Drop for TrayIcon {
    fn drop(&mut self) {
        remove();
        if !self.picture.is_invalid() {
            // SAFETY: the icon is gone from the taskbar.
            let _ = unsafe { DestroyIcon(self.picture) };
        }
    }
}

fn data(window: HWND, picture: HICON, tip: &str) -> NOTIFYICONDATAW {
    let mut data = NOTIFYICONDATAW {
        cbSize: size_of::<NOTIFYICONDATAW>() as u32,
        hWnd: window,
        uID: ID,
        uFlags: NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
        uCallbackMessage: CALLBACK_MESSAGE,
        hIcon: picture,
        ..Default::default()
    };
    data.szTip = in_a_tip(tip);
    data
}

/// At most 127 letters, and a zero.
fn in_a_tip(tip: &str) -> [u16; 128] {
    let mut letters: Vec<u16> = tip.encode_utf16().collect();
    if letters.len() > 127 {
        letters.truncate(126);
        letters.push('…' as u16);
    }
    let mut place = [0; 128];
    place[..letters.len()].copy_from_slice(&letters);
    place
}

fn notify(what: NOTIFY_ICON_MESSAGE, data: &NOTIFYICONDATAW) -> bool {
    // SAFETY: the structure knows its size and lives longer than the call.
    unsafe { Shell_NotifyIconW(what, data) }.as_bool()
}

/// At the size of a small icon of Windows, for its scale: 16 pixels at 100 %, 24 at 150 %.
fn draw(mood: Mood, taskbar: Theme) -> Result<HICON> {
    // SAFETY: only asks Windows for a number.
    let size = match unsafe { GetSystemMetrics(SM_CXSMICON) } {
        size if size > 0 => size,
        _ => 16,
    };
    let resource = menu_icon::resource(&menu_icon::draw(mood, taskbar, size as usize));
    // SAFETY: Windows copies the data. 0x00030000 is the only version of them.
    unsafe { CreateIconFromResourceEx(&resource, true, 0x0003_0000, size, size, LR_DEFAULTCOLOR) }
}

unsafe extern "system" fn procedure(window: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        CALLBACK_MESSAGE => leave(Note::Icon { wparam: wparam.0, lparam: lparam.0 }),
        // The default would only destroy this window, and the icon would go while Tysha still puts the headphones back.
        WM_CLOSE => leave(Note::CloseRequested),
        _ if message != 0 && message == TASKBAR_CREATED.load(Ordering::Relaxed) => leave(Note::TaskbarCreated),
        _ => {
            if message == WM_SETTINGCHANGE && lparam.0 != 0 {
                // SAFETY: with this message Windows sends a string that ends with a zero.
                let what = unsafe { PCWSTR(lparam.0 as *const u16).to_string() };
                if what.is_ok_and(|what| what == "ImmersiveColorSet") {
                    leave(Note::ThemeChanged);
                }
            }
            // SAFETY: passes on what Windows has given.
            return unsafe { DefWindowProcW(window, message, wparam, lparam) };
        }
    }
    LRESULT(0)
}
