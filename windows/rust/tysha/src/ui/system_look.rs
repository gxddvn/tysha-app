//! What Windows has chosen for its own look and words: the menu follows it until the owner chooses otherwise. And the
//! screens, in pixels. The same as SystemLook.cs.

use tysha_core::menu_placement::Area;
use tysha_core::theme::Theme;
use windows::Win32::Foundation::{ERROR_SUCCESS, RECT};
use windows::Win32::Globalization::{GetSystemDefaultUILanguage, GetUserDefaultUILanguage, LCIDToLocaleName};
use windows::Win32::Graphics::Gdi::{GetMonitorInfoW, MONITOR_DEFAULTTONEAREST, MONITORINFO, MonitorFromRect};
use windows::Win32::System::Registry::{
    HKEY_CURRENT_USER, REG_ROUTINE_FLAGS, RRF_RT_REG_DWORD, RRF_RT_REG_MULTI_SZ, RegGetValueW,
};
use windows::Win32::UI::HiDpi::GetDpiForSystem;
use windows::core::{PCWSTR, w};

const PERSONALIZE: PCWSTR = w!(r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

/// Light or dark for programs: Settings → Personalization → Colours. Light when Windows does not say.
pub fn apps_theme() -> Theme {
    if number(PERSONALIZE, w!("AppsUseLightTheme")) == Some(0) { Theme::Dark } else { Theme::Light }
}

/// Light or dark for the taskbar, which may differ from programs. Dark when Windows does not say: older versions of
/// Windows 10 had only a dark one.
pub fn taskbar_theme() -> Theme {
    if number(PERSONALIZE, w!("SystemUsesLightTheme")).is_some_and(|light| light != 0) { Theme::Light } else { Theme::Dark }
}

/// The languages of the owner in Settings → Time & language, and the language of the words of Windows. The first run takes
/// Ukrainian if it is among them anywhere, as on the Mac.
pub fn languages() -> Vec<String> {
    let list = read(w!(r"Control Panel\International\User Profile"), w!("Languages"), RRF_RT_REG_MULTI_SZ).unwrap_or_default();
    let letters: Vec<u16> = list.as_chunks().0.iter().map(|pair| u16::from_le_bytes(*pair)).collect();
    let mut languages: Vec<String> =
        letters.split(|letter| *letter == 0).filter(|name| !name.is_empty()).map(String::from_utf16_lossy).collect();
    // SAFETY: both only ask Windows for a number.
    languages.extend(unsafe { [GetUserDefaultUILanguage(), GetSystemDefaultUILanguage()] }.into_iter().filter_map(name_of));
    languages
}

fn name_of(language: u16) -> Option<String> {
    let mut name = [0u16; 85];
    // SAFETY: Windows writes no more letters than the array has.
    let length = unsafe { LCIDToLocaleName(u32::from(language), Some(&mut name), 0) };
    // With the zero at the end.
    let letters = name.get(..usize::try_from(length).ok()?.checked_sub(1)?)?;
    Some(String::from_utf16_lossy(letters))
}

fn number(key: PCWSTR, name: PCWSTR) -> Option<u32> {
    let bytes = read(key, name, RRF_RT_REG_DWORD)?;
    Some(u32::from_le_bytes(bytes.try_into().ok()?))
}

fn read(key: PCWSTR, name: PCWSTR, kind: REG_ROUTINE_FLAGS) -> Option<Vec<u8>> {
    let mut size = 0;
    // SAFETY: asks only for the size.
    if unsafe { RegGetValueW(HKEY_CURRENT_USER, key, name, kind, None, None, Some(&mut size)) } != ERROR_SUCCESS {
        return None;
    }
    let mut bytes = vec![0u8; size as usize];
    // SAFETY: Windows writes no more than the size it is told, and says how much it has written.
    let answer =
        unsafe { RegGetValueW(HKEY_CURRENT_USER, key, name, kind, None, Some(bytes.as_mut_ptr().cast()), Some(&mut size)) };
    if answer != ERROR_SUCCESS {
        return None;
    }
    bytes.truncate(size as usize);
    Some(bytes)
}

/// Pixels for one point: 1.5 at 150 %. Tysha is aware of the scale of the system (its manifest).
pub fn scale() -> f64 {
    // SAFETY: only asks Windows.
    let dpi = unsafe { GetDpiForSystem() };
    if dpi > 0 { f64::from(dpi) / 96.0 } else { 1.0 }
}

/// The whole screen of the icon and the same screen without the taskbar.
pub fn screen_of(icon: Area) -> (Area, Area) {
    let rect = RECT {
        left: icon.left as i32,
        top: icon.top as i32,
        right: icon.right.max(icon.left + 1.0) as i32,
        bottom: icon.bottom.max(icon.top + 1.0) as i32,
    };
    let mut info = MONITORINFO { cbSize: size_of::<MONITORINFO>() as u32, ..Default::default() };
    // SAFETY: both structures live longer than the calls, and the second one knows its size.
    let is_known = unsafe { GetMonitorInfoW(MonitorFromRect(&rect, MONITOR_DEFAULTTONEAREST), &mut info) }.as_bool();
    if !is_known {
        let whole = Area::new(0.0, 0.0, 1920.0, 1080.0);
        return (whole, whole);
    }
    (area(info.rcMonitor), area(info.rcWork))
}

pub fn area(rect: RECT) -> Area {
    Area::new(f64::from(rect.left), f64::from(rect.top), f64::from(rect.right), f64::from(rect.bottom))
}
