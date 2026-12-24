//! Twins of windows/TyshaCore.Tests/DiscordReadingTests.cs.

use tysha_core::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};

fn signs(is_pressed: Option<bool>, is_red: bool) -> ButtonSigns {
    ButtonSigns { is_pressed, is_red }
}

fn reading(pressed: Option<bool>, red: bool, microphone_off: Option<bool>, in_voice: bool) -> DiscordReading {
    DiscordReading::from_buttons(&[signs(microphone_off, false), signs(pressed, red)], in_voice)
}

/// As most cases have it: the microphone on, in a voice channel.
fn usual(pressed: bool, red: bool) -> DiscordReading {
    reading(Some(pressed), red, Some(false), true)
}

#[test]
fn both_signs_of_the_button_give_the_state() {
    for microphone_off in [true, false] {
        let microphone_off = Some(microphone_off);
        assert_eq!(HeadphonesState::On, reading(Some(false), false, microphone_off, true).headphones);
        assert_eq!(HeadphonesState::Off, reading(Some(true), true, microphone_off, true).headphones);
    }
}

/// What a button shows right after a press, before Discord reacts.
#[test]
fn the_pressed_button_alone_is_not_believed() {
    let disagree = HeadphonesState::Unknown(UnknownReason::SignsDisagree);
    assert_eq!(disagree, usual(true, false).headphones);
    assert_eq!(disagree, usual(false, true).headphones);
    assert_eq!(disagree, reading(Some(false), true, Some(true), true).headphones);
}

#[test]
fn without_the_red_look_the_microphone_is_the_second_sign() {
    assert_eq!(HeadphonesState::Off, reading(Some(true), false, Some(true), true).headphones);
}

#[test]
fn tells_the_microphone_and_the_voice_channel_apart_from_the_headphones() {
    let microphone_only = reading(Some(false), false, Some(true), false);
    assert_eq!(HeadphonesState::On, microphone_only.headphones);
    assert_eq!(Some(true), microphone_only.is_microphone_off);
    assert_eq!(Some(false), microphone_only.is_in_voice);
}

#[test]
fn another_number_of_buttons_is_unknown() {
    for count in [0, 1, 3] {
        let buttons = vec![signs(Some(false), false); count];
        let expected = HeadphonesState::Unknown(UnknownReason::ButtonsNotRecognized);
        assert_eq!(expected, DiscordReading::from_buttons(&buttons, true).headphones, "{count} buttons");
    }
}

#[test]
fn a_button_that_cannot_be_read_is_unknown() {
    let not_recognized = HeadphonesState::Unknown(UnknownReason::ButtonsNotRecognized);
    assert_eq!(not_recognized, reading(Some(true), true, None, true).headphones);
    assert_eq!(not_recognized, reading(None, true, Some(false), true).headphones);
}

#[test]
fn the_log_line_names_the_state_or_the_reason() {
    assert_eq!("headphones on, microphone on, in voice", usual(false, false).to_string());
    assert_eq!("headphones off, microphone off, not in voice", reading(Some(true), true, Some(true), false).to_string());
    assert_eq!("headphones unknown: the screen is locked", DiscordReading::unknown(UnknownReason::ScreenLocked).to_string());
}

// Only on Windows, see windows/tests-on-one-system.md.

/// The reason Windows has instead of the missing permission of the Mac.
#[test]
fn a_discord_that_runs_as_administrator_has_a_reason_of_its_own() {
    let reading = DiscordReading::unknown(UnknownReason::DiscordElevated);
    assert_eq!(HeadphonesState::Unknown(UnknownReason::DiscordElevated), reading.headphones);
    assert_eq!(None, reading.is_in_voice);
    assert_eq!("headphones unknown: Discord runs as administrator, Windows does not let Tysha reach it", reading.to_string());
}

/// The watch writes a line only when the reading changes.
#[test]
fn the_same_reading_is_equal() {
    assert_eq!(usual(true, true), usual(true, true));
    assert_ne!(usual(true, true), reading(Some(true), true, Some(false), false));
    let not_visible = DiscordReading::unknown(UnknownReason::ButtonsNotVisible);
    assert_eq!(not_visible, DiscordReading::unknown(UnknownReason::ButtonsNotVisible));
    assert_ne!(not_visible, DiscordReading::unknown(UnknownReason::ScreenLocked));
}
