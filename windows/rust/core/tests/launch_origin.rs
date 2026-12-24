//! Twins of windows/TyshaCore.Tests/LaunchOriginTests.cs: whether a person has opened the file. On the Mac launchd tells it by
//! the name of the process; Windows has no launchd, so the words tell it (DM-APP-006).

use tysha_core::launch_command::LaunchCommand;

#[test]
fn an_app_opened_by_hand_is_recognised() {
    // A double click, the Start menu or Settings: Windows passes no words.
    let no_words: [&str; 0] = [];
    assert_eq!(LaunchCommand::OpenedByHand, LaunchCommand::parse(&no_words));
}

/// Otherwise the Tysha that Windows starts at login would show the windows of the installation, and none would run.
#[test]
fn the_autostart_is_not_an_app_opened_by_hand() {
    assert_eq!(LaunchCommand::Watchdog, LaunchCommand::parse(&["--watchdog"]));
    assert_eq!(LaunchCommand::Run, LaunchCommand::parse(&["--run"]));
}

#[test]
fn neither_is_anything_else() {
    for words in ["", "--Run", "run", "/watchdog", "--watchdog --run"] {
        // Split keeps the empty text as one empty argument.
        let arguments: Vec<&str> = words.split(' ').collect();
        let command = LaunchCommand::parse(&arguments);
        assert!(matches!(command, LaunchCommand::Unknown(_)), "«{words}» is {command:?}");
    }
}
