//! Twins of windows/TyshaCore.Tests/PlacesTests.cs: where the installed Tysha is.

use std::collections::HashMap;

use tysha_core::launch_command::LaunchCommand;
use tysha_core::places::{Places, Value};
use tysha_core::settings::Settings;

const LOCAL_APP_DATA: &str = r"C:\Users\somebody\AppData\Local";
const START_MENU: &str = r"C:\Users\somebody\AppData\Roaming\Microsoft\Windows\Start Menu\Programs";

fn places() -> Places {
    Places::new(LOCAL_APP_DATA, START_MENU, &Settings::default())
}

/// The folder of the marks and the log is where DM-CORE-007 put it, so that an installation finds what a run by hand has left.
#[test]
fn everything_is_where_it_has_always_been() {
    let places = places();
    assert_eq!(r"C:\Users\somebody\AppData\Local\Programs\Tysha\Tysha.exe", places.program);
    assert_eq!(r"C:\Users\somebody\AppData\Local\Programs\Tysha", places.program_folder);
    assert_eq!(r"C:\Users\somebody\AppData\Local\Tysha", places.folder);
    assert_eq!(r"C:\Users\somebody\AppData\Local\Tysha\Tysha.log", places.log);
    assert_eq!(r"C:\Users\somebody\AppData\Local\Tysha\Tysha.old.log", places.old_log);
    assert_eq!(r"C:\Users\somebody\AppData\Local\Tysha\preferences.ini", places.preferences);
    assert_eq!(START_MENU.to_owned() + r"\Tysha.lnk", places.shortcut);
    assert_eq!(r"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tysha", places.uninstall_key);
    assert_eq!("Tysha", places.value_name);
}

/// Removing Tysha deletes exactly these, so nothing that belongs to others may get in here.
#[test]
fn only_own_things_are_removed() {
    let places = places();
    assert_eq!(4, places.files().len());
    for place in places.files() {
        let name = &place[place.rfind('\\').map_or(0, |at| at + 1)..];
        assert!(name.starts_with("Tysha"), "{place}");
    }
    assert!(places.uninstall_key.ends_with(r"\Tysha"), "{}", places.uninstall_key);
    assert_eq!("Tysha", places.value_name);
}

// Only on Windows, see windows/tests-on-one-system.md.

/// The watchdog, not Tysha itself: it starts Tysha again after a crash, as launchd does on the Mac.
#[test]
fn windows_starts_the_watchdog_at_login() {
    let places = places();
    assert_eq!("\"".to_owned() + &places.program + "\" --watchdog", places.run_command());
    assert_eq!(LaunchCommand::Watchdog, LaunchCommand::parse(&["--watchdog"]));
}

#[test]
fn settings_show_tysha() {
    let places = places();
    let values: HashMap<_, _> = places.uninstall_values("0.1.0", 1500000, "20261221").into_iter().collect();
    let text = |text: &str| Value::Text(text.to_owned());
    assert_eq!(text("Tysha"), values["DisplayName"]);
    assert_eq!(text("0.1.0"), values["DisplayVersion"]);
    assert_eq!(text(&places.program), values["DisplayIcon"]);
    assert_eq!(text(&places.program_folder), values["InstallLocation"]);
    assert_eq!(text("20261221"), values["InstallDate"]);
    // The windows for a person, nothing for a script: both are the program in its place, never the downloaded copy.
    assert_eq!(Value::Text("\"".to_owned() + &places.program + "\" --remove"), values["UninstallString"]);
    assert_eq!(Value::Text("\"".to_owned() + &places.program + "\" --uninstall"), values["QuietUninstallString"]);
    assert_eq!(LaunchCommand::Remove, LaunchCommand::parse(&["--remove"]));
    assert_eq!(LaunchCommand::Uninstall, LaunchCommand::parse(&["--uninstall"]));
    assert_eq!(text("https://github.com/gxddvn/tysha-app"), values["URLInfoAbout"]);
    assert_eq!(Value::Number(1465), values["EstimatedSize"]);
    assert_eq!(Value::Number(1), values["NoModify"]);
    assert_eq!(Value::Number(1), values["NoRepair"]);
    assert_eq!(11, values.len());
}

/// What Windows remembers of the icon next to the clock goes with Tysha, and only that.
#[test]
fn the_icon_of_tysha_is_known_by_its_program() {
    for (path, is_tysha) in [
        (Some(r"C:\Users\somebody\AppData\Local\Programs\Tysha\Tysha.exe"), true),
        (Some(r"c:\users\SOMEBODY\appdata\local\programs\tysha\tysha.exe"), true),
        (Some(r"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Programs\Tysha\Tysha.exe"), true),
        (Some(r"C:\Users\somebody\Downloads\Tysha.exe"), false),
        (Some(r"D:\a\tysha-app\tysha-app\windows\Tysha\bin\Release\net48\Tysha.exe"), false),
        (Some(r"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Discord\app-1.0.9200\Discord.exe"), false),
        (None, false),
    ] {
        assert_eq!(is_tysha, places().is_the_program(path), "{path:?}");
    }
}
