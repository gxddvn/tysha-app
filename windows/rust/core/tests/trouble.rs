//! Twins of windows/TyshaCore.Tests/TroubleTests.cs: what the owner sees as an error, when it comes and when it goes, see
//! docs/specs/DM-APP-004.md. DiscordElevated stands where the Mac has notAllowed.

#[path = "common/simulation.rs"]
mod simulation;

use simulation::{Simulation, moments};
use tysha_core::discord_reading::UnknownReason;
use tysha_core::settings::Settings;
use tysha_core::status::{Message, Status};
use tysha_core::trouble::Trouble;

fn status(mac: &Simulation, can_reach_discord: bool) -> Status {
    Status::of(mac.logic.as_ref().unwrap(), can_reach_discord, true, None)
}

fn message(mac: &Simulation) -> Message {
    status(mac, true).message
}

#[test]
fn a_dictation_that_friends_hear_is_an_error() {
    for (reason, trouble) in [
        (UnknownReason::ButtonsNotVisible, Trouble::ButtonsNotVisible),
        (UnknownReason::ButtonsNotRecognized, Trouble::ButtonsStrange),
        (UnknownReason::SignsDisagree, Trouble::ButtonsStrange),
        (UnknownReason::DiscordNotAnswering, Trouble::DiscordNotAnswering),
    ] {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(reason);
        mac.claude_starts();
        mac.wait(0.2);
        assert_eq!(Message::Failed(trouble), message(&mac), "{reason:?}: at once, a dictation may be short");
        mac.claude_stops();
        mac.wait(60.0);
        assert_eq!(Message::Failed(trouble), message(&mac), "{reason:?}: the owner may look at it later");
        assert_eq!(0, mac.discord.presses_by_tysha, "{reason:?}");
    }
}

/// There is nothing to repair in any of these.
#[test]
fn an_ordinary_state_is_not_an_error() {
    for reason in [UnknownReason::DiscordNotRunning, UnknownReason::ScreenLocked, UnknownReason::DiscordElevated] {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(reason);
        mac.claude_starts();
        mac.wait(5.0);
        assert_eq!(Message::LeavesDictationAlone, message(&mac), "{reason:?}");
        mac.claude_stops();
        mac.wait(5.0);
        assert_eq!(Message::Waiting, message(&mac), "{reason:?}");
        assert_eq!(0, mac.checks, "{reason:?}");
    }
}

#[test]
fn outside_a_voice_channel_there_is_no_error() {
    let mut mac = Simulation::launched();
    mac.discord.is_in_voice = false;
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(Message::LeavesDictationAlone, message(&mac));
}

#[test]
fn it_goes_away_in_the_same_dictation() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = None;
    mac.wait(2.0);
    assert_eq!(Message::KeepsSoundOff, message(&mac));
    mac.claude_stops();
    mac.wait(5.0);
    assert_eq!(Message::Waiting, message(&mac));
    assert_eq!(0, mac.checks);
}

/// The owner opens the window of Discord and sees that it has helped.
#[test]
fn it_goes_away_without_a_dictation() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.dictate(5.0);
    mac.wait(30.0);
    assert_eq!(Message::Failed(Trouble::ButtonsNotVisible), message(&mac));
    mac.discord.unknown = None;
    mac.wait(Settings::default().check_interval_seconds + 0.2);
    assert_eq!(Message::Waiting, message(&mac));
    let checks = mac.checks;
    mac.wait(3600.0);
    assert_eq!(checks, mac.checks, "without trouble Tysha leaves Discord alone");
    assert_eq!(0, mac.discord.presses_by_tysha);
}

#[test]
fn a_closed_discord_ends_it() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::DiscordNotAnswering);
    mac.dictate(5.0);
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::DiscordNotRunning);
    mac.wait(10.0);
    assert_eq!(Message::Waiting, message(&mac));
}

#[test]
fn a_locked_screen_does_not_hide_it() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.dictate(5.0);
    mac.discord.unknown = Some(UnknownReason::ScreenLocked);
    mac.wait(600.0);
    assert_eq!(Message::Failed(Trouble::ButtonsNotVisible), message(&mac));
}

#[test]
fn a_pause_looks_at_nothing() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.dictate(5.0);
    mac.wait(5.0);
    mac.pause_tysha();
    let checks = mac.checks;
    mac.wait(600.0);
    assert_eq!(checks, mac.checks);
    assert_eq!(Message::Sleeps, message(&mac));
    mac.discord.unknown = None;
    mac.resume_tysha();
    mac.wait(1.0);
    assert_eq!(Message::Waiting, message(&mac));
}

