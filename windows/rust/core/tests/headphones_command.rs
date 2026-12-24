//! Twins of windows/TyshaCore.Tests/HeadphonesCommandTests.cs.

use tysha_core::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::headphones_command::{HeadphonesCommand, HeadphonesDecision, HeadphonesResult, LeaveAloneReason};

fn signs(is_pressed: Option<bool>, is_red: bool) -> ButtonSigns {
    ButtonSigns { is_pressed, is_red }
}

fn reading(off: bool, in_voice: bool, microphone_off: bool) -> DiscordReading {
    DiscordReading::from_buttons(&[signs(Some(off || microphone_off), off), signs(Some(off), off)], in_voice)
}

#[test]
fn presses_only_to_change_the_state() {
    assert_eq!(HeadphonesDecision::Press, HeadphonesCommand::TurnOff.decision(&reading(false, true, false)));
    assert_eq!(HeadphonesDecision::Press, HeadphonesCommand::TurnOn.decision(&reading(true, true, false)));
}

#[test]
fn a_repeated_command_does_not_toggle_back() {
    let already_so = HeadphonesDecision::LeaveAlone(LeaveAloneReason::AlreadySo);
    assert_eq!(already_so, HeadphonesCommand::TurnOff.decision(&reading(true, true, false)));
    assert_eq!(already_so, HeadphonesCommand::TurnOn.decision(&reading(false, true, false)));
}

#[test]
fn a_microphone_turned_off_by_hand_changes_nothing() {
    assert_eq!(HeadphonesDecision::Press, HeadphonesCommand::TurnOff.decision(&reading(false, true, true)));
}

#[test]
fn outside_a_voice_channel_only_turning_on_works() {
    assert_eq!(
        HeadphonesDecision::LeaveAlone(LeaveAloneReason::NotInVoice),
        HeadphonesCommand::TurnOff.decision(&reading(false, false, false))
    );
    assert_eq!(HeadphonesDecision::Press, HeadphonesCommand::TurnOn.decision(&reading(true, false, false)));
}

/// Every reason Windows has: the Mac's, without the permission and with Discord run as administrator.
#[test]
fn an_unknown_state_never_leads_to_a_press() {
    for reason in UnknownReason::ALL {
        for command in [HeadphonesCommand::TurnOff, HeadphonesCommand::TurnOn] {
            assert_eq!(
                HeadphonesDecision::LeaveAlone(LeaveAloneReason::Unknown(reason)),
                command.decision(&DiscordReading::unknown(reason))
            );
        }
    }
}

/// The value changes at once by itself, the red look only together with Discord.
#[test]
fn a_press_counts_only_when_discord_shows_it() {
    assert!(!HeadphonesCommand::TurnOff.is_confirmed(signs(Some(true), false)));
    assert!(HeadphonesCommand::TurnOff.is_confirmed(signs(Some(true), true)));
    assert!(!HeadphonesCommand::TurnOn.is_confirmed(signs(Some(false), true)));
    assert!(HeadphonesCommand::TurnOn.is_confirmed(signs(Some(false), false)));
    assert!(!HeadphonesCommand::TurnOff.is_confirmed(signs(None, true)));
}

#[test]
fn the_log_line_says_what_happened_and_why() {
    assert_eq!("done, Discord switched in 27 ms", HeadphonesResult::Switched(27).to_string());
    assert_eq!(
        "nothing pressed, state unknown: Discord runs as administrator, Windows does not let Tysha reach it",
        HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(UnknownReason::DiscordElevated)).to_string()
    );
    assert_eq!(
        "pressed, but Discord did not confirm, now headphones on",
        HeadphonesResult::NotConfirmed(HeadphonesState::On).to_string()
    );
}
