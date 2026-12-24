//! Twins of windows/TyshaCore.Tests/StatusTests.cs: which icon and which message the owner sees. Windows has no Accessibility
//! permission: its place is whether Tysha can reach Discord, which it cannot while Discord runs as administrator.

#[path = "common/simulation.rs"]
mod simulation;

use simulation::Simulation;
use tysha_core::discord_reading::UnknownReason;
use tysha_core::status::{Message, Mood, Status};
use tysha_core::trouble::Trouble;

/// The status with everything else as usual: the microphone is visible and nothing was said before.
fn status(mac: &Simulation, can_reach_discord: bool) -> Status {
    Status::of(mac.logic.as_ref().unwrap(), can_reach_discord, true, None)
}

#[test]
fn follows_an_ordinary_dictation() {
    let mut mac = Simulation::launched();
    assert_eq!(Mood::Active, status(&mac, true).mood());
    assert_eq!(Message::Waiting, status(&mac, true).message);
    mac.claude_starts();
    assert_eq!(Mood::Active, status(&mac, true).mood(), "they are not off yet");
    mac.wait(5.0);
    assert_eq!(Mood::SoundOff, status(&mac, true).mood());
    assert_eq!(Message::KeepsSoundOff, status(&mac, true).message);
    mac.claude_stops();
    mac.wait(1.55);
    assert_eq!(Message::BringsSoundBack, status(&mac, true).message);
    mac.wait(5.0);
    assert_eq!(Mood::Active, status(&mac, true).mood());
    assert_eq!(Message::Waiting, status(&mac, true).message);
}

/// Between the choice of the owner and the answer of Discord goes a moment. Nothing may flash in the menu then.
#[test]
fn nothing_flashes_while_discord_is_being_asked() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.pause_tysha();
    mac.wait(5.0);
    mac.resume_tysha();
    mac.wait(5.0);
    mac.claude_stops();
    mac.wait(5.0);
    assert_eq!(
        vec![
            Message::Waiting,
            Message::KeepsSoundOff,
            Message::BringsSoundBack,
            Message::Sleeps,
            Message::KeepsSoundOff,
            Message::BringsSoundBack,
            Message::Waiting,
        ],
        mac.shown
    );
}

#[test]
fn a_dictation_to_leave_alone_is_named_once_that_is_known() {
    let mut mac = Simulation::launched();
    mac.discord.is_in_voice = false;
    mac.claude_starts();
    mac.wait(0.05);
    assert_eq!(vec![Message::Waiting], mac.shown);
    mac.wait(60.0);
    assert_eq!(vec![Message::Waiting, Message::LeavesDictationAlone], mac.shown);
    mac.pause_tysha();
    mac.resume_tysha();
    mac.wait(60.0);
    assert_eq!(vec![Message::Waiting, Message::LeavesDictationAlone, Message::Sleeps, Message::LeavesDictationAlone], mac.shown);
}

/// The button changes at once, only the cat wakes up a moment later.
#[test]
fn resume_is_seen_at_once_on_the_button() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    mac.claude_starts();
    mac.resume_tysha();
    let logic = mac.logic.as_ref().unwrap();
    assert!(!Status::of(logic, true, true, Some(Message::Sleeps)).is_paused);
    assert_eq!(Message::NeedsAccess, Status::of(logic, false, true, Some(Message::Sleeps)).message);
}

/// The next dictation starts right when the sound comes back: it goes off again, and green is never seen.
#[test]
fn a_dictation_that_starts_at_the_end_of_another_does_not_flash() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.claude_stops();
    mac.wait(1.55);
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(vec![Message::Waiting, Message::KeepsSoundOff, Message::BringsSoundBack, Message::KeepsSoundOff], mac.shown);
}

#[test]
fn says_that_it_leaves_a_dictation_alone() {
    let mut mac = Simulation::launched();
    mac.discord.owner_presses_headphones();
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(Mood::Active, status(&mac, true).mood());
    assert_eq!(Message::LeavesDictationAlone, status(&mac, true).message);
    mac.claude_stops();
    mac.wait(5.0);
    assert_eq!(Message::Waiting, status(&mac, true).message);
}

#[test]
fn a_pause_is_seen_all_the_time() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    assert_eq!(Mood::Paused, status(&mac, true).mood());
    assert!(status(&mac, true).is_paused);
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(Message::Sleeps, status(&mac, true).message);
    mac.resume_tysha();
    mac.wait(1.0);
    assert_eq!(Mood::SoundOff, status(&mac, true).mood());
    assert!(!status(&mac, true).is_paused);
}

#[test]
fn headphones_that_are_still_off_come_before_the_pause() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::ScreenLocked);
    mac.pause_tysha();
    mac.wait(5.0);
    assert_eq!(Message::BringsSoundBack, status(&mac, true).message);
    assert!(status(&mac, true).is_paused, "the menu offers to resume");
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.wait(5.0);
    assert_eq!(Message::CannotBringSoundBack(Trouble::ButtonsNotVisible), status(&mac, true).message);
    assert_eq!(Message::NeedsAccessToBringSoundBack, status(&mac, false).message);
    assert_eq!(Mood::NoAccess, status(&mac, false).mood());
    mac.discord.unknown = None;
    mac.wait(5.0);
    assert_eq!(Mood::Paused, status(&mac, true).mood());
}

#[test]
fn without_access_to_discord_it_says_so() {
    let mut mac = Simulation::launched();
    assert_eq!(Message::NeedsAccess, status(&mac, false).message);
    assert_eq!(Mood::NoAccess, status(&mac, false).mood());
    assert!(!status(&mac, false).can_reach_discord);
    mac.pause_tysha();
    assert_eq!(Mood::Paused, status(&mac, false).mood(), "in a pause the access is not needed");
    assert_eq!(Message::SleepsWithoutAccess, status(&mac, false).message, "but the menu still says what to change");
}

#[test]
fn without_the_microphone_it_says_so() {
    let mut mac = Simulation::launched();
    let without_microphone =
        |mac: &Simulation, can_reach_discord| Status::of(mac.logic.as_ref().unwrap(), can_reach_discord, false, None);
    assert_eq!(Message::Failed(Trouble::MicrophoneNotVisible), without_microphone(&mac, true).message);
    assert_eq!(Mood::NoAccess, without_microphone(&mac, false).mood());
    mac.pause_tysha();
    assert_eq!(Mood::Paused, without_microphone(&mac, true).mood());
}
