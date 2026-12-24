//! Discord stays in the background: Tysha.exe must not even be able to raise a window, move the focus or press a key. The
//! same as ProgramBoundaryTests in C#, but read from the source: a function of Windows gets into the program only if its name
//! is written there. The workflow on GitHub looks for the same names in the finished Tysha.exe.

use std::fs;
use std::path::{Path, PathBuf};

/// Everything that shows, moves, raises or activates a window, or sends input or messages to one.
const FORBIDDEN: [&str; 36] = [
    "SetForegroundWindow",
    "AllowSetForegroundWindow",
    "LockSetForegroundWindow",
    "SetActiveWindow",
    "SetFocus",
    "BringWindowToTop",
    "SwitchToThisWindow",
    "ShowWindow",
    "ShowWindowAsync",
    "ShowOwnedPopups",
    "OpenIcon",
    "SetWindowPos",
    "MoveWindow",
    "SetWindowPlacement",
    "BeginDeferWindowPos",
    "DeferWindowPos",
    "EndDeferWindowPos",
    "FlashWindow",
    "FlashWindowEx",
    "AttachThreadInput",
    "SendInput",
    "keybd_event",
    "mouse_event",
    "SetCursorPos",
    "SendMessage",
    "SendMessageTimeout",
    "SendNotifyMessage",
    "PostMessage",
    "PostThreadMessage",
    "SetWindowLong",
    "SetWindowLongPtr",
    "EnableWindow",
    "SetParent",
    "DwmSetWindowAttribute",
    "MessageBox",
    "DialogBoxParam",
];

/// Where a name may stand all the same, and why.
const ALLOWED: [(&str, &str); 3] = [
    // Shows the window of the menu, once and with SWP_NOACTIVATE. In C# WPF does it.
    ("menu/panel.rs", "SetWindowPos"),
    // What UI Automation may ask a window for: the method is there. In the menu it does nothing, in the window of the
    // installation it chooses a button of Tysha's own.
    ("ui/provider.rs", "SetFocus"),
    // Shows the window of the installation, only in a copy that a person has opened.
    ("setup/window.rs", "ShowWindow"),
];

fn sources() -> Vec<(String, String)> {
    fn collect(folder: &Path, files: &mut Vec<PathBuf>) {
        for entry in fs::read_dir(folder).unwrap() {
            let path = entry.unwrap().path();
            if path.is_dir() { collect(&path, files) } else { files.push(path) }
        }
    }
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../tysha/src");
    let mut files = Vec::new();
    collect(&root, &mut files);
    let named = files.iter().map(|file| {
        let name = file.strip_prefix(&root).unwrap().to_string_lossy().replace('\\', "/");
        // Without the comments: they may say what is not done.
        let code: Vec<&str> =
            fs::read_to_string(file).unwrap().leak().lines().filter(|line| !line.trim_start().starts_with("//")).collect();
        (name, code.join("\n"))
    });
    named.collect()
}

/// The names in the code, without the letter that says which characters a function of Windows takes.
fn names(code: &str) -> impl Iterator<Item = &str> {
    code.split(|letter: char| !letter.is_ascii_alphanumeric() && letter != '_')
        .map(|name| name.strip_suffix(['W', 'A']).filter(|short| FORBIDDEN.contains(short)).unwrap_or(name))
}

#[test]
fn the_program_cannot_raise_a_window_or_press_a_key() {
    let sources = sources();
    assert!(sources.iter().any(|(file, _)| file == "menu/panel.rs"), "no sources found");
    let mut found = Vec::new();
    for (file, code) in &sources {
        for name in names(code).filter(|name| FORBIDDEN.contains(name)) {
            if !ALLOWED.contains(&(file.as_str(), name)) {
                found.push(format!("{name} in {file}"));
            }
        }
    }
    assert!(found.is_empty(), "{found:?}");
}

#[test]
fn the_menu_is_shown_without_becoming_active() {
    let sources = sources();
    let code = |file: &str| sources.iter().find(|(name, _)| name == file).map(|(_, code)| code.as_str()).unwrap();
    let panel = code("menu/panel.rs");
    assert_eq!(panel.matches("SetWindowPos(").count(), 1);
    assert!(panel.contains("SWP_NOACTIVATE | SWP_SHOWWINDOW"));
    assert!(panel.contains("WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize)"));
    // Every window of the Tysha that turns off the headphones is made here, so that none of them can become the active one.
    assert!(code("ui/window.rs").contains("WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW"));
    let mut makers: Vec<_> = sources.iter().filter(|(_, code)| code.contains("CreateWindowEx")).map(|(file, _)| file).collect();
    makers.sort();
    assert_eq!(makers, ["setup/window.rs", "ui/window.rs"]);
}

/// The one window that takes the keyboard belongs to a copy that a person has opened. The Tysha that turns off the headphones
/// must never show it: Claude would lose the keyboard.
#[test]
fn only_an_opened_copy_has_the_window_of_the_installation() {
    let sources = sources();
    let users = |name: &str| {
        let is_user = |file: &str, code: &str| !file.starts_with("setup/") && file != "lib.rs" && code.contains(name);
        let users: Vec<_> = sources.iter().filter(|(file, code)| is_user(file, code)).map(|(file, _)| file.as_str()).collect();
        users
    };
    assert_eq!(users("setup::{"), ["opened_by_hand.rs"]);
    assert_eq!(users("SetupWindow"), ["opened_by_hand.rs"]);
    assert_eq!(users("opened_by_hand::"), ["launch.rs"]);
    let launch = sources.iter().find(|(file, _)| file == "launch.rs").map(|(_, code)| code.as_str()).unwrap();
    assert!(launch.contains("LaunchCommand::OpenedByHand => opened_by_hand::handle(&settings)"));
    assert!(launch.contains("LaunchCommand::Remove => opened_by_hand::remove(&settings)"));
    assert_eq!(launch.matches("opened_by_hand::").count(), 2);
}

/// Tysha.exe has no way to be given a fake microphone: its only one is the audio sessions of Windows.
#[test]
fn the_program_sees_the_microphone_only_through_windows() {
    let sources = sources();
    let ways: Vec<_> = sources.iter().filter(|(_, code)| code.contains("IMicrophoneSource for ")).collect();
    assert_eq!(ways.len(), 1);
    assert!(ways[0].0 == "audio_sessions.rs" && ways[0].1.contains("impl IMicrophoneSource for AudioSessions"));
    assert!(sources.iter().all(|(_, code)| !code.contains("TYSHA_CHECK_CONTROL")));
    // Another microphone can only be passed by another program, and the newer version for the check is there too.
    let main = sources.iter().find(|(file, _)| file == "main.rs").map(|(_, code)| code.as_str()).unwrap();
    assert!(main.contains("tysha_program::launch::run()") && !main.contains("run_with"));
    let callers: Vec<_> = sources.iter().filter(|(_, code)| code.contains("run_with(")).map(|(file, _)| file).collect();
    assert_eq!(callers, ["launch.rs"]);
    let package = fs::read_to_string(Path::new(env!("CARGO_MANIFEST_DIR")).join("../tysha/Cargo.toml")).unwrap();
    assert!(!package.contains("newer-for-check") && !package.contains("[features]"));
}
