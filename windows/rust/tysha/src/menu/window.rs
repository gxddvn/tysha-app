//! What the windows of Tysha have in common. None of them can become the active one, and none takes the keyboard.

use windows::Win32::Foundation::{HINSTANCE, HWND, LPARAM, LRESULT, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, IDC_ARROW, LoadCursorW, RegisterClassExW, WINDOW_EX_STYLE, WNDCLASSEXW, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW,
    WS_POPUP,
};
use windows::core::{Error, HSTRING, PCWSTR, Result, w};

pub type Procedure = unsafe extern "system" fn(HWND, u32, WPARAM, LPARAM) -> LRESULT;

/// This program, as Windows wants it with a window or a hook.
pub fn instance() -> Result<HINSTANCE> {
    // SAFETY: None is the program itself, which is never unloaded.
    Ok(unsafe { GetModuleHandleW(None) }?.into())
}

pub fn register(class: PCWSTR, procedure: Procedure) -> Result<()> {
    // SAFETY: the name is a constant of this program and the procedure one of its functions.
    unsafe {
        let class = WNDCLASSEXW {
            cbSize: size_of::<WNDCLASSEXW>() as u32,
            lpfnWndProc: Some(procedure),
            hInstance: instance()?,
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            lpszClassName: class,
            ..Default::default()
        };
        if RegisterClassExW(&class) == 0 { Err(Error::from_thread()) } else { Ok(()) }
    }
}

/// Created, but not shown. Top-level, because Windows tells only those that the session ends or that explorer has started
/// again.
pub fn create(class: PCWSTR, title: &str, more: WINDOW_EX_STYLE) -> Result<HWND> {
    // SAFETY: the class is registered, and Windows copies the title.
    unsafe {
        CreateWindowExW(
            WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | more,
            class,
            &HSTRING::from(title),
            WS_POPUP,
            0,
            0,
            0,
            0,
            None,
            None,
            Some(instance()?),
            None,
        )
    }
}

/// The class of the hidden window behind the icon: the checks on GitHub find Tysha by it.
pub const TRAY_CLASS: PCWSTR = w!("Tysha.Tray");
pub const MENU_CLASS: PCWSTR = w!("Tysha.Menu");
