//! What the windows of Tysha have in common. None of those made here can become the active one, and none takes the keyboard.
//! The one window that may is that of the installation, setup/window.rs.

use super::bitmap::Bitmap;
use tysha_core::raster::Pixels;
use windows::Win32::Foundation::{COLORREF, HINSTANCE, HWND, LPARAM, LRESULT, POINT, SIZE, WPARAM};
use windows::Win32::Graphics::Gdi::{AC_SRC_ALPHA, AC_SRC_OVER, BLENDFUNCTION};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Input::KeyboardAndMouse::{TME_LEAVE, TRACKMOUSEEVENT, TrackMouseEvent};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, IDC_ARROW, LoadCursorW, RegisterClassExW, ULW_ALPHA, UpdateLayeredWindow, WINDOW_EX_STYLE, WNDCLASSEXW,
    WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_POPUP,
};
use windows::core::{Error, HSTRING, PCWSTR, Result, w};

/// The pointer has left the window. The `windows` crate keeps it with the controls of Windows, which Tysha does not use.
pub const WM_MOUSELEAVE: u32 = 0x02A3;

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

/// Asks Windows to tell when the pointer leaves the window. Again with every move: Windows forgets it once it has told.
pub fn tell_when_it_leaves(window: HWND) {
    let mut leaving =
        TRACKMOUSEEVENT { cbSize: size_of::<TRACKMOUSEEVENT>() as u32, dwFlags: TME_LEAVE, hwndTrack: window, dwHoverTime: 0 };
    // SAFETY: the structure knows its size.
    let _ = unsafe { TrackMouseEvent(&mut leaving) };
}

/// The two signed numbers of 16 bits in which Windows gives a point.
pub fn point(lparam: LPARAM) -> (i32, i32) {
    (i32::from(lparam.0 as u16 as i16), i32::from((lparam.0 >> 16) as u16 as i16))
}

/// The pixels, the size and the place of a layered window at once, so that nothing is seen in between. It stays where it is
/// when no place is given.
pub fn put(window: HWND, pixels: &Pixels, at: Option<(i32, i32)>) -> Result<()> {
    let (width, height) = (pixels.width as i32, pixels.height as i32);
    let mut bitmap = Bitmap::new(width, height)?;
    bitmap.pixels().copy_from_slice(&pixels.argb);
    let blend =
        BLENDFUNCTION { BlendOp: AC_SRC_OVER as u8, BlendFlags: 0, SourceConstantAlpha: 255, AlphaFormat: AC_SRC_ALPHA as u8 };
    let at = at.map(|(x, y)| POINT { x, y });
    // SAFETY: the window is ours, and everything the pointers name lives longer than the call.
    unsafe {
        UpdateLayeredWindow(
            window,
            None,
            at.as_ref().map(std::ptr::from_ref),
            Some(&SIZE { cx: width, cy: height }),
            Some(bitmap.context()),
            Some(&POINT::default()),
            COLORREF(0),
            Some(&blend),
            ULW_ALPHA,
        )
    }
}

/// The class of the hidden window behind the icon: the checks on GitHub find Tysha by it.
pub const TRAY_CLASS: PCWSTR = w!("Tysha.Tray");
pub const MENU_CLASS: PCWSTR = w!("Tysha.Menu");
