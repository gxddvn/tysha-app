//! Where Tysha looks for Discord's buttons, whether Windows lets it reach them and whether the screen is locked: the rules,
//! apart from the functions of Windows. The same as DiscordWindows.cs.

use crate::settings::DiscordSettings;
use std::collections::HashSet;

/// What Tysha may know about one window of Windows: never its title, which names a server or a channel.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct WindowInfo {
    pub handle: i64,
    pub class_name: String,
    pub process_id: u32,
    /// 0 for a top-level window.
    pub parent: i64,
    /// The window and all its parents are visible.
    pub is_visible: bool,
    pub is_minimized: bool,
    /// Windows keeps it from the screen, for example because it is on another desktop.
    pub is_cloaked: bool,
}

/// Where to look for the panel, best first. The window of the page belongs to Discord's main window only while that is visible;
/// when Discord is hidden or minimized, Chromium moves it under a hidden window of its own (DM-RES-003), so every window of the
/// page counts, wherever it is. The one where the panel was found last time comes first. Only when Discord has no window of the
/// page at all, its other Chromium windows are tried, top-level ones only.
///
/// `windows` is every window of Discord's processes, top-level and child, in the order Windows gave them.
pub fn places_to_look(windows: &[WindowInfo], settings: &DiscordSettings, last_found: Option<i64>) -> Vec<WindowInfo> {
    let mut pages: Vec<&WindowInfo> = windows.iter().filter(|window| window.class_name == settings.page_window_class).collect();
    if pages.is_empty() {
        pages = windows
            .iter()
            .filter(|window| window.parent == 0 && window.class_name.starts_with(settings.chromium_window_class_prefix))
            .collect();
    }

    let mut seen = HashSet::new();
    let last = pages.iter().filter(|window| Some(window.handle) == last_found);
    last.chain(pages.iter()).filter(|window| seen.insert(window.handle)).map(|window| (*window).clone()).collect()
}

/// Windows' integrity levels, the last part of their SIDs.
pub mod integrity_levels {
    pub const UNTRUSTED: u32 = 0x0000;
    pub const LOW: u32 = 0x1000;
    pub const MEDIUM: u32 = 0x2000;
    pub const MEDIUM_PLUS: u32 = 0x2100;
    pub const HIGH: u32 = 0x3000;
    pub const SYSTEM: u32 = 0x4000;

    pub fn name(level: u32) -> String {
        match level {
            UNTRUSTED => "untrusted".into(),
            LOW => "low".into(),
            MEDIUM => "medium".into(),
            MEDIUM_PLUS => "medium plus".into(),
            HIGH => "high".into(),
            SYSTEM => "system".into(),
            _ => format!("0x{level:04X}"),
        }
    }
}

/// Whether Windows lets Tysha reach Discord. A program cannot reach the windows of one that runs at a higher integrity level,
/// as Discord does when it was started as administrator and Tysha was not. UI Automation then gives only the window, never the
/// page, so without this Tysha would only say that the buttons are not visible (DM-RES-003).
///
/// `tysha_level` and `discord_level` are None when unknown. `discord_token_denied` means that Windows refused to tell the
/// level of Discord. It does so for a process that runs as administrator when Tysha does not, since the token of such a
/// process belongs to the administrators.
pub fn can_reach(tysha_level: Option<u32>, discord_level: Option<u32>, discord_token_denied: bool) -> bool {
    if let Some(discord) = discord_level {
        return tysha_level.is_none_or(|own| discord <= own);
    }
    // Only a program that runs as administrator itself reaches one whose level it may not read.
    if discord_token_denied {
        return tysha_level.is_some_and(|level| level >= integrity_levels::HIGH);
    }
    // Nothing is known: try, and the reading will tell.
    true
}

/// Whether the session flags say that the screen is locked: the SessionFlags of WTSINFOEX_LEVEL1, where
/// WTS_SESSIONSTATE_LOCK is 0, WTS_SESSIONSTATE_UNLOCK is 1, and anything else is unknown and does not count as locked.
/// Windows 7 had the first two the other way round; Tysha needs Windows 10.
pub fn is_locked(session_flags: i32) -> bool {
    session_flags == 0
}
