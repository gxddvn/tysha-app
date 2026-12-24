//! Twins of windows/TyshaCore.Tests/DiscordWindowsTests.cs: where Tysha looks for Discord's buttons and whether Windows lets
//! it. Only on Windows, see windows/tests-on-one-system.md.

use tysha_core::discord_windows::integrity_levels::{HIGH, MEDIUM};
use tysha_core::discord_windows::{WindowInfo, can_reach, is_locked, places_to_look};
use tysha_core::settings::DiscordSettings;

fn window(handle: i64, class_name: &str, parent: i64, visible: bool) -> WindowInfo {
    WindowInfo {
        handle,
        class_name: class_name.to_string(),
        process_id: 4200,
        parent,
        is_visible: visible,
        is_minimized: false,
        is_cloaked: false,
    }
}

fn places(windows: &[WindowInfo], last_found: Option<i64>) -> Vec<i64> {
    places_to_look(windows, &DiscordSettings::default(), last_found).iter().map(|window| window.handle).collect()
}

/// Visible Discord: the page is a child of the main window. Hidden or minimized: Chromium has moved it under its own hidden
/// window (DM-RES-003). Either way it is found, and the windows around it are not tried.
#[test]
fn the_page_is_found_wherever_chromium_has_put_it() {
    let visible = [window(1, "Chrome_WidgetWin_1", 0, true), window(2, "Chrome_RenderWidgetHostHWND", 1, true)];
    assert_eq!(vec![2], places(&visible, None));

    let hidden = [
        window(1, "Chrome_WidgetWin_1", 0, false),
        window(3, "Chrome_WidgetWin_0", 0, false),
        window(2, "Chrome_RenderWidgetHostHWND", 3, false),
    ];
    assert_eq!(vec![2], places(&hidden, None));
}

/// The splash, a pop-out or an overlay have pages of their own; the one with the panel last time goes first.
#[test]
fn the_page_with_the_panel_last_time_comes_first() {
    let windows = [
        window(5, "Chrome_RenderWidgetHostHWND", 4, true),
        window(2, "Chrome_RenderWidgetHostHWND", 1, true),
        window(7, "Chrome_RenderWidgetHostHWND", 6, true),
    ];
    assert_eq!(vec![5, 2, 7], places(&windows, None));
    assert_eq!(vec![2, 5, 7], places(&windows, Some(2)));
    // A window that is gone changes nothing.
    assert_eq!(vec![5, 2, 7], places(&windows, Some(99)));
}

/// In case a later Chromium gives the page no window of its own: then its top-level windows are tried.
#[test]
fn without_a_page_window_the_top_level_chromium_windows_are_tried() {
    let windows = [
        window(1, "Chrome_WidgetWin_1", 0, true),
        window(8, "Chrome_WidgetWin_2", 1, true),
        window(9, "Electron_NotifyIconHostClass", 0, true),
        window(3, "Chrome_WidgetWin_0", 0, false),
    ];
    assert_eq!(vec![1, 3], places(&windows, None));
    assert!(places(&[], None).is_empty());
}

#[test]
fn the_usual_discord_counts() {
    let settings = DiscordSettings::default();
    for path in [r"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe", r"D:\Apps\Discord\discord.EXE", "Discord.exe"] {
        assert!(settings.is_discord(Some(path)), "{path}");
    }
}

/// Like on the Mac, only the usual Discord: PTB and Canary are other programs.
#[test]
fn other_programs_are_not_discord() {
    let settings = DiscordSettings::default();
    for path in [
        Some(r"C:\Users\vlad\AppData\Local\DiscordPTB\app-1.0.1100\DiscordPTB.exe"),
        Some(r"C:\Users\vlad\AppData\Local\DiscordCanary\app-1.0.500\DiscordCanary.exe"),
        Some(r"C:\Users\vlad\AppData\Local\Discord\Update.exe"),
        Some(r"C:\Users\vlad\AppData\Local\Discord\app-1.0.9200\Discord.exe.bak"),
        Some(r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"),
        Some(""),
        None,
    ] {
        assert!(!settings.is_discord(path), "{path:?}");
    }
}

#[test]
fn a_discord_that_runs_as_administrator_is_out_of_reach() {
    let cases = [
        // The usual case: both at the level of the user.
        (Some(MEDIUM), Some(MEDIUM), false, true),
        // Discord started as administrator, Tysha not.
        (Some(MEDIUM), Some(HIGH), false, false),
        (Some(MEDIUM), None, true, false),
        // Tysha as administrator reaches anything of the user.
        (Some(HIGH), Some(HIGH), false, true),
        (Some(HIGH), None, true, true),
        (Some(HIGH), Some(MEDIUM), false, true),
        // Nothing known: try, the reading tells.
        (None, None, false, true),
        (None, Some(HIGH), false, true),
        (None, None, true, false),
    ];
    for (tysha, discord, denied, reachable) in cases {
        assert_eq!(reachable, can_reach(tysha, discord, denied), "{tysha:?} {discord:?} {denied}");
    }
}

#[test]
fn only_a_locked_session_counts_as_locked() {
    for (session_flags, locked) in [(0, true), (1, false), (-1, false)] {
        assert_eq!(locked, is_locked(session_flags), "{session_flags}");
    }
}
