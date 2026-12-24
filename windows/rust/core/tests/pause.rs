//! Twins of windows/TyshaCore.Tests/PauseTests.cs: the pause that the owner chooses in the menu, see docs/specs/DM-APP-003.md.

mod common;
#[path = "common/simulation.rs"]
mod simulation;

use common::TemporaryFolder;
use simulation::{Simulation, moments};
use tysha_core::dictation_logic::{DictationLogic, DictationPhase};
use tysha_core::discord_reading::UnknownReason;
use tysha_core::marks::{PauseMark, TurnedOffMark};

#[test]
fn a_paused_tysha_turns_nothing_off() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    for _ in 0..3 {
        mac.dictate(10.0);
        mac.wait(10.0);
    }
    assert_eq!(0, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn after_the_pause_the_next_dictation_turns_them_off() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    mac.dictate(10.0);
    mac.wait(10.0);
    mac.resume_tysha();
    mac.wait(60.0);
    assert_eq!(0, mac.discord.presses_by_tysha, "nobody is dictating");
    mac.claude_starts();
    mac.wait(0.1);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Every moment of a dictation: while the button is being pressed, while they are off, in the silence after it and while they
/// are being put back.
#[test]
fn a_pause_at_any_moment_puts_them_back_at_once() {
    for moment in moments(0.0, 7.0, 0.05) {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(f64::min(moment, 5.0));
        if moment > 5.0 {
            mac.claude_stops();
            mac.wait(moment - 5.0);
        }
        mac.pause_tysha();
        mac.wait(0.21); // a step that is going on, and one more
        assert!(mac.is_as_the_owner_left_it(), "moment {moment}");
        let presses = mac.discord.presses_by_tysha;
        mac.wait(5.0);
        mac.claude_stops();
        mac.wait(5.0);
        assert_eq!(presses, mac.discord.presses_by_tysha, "moment {moment}");
        assert_eq!(Some(DictationPhase::Idle), mac.phase(), "moment {moment}");
    }
}

#[test]
fn a_pause_does_not_touch_what_the_owner_has_turned_off() {
    let mut mac = Simulation::launched();
    mac.discord.owner_presses_headphones();
    mac.claude_starts();
    mac.wait(5.0);
    mac.pause_tysha();
    mac.wait(5.0);
    mac.resume_tysha();
    mac.wait(5.0);
    mac.claude_stops();
    mac.wait(5.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn a_pause_never_gives_up_putting_them_back() {
    for reason in [UnknownReason::ScreenLocked, UnknownReason::DiscordElevated, UnknownReason::DiscordNotRunning] {
        for seconds in [3.0, 3600.0] {
            let case = format!("{reason:?} for {seconds} s");
            let mut mac = Simulation::launched();
            mac.claude_starts();
            mac.wait(5.0);
            mac.discord.unknown = Some(reason);
            mac.pause_tysha();
            mac.wait(seconds);
            assert!(mac.discord.headphones_are_off, "{case}");
            assert!(mac.mark_saved_at.is_some(), "{case}");
            mac.discord.unknown = None;
            mac.wait(1.2);
            assert!(mac.is_as_the_owner_left_it(), "{case}: the dictation is still going on");
        }
    }
}

/// The press has gone out, and Discord carries it out only after the pause.
#[test]
fn a_press_that_works_late_is_still_undone_in_a_pause() {
    let mut mac = Simulation::launched();
    mac.discord.is_deaf = true;
    mac.claude_starts();
    mac.wait(0.05);
    mac.pause_tysha();
    mac.wait(3.0);
    mac.discord.is_deaf = false;
    mac.discord.press_by_tysha();
    assert!(mac.discord.headphones_are_off);
    mac.wait(10.0);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn resuming_in_the_middle_of_a_dictation_turns_them_off() {
    for pause in moments(0.0, 0.5, 0.05) {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(5.0);
        mac.pause_tysha();
        mac.wait(pause);
        mac.resume_tysha();
        mac.wait(0.4);
        assert!(mac.discord.headphones_are_off, "pause {pause}");
        assert_eq!(Some(DictationPhase::KeepingOff), mac.phase(), "pause {pause}");
        mac.claude_stops();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "pause {pause}");
    }
}

#[test]
fn a_dictation_that_has_begun_in_a_pause_is_turned_off_when_resumed() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    mac.claude_starts();
    mac.wait(5.0);
    assert!(!mac.discord.headphones_are_off);
    mac.resume_tysha();
    mac.wait(0.1);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Resuming must not do what a pause between two phrases does not do either.
#[test]
fn resuming_in_the_silence_after_a_dictation_waits_for_the_next_one() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    mac.dictate(5.0);
    mac.wait(0.3);
    mac.resume_tysha();
    mac.wait(0.3);
    assert_eq!(0, mac.discord.presses_by_tysha);
    mac.claude_starts();
    mac.wait(0.1);
    assert!(mac.discord.headphones_are_off);
}

#[test]
fn choosing_the_same_twice_changes_nothing() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.resume_tysha();
    mac.wait(5.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    mac.pause_tysha();
    mac.wait(1.0);
    mac.pause_tysha();
    mac.wait(5.0);
    assert_eq!(2, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());
}

// Tysha stops or crashes

#[test]
fn a_restart_does_not_end_the_pause() {
    let mut mac = Simulation::launched();
    mac.pause_tysha();
    mac.kill_tysha();
    mac.wait(3600.0);
    mac.launch_tysha();
    assert_eq!(Some(true), mac.logic.as_ref().map(DictationLogic::is_paused));
    mac.dictate(5.0);
    mac.wait(5.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    mac.resume_tysha();
    mac.quit_tysha();
    mac.launch_tysha();
    assert_eq!(Some(false), mac.logic.as_ref().map(DictationLogic::is_paused));
}

/// The pause could not put them back before the crash.
#[test]
fn after_a_crash_a_paused_run_still_puts_them_back() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.pause_tysha();
    mac.wait(3.0);
    mac.kill_tysha();
    mac.discord.unknown = None;
    mac.wait(5.0);
    mac.launch_tysha();
    mac.wait(0.2);
    assert!(mac.is_as_the_owner_left_it(), "the dictation is still going on");
    mac.wait(10.0);
    assert_eq!(2, mac.discord.presses_by_tysha);
}

#[test]
fn quitting_right_after_a_pause_loses_nothing() {
    for seconds in moments(0.0, 0.4, 0.02) {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(5.0);
        mac.pause_tysha();
        mac.wait(seconds);
        mac.quit_tysha();
        assert!(!mac.is_running(), "after {seconds} s");
        assert!(mac.is_as_the_owner_left_it(), "after {seconds} s");
    }
}

// The mark of the pause (PauseMarkTests)

#[test]
fn is_there_only_between_saving_and_removing() {
    let folder = TemporaryFolder::new();
    let mark = PauseMark::new(folder.path());

    assert!(!mark.is_there());
    mark.save().unwrap();
    mark.save().unwrap();
    assert!(PauseMark::new(folder.path()).is_there(), "the next run sees it");
    assert_ne!(TurnedOffMark::new(folder.path()).file(), mark.file());
    mark.remove().unwrap();
    assert!(!mark.is_there());
    mark.remove().unwrap();
}

#[test]
fn says_when_it_cannot_be_saved() {
    let folder = TemporaryFolder::new();
    let mark = PauseMark::new(&folder.path().join("nowhere").join("at").join("all"));
    assert!(mark.save().is_err());
}
