//! Twins of windows/TyshaCore.Tests/LaunchCommandTests.cs.

use tysha_core::launch_command::LaunchCommand;

fn parse(words: &[&str]) -> LaunchCommand {
    LaunchCommand::parse(words)
}

fn all_unknown(cases: &[&[&str]]) {
    for words in cases {
        assert_eq!(LaunchCommand::Unknown(words.join(" ")), parse(words));
    }
}

#[test]
fn the_script_can_install_and_uninstall() {
    assert_eq!(LaunchCommand::Install, parse(&["--install"]));
    assert_eq!(LaunchCommand::Uninstall, parse(&["--uninstall"]));
}

#[test]
fn version_flag_prints_the_version() {
    assert_eq!(LaunchCommand::PrintVersion, parse(&["--version"]));
}

#[test]
fn discord_takes_one_known_word() {
    assert_eq!(LaunchCommand::DiscordState, parse(&["discord", "state"]));
    assert_eq!(LaunchCommand::DiscordOff, parse(&["discord", "off"]));
    assert_eq!(LaunchCommand::DiscordOn, parse(&["discord", "on"]));
    assert_eq!(LaunchCommand::DiscordWatch(None), parse(&["discord", "watch"]));
}

#[test]
fn anything_else_is_unknown_and_never_starts_the_run() {
    all_unknown(&[
        &["--verison"],
        &["--version", "extra"],
        &[""],
        &["discord"],
        &["discord", "toggle"],
        &["discord", "off", "now"],
        &["off"],
        &["--uninstall", "now"],
        &["--run", "now"],
        &["--remove", "--uninstall"],
    ]);
}

#[test]
fn no_arguments_are_a_copy_opened_by_hand() {
    assert_eq!(LaunchCommand::OpenedByHand, parse(&[]));
}

#[test]
fn the_run_and_the_watchdog_have_words_of_their_own() {
    assert_eq!(LaunchCommand::Run, parse(&["--run"]));
    assert_eq!(LaunchCommand::Watchdog, parse(&["--watchdog"]));
}

#[test]
fn settings_remove_it_with_the_windows() {
    assert_eq!(LaunchCommand::Remove, parse(&["--remove"]));
}

#[test]
fn the_microphone_can_be_looked_at_once_or_watched() {
    assert_eq!(LaunchCommand::MicrophoneState, parse(&["microphone", "state"]));
    assert_eq!(LaunchCommand::MicrophoneWatch(None), parse(&["microphone", "watch"]));
}

#[test]
fn watching_the_microphone_may_end_after_some_seconds() {
    for (word, seconds) in [("1", 1), ("30", 30), ("86400", 86400)] {
        assert_eq!(LaunchCommand::MicrophoneWatch(Some(seconds)), parse(&["microphone", "watch", word]));
    }
}

#[test]
fn anything_else_about_the_microphone_is_unknown() {
    all_unknown(&[
        &["microphone"],
        &["microphone", "off"],
        &["microphone", "state", "5"],
        &["microphone", "watch", "0"],
        &["microphone", "watch", "-1"],
        &["microphone", "watch", "+5"],
        &["microphone", "watch", "5s"],
        &["microphone", "watch", "86401"],
        &["microphone", "watch", ""],
        &["microphone", "watch", "5", "now"],
        &["Microphone", "watch"],
        &["watch"],
    ]);
}

#[test]
fn watching_discord_may_end_after_some_seconds() {
    for (word, seconds) in [("1", 1), ("20", 20), ("86400", 86400)] {
        assert_eq!(LaunchCommand::DiscordWatch(Some(seconds)), parse(&["discord", "watch", word]));
    }
}

#[test]
fn anything_else_about_discord_is_unknown() {
    all_unknown(&[
        &["discord", "allow"],
        &["discord", "Off"],
        &["discord", "state", "5"],
        &["discord", "off", "5"],
        &["discord", "watch", "0"],
        &["discord", "watch", "5s"],
        &["discord", "watch", "86401"],
        &["discord", "watch", "5", "now"],
        &["Discord", "state"],
        &["state"],
    ]);
}