/// A check is only a look. A dictation that starts in the middle of it goes on as always.
#[test]
fn a_dictation_may_start_during_a_check() {
    for moment in moments(0.0, 6.0, 0.05) {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
        mac.dictate(5.0);
        mac.wait(10.0);
        mac.discord.unknown = None;
        mac.wait(moment);
        mac.claude_starts();
        mac.wait(0.2);
        assert!(mac.discord.headphones_are_off, "moment {moment}");
        assert_eq!(Message::KeepsSoundOff, message(&mac), "moment {moment}");
        mac.claude_stops();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "moment {moment}");
        assert_eq!(2, mac.discord.presses_by_tysha, "moment {moment}");
    }
}

/// A slow Discord holds a check up, and the new dictation waits for that one look, not longer.
#[test]
fn a_dictation_waits_for_one_slow_check_at_most() {
    for moment in moments(0.0, 9.0, 0.25) {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(UnknownReason::DiscordNotAnswering);
        mac.dictate(5.0);
        mac.wait(10.0);
        mac.step_seconds = 2.0;
        mac.discord.unknown = None;
        mac.wait(moment);
        mac.claude_starts();
        mac.wait(2.0 * mac.step_seconds + 0.1);
        assert!(mac.discord.headphones_are_off, "moment {moment}");
        mac.claude_stops();
        mac.wait(20.0);
        assert!(mac.is_as_the_owner_left_it(), "moment {moment}");
        assert_eq!(2, mac.discord.presses_by_tysha, "moment {moment}");
    }
}

#[test]
fn a_pause_may_come_in_the_middle_of_a_slow_check() {
    for moment in moments(0.0, 9.0, 0.25) {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
        mac.dictate(5.0);
        mac.step_seconds = 2.0;
        mac.wait(10.0 + moment);
        mac.pause_tysha();
        let checks = mac.checks;
        mac.wait(600.0);
        assert!(mac.checks <= checks + 1, "moment {moment}");
        assert_eq!(Message::Sleeps, message(&mac), "moment {moment}");
        mac.resume_tysha();
        mac.wait(10.0);
        assert_eq!(Message::Failed(Trouble::ButtonsNotVisible), message(&mac), "moment {moment}");
        mac.quit_tysha();
        assert!(!mac.is_running(), "moment {moment}");
        assert_eq!(0, mac.discord.presses_by_tysha, "moment {moment}");
    }
}

#[test]
fn it_looks_only_once_in_a_while() {
    for reason in [UnknownReason::ButtonsNotVisible, UnknownReason::ScreenLocked] {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
        mac.dictate(5.0);
        mac.wait(5.0);
        mac.discord.unknown = Some(reason);
        let checks = mac.checks;
        mac.wait(600.0);
        let looked = mac.checks - checks;
        assert!((100..=120).contains(&looked), "{reason:?}: {looked} checks");
    }
}

/// The menu then speaks of the access to Discord, and what was wrong before is seen anew at the next dictation.
#[test]
fn a_lost_access_to_discord_takes_its_place() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.dictate(5.0);
    mac.discord.unknown = Some(UnknownReason::DiscordElevated);
    mac.wait(10.0);
    assert_eq!(Message::NeedsAccess, status(&mac, false).message);
    let checks = mac.checks;
    mac.wait(600.0);
    assert_eq!(checks, mac.checks);
}

#[test]
fn a_press_that_discord_ignores_is_an_error() {
    let mut mac = Simulation::launched();
    mac.discord.is_deaf = true;
    mac.claude_starts();
    mac.wait(2.0);
    assert_eq!(Message::Failed(Trouble::PressIgnored), message(&mac));
    mac.discord.is_deaf = false;
    mac.wait(15.0);
    assert_eq!(Message::KeepsSoundOff, message(&mac));
}

#[test]
fn headphones_that_do_not_come_back_are_an_error() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(Message::KeepsSoundOff, message(&mac));
    mac.discord.unknown = Some(UnknownReason::DiscordNotAnswering);
    mac.wait(5.0);
    assert_eq!(Message::KeepsSoundOff, message(&mac), "nothing has to be pressed yet");
    mac.claude_stops();
    mac.wait(5.0);
    assert_eq!(Message::CannotBringSoundBack(Trouble::DiscordNotAnswering), message(&mac));
    mac.discord.unknown = None;
    mac.wait(2.0);
    assert_eq!(Message::Waiting, message(&mac));
    assert!(mac.is_as_the_owner_left_it());
}

/// Discord tells nothing about the disk, so only the next dictation can end this one.
#[test]
fn a_full_disk_is_an_error_until_the_next_dictation() {
    let mut mac = Simulation::launched();
    mac.disk_is_full = true;
    mac.dictate(5.0);
    mac.wait(60.0);
    assert_eq!(Message::Failed(Trouble::MarkNotSaved), message(&mac));
    assert_eq!(0, mac.checks);
    mac.disk_is_full = false;
    mac.dictate(5.0);
    mac.wait(5.0);
    assert_eq!(Message::Waiting, message(&mac));
}

#[test]
fn a_quit_does_not_wait_for_the_check() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.dictate(5.0);
    mac.wait(12.0);
    mac.quit_tysha();
    assert!(!mac.is_running());
}
