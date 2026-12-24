//! Twins of windows/TyshaCore.Tests/DictationLogicTests.cs: the logic with Claude, Discord and the disk of Simulation.

#[path = "common/simulation.rs"]
mod simulation;

use simulation::{CRASH_POINTS, SeededRandom, Simulation, moments};
use tysha_core::dictation_logic::DictationPhase;
use tysha_core::discord_reading::{HeadphonesState, UnknownReason};
use tysha_core::listening_tracker::{ListeningChange, ListeningTracker};
use tysha_core::settings::Settings;

/// The unknown states of Discord. DiscordElevated stands where the Mac has notAllowed.
const UNKNOWN_REASONS: [UnknownReason; 7] = [
    UnknownReason::DiscordNotRunning,
    UnknownReason::DiscordElevated,
    UnknownReason::ScreenLocked,
    UnknownReason::DiscordNotAnswering,
    UnknownReason::ButtonsNotVisible,
    UnknownReason::ButtonsNotRecognized,
    UnknownReason::SignsDisagree,
];

// The rows of the table Behaviour in design.md, in their order (BehaviourTableTests).

#[test]
fn a_dictation_turns_the_headphones_off_and_puts_them_back() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(0.1);
    assert!(mac.discord.headphones_are_off);
    mac.wait(20.0);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(1.4);
    assert!(mac.discord.headphones_are_off);
    mac.wait(0.3);
    assert!(!mac.discord.headphones_are_off);
    assert!(mac.is_as_the_owner_left_it());
    assert_eq!(2, mac.discord.presses_by_tysha);
}

#[test]
fn headphones_turned_off_by_the_owner_are_not_touched() {
    let mut mac = Simulation::launched();
    mac.discord.owner_presses_headphones();
    mac.dictate(10.0);
    mac.wait(30.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    assert!(mac.discord.headphones_are_off);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn a_microphone_turned_off_by_the_owner_stays_off() {
    let mut mac = Simulation::launched();
    mac.discord.microphone_is_off_by_hand = true;
    mac.claude_starts();
    mac.wait(5.0);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
    assert_eq!(HeadphonesState::On, mac.discord.reading().headphones);
    assert_eq!(Some(true), mac.discord.reading().is_microphone_off);
}

#[test]
fn outside_a_voice_channel_nothing_is_pressed() {
    let mut mac = Simulation::launched();
    mac.discord.is_in_voice = false;
    mac.dictate(10.0);
    mac.wait(30.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    assert_eq!(Some(DictationPhase::Idle), mac.phase());
}

#[test]
fn without_discord_nothing_is_pressed() {
    let mut mac = Simulation::launched();
    mac.discord.unknown = Some(UnknownReason::DiscordNotRunning);
    mac.dictate(10.0);
    mac.wait(0.2); // a try may be going on at this very moment
    mac.discord.unknown = None;
    mac.wait(30.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    assert_eq!(Some(DictationPhase::Idle), mac.phase());
}

#[test]
fn an_owner_who_turns_them_on_during_a_dictation_is_not_argued_with() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.owner_presses_headphones();
    mac.wait(2.0);
    assert_eq!(Some(DictationPhase::HandsOff), mac.phase());
    assert_eq!(None, mac.mark_saved_at);
    mac.wait(60.0);
    mac.claude_stops();
    mac.wait(10.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());

    mac.claude_starts();
    mac.wait(1.0);
    assert!(mac.discord.headphones_are_off, "the next dictation is a new one");
}

/// Tysha has seen them on, so "off" is the owner's choice now.
#[test]
fn an_owner_who_turns_them_on_and_off_again_keeps_them_off() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.owner_presses_headphones();
    mac.wait(2.0);
    mac.discord.owner_presses_headphones();
    mac.wait(5.0);
    mac.claude_stops();
    mac.wait(30.0);
    assert!(mac.discord.headphones_are_off);
    assert!(mac.is_as_the_owner_left_it());
}

/// 75 ms is a microphone that blinks at the start, 0.68 s is the shortest pause between two dictations ever measured.
#[test]
fn a_short_pause_does_not_bring_the_sound_back() {
    for pause in [0.075, 0.68, 1.4] {
        let mut mac = Simulation::launched();
        mac.dictate(5.0);
        mac.wait(pause);
        assert!(mac.discord.headphones_are_off, "pause {pause}");
        mac.claude_starts();
        mac.wait(5.0);
        assert_eq!(1, mac.discord.presses_by_tysha, "pause {pause}");
        mac.claude_stops();
        mac.wait(5.0);
        assert_eq!(2, mac.discord.presses_by_tysha, "pause {pause}");
        assert!(mac.is_as_the_owner_left_it(), "pause {pause}");
    }
}

/// The blink comes while Discord is still switching.
#[test]
fn a_microphone_that_blinks_at_the_start_changes_nothing() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(0.02);
    mac.claude_stops();
    mac.wait(0.075);
    mac.claude_starts();
    mac.wait(10.0);
    assert!(mac.discord.headphones_are_off);
    assert_eq!(1, mac.discord.presses_by_tysha);
}

#[test]
fn a_short_pause_does_not_end_the_peace_with_the_owner() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.owner_presses_headphones();
    mac.wait(2.0);
    mac.claude_stops();
    mac.wait(0.68);
    mac.claude_starts();
    mac.wait(10.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(!mac.discord.headphones_are_off);
}

/// The listener reports the end in the same way, see the tests of ListeningTracker.
#[test]
fn claude_that_quits_in_the_middle_ends_the_dictation() {
    let mut mac = Simulation::launched();
    let mut tracker = ListeningTracker::default();
    assert_eq!(Some(ListeningChange::Started), tracker.update([Some(true)]));
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(Some(ListeningChange::Stopped), tracker.update([]));
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn after_a_crash_the_next_run_puts_them_back() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.kill_tysha();
    mac.claude_stops();
    mac.wait(10.0);
    assert!(mac.discord.headphones_are_off);
    mac.launch_tysha();
    mac.wait(0.2);
    assert!(!mac.discord.headphones_are_off);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn in_an_unknown_state_nothing_is_pressed_and_it_tries_again() {
    for reason in UNKNOWN_REASONS {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(reason);
        mac.claude_starts();
        mac.wait(20.0);
        assert_eq!(0, mac.discord.presses_by_tysha, "{reason:?}");
        assert_eq!(None, mac.mark_saved_at, "{reason:?}");
        mac.discord.unknown = None;
        mac.wait(1.2);
        assert!(mac.discord.headphones_are_off, "{reason:?}: the dictation is still going on");
        mac.claude_stops();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "{reason:?}");
    }
}

#[test]
fn after_the_dictation_it_is_too_late_to_turn_them_off() {
    for reason in UNKNOWN_REASONS {
        let mut mac = Simulation::launched();
        mac.discord.unknown = Some(reason);
        mac.dictate(5.0);
        mac.wait(0.2);
        mac.discord.unknown = None;
        mac.wait(30.0);
        assert_eq!(0, mac.discord.presses_by_tysha, "{reason:?}");
    }
}

/// The screen, the access to Discord or Discord itself goes away in the middle of a dictation, for any time.
#[test]
fn putting_them_back_is_never_given_up() {
    for reason in UNKNOWN_REASONS {
        for seconds in [3.0, 60.0, 36000.0] {
            let case = format!("{reason:?} for {seconds} s");
            let mut mac = Simulation::launched();
            mac.claude_starts();
            mac.wait(5.0);
            mac.discord.unknown = Some(reason);
            mac.claude_stops();
            mac.wait(seconds);
            assert!(mac.discord.headphones_are_off, "{case}");
            assert!(mac.mark_saved_at.is_some(), "{case}");
            mac.discord.unknown = None;
            mac.wait(1.2);
            assert!(mac.is_as_the_owner_left_it(), "{case}");
            assert_eq!(2, mac.discord.presses_by_tysha, "{case}");
        }
    }
}

#[test]
fn an_unknown_state_in_the_middle_is_not_the_owner() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.wait(5.0);
    mac.discord.unknown = None;
    mac.wait(5.0);
    assert_eq!(Some(DictationPhase::KeepingOff), mac.phase());
}

// The cases that the table does not have, see docs/specs/DM-CORE-003.md (OtherCasesTests).

#[test]
fn an_owner_who_enters_a_channel_during_a_dictation_is_not_heard() {
    let mut mac = Simulation::launched();
    mac.discord.is_in_voice = false;
    mac.claude_starts();
    mac.wait(10.0);
    mac.discord.is_in_voice = true;
    mac.wait(1.2);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn an_owner_who_leaves_the_channel_gets_the_headphones_back() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.is_in_voice = false;
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Nothing could be put back after the first dictation, and the second has started.
#[test]
fn a_new_dictation_before_they_are_back_keeps_them_off() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::ScreenLocked);
    mac.claude_stops();
    mac.wait(10.0);
    mac.claude_starts();
    mac.discord.unknown = None;
    mac.wait(5.0);
    assert!(mac.discord.headphones_are_off);
    assert_eq!(Some(DictationPhase::KeepingOff), mac.phase());
    assert_eq!(1, mac.discord.presses_by_tysha);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn a_new_dictation_turns_them_off_again_if_the_owner_has_put_them_back() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::DiscordElevated);
    mac.claude_stops();
    mac.wait(10.0);
    mac.discord.owner_presses_headphones();
    mac.discord.unknown = None;
    mac.claude_starts();
    mac.wait(1.0);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Step by step over the moment when they are being put back.
#[test]
fn a_new_dictation_may_start_at_any_moment() {
    for pause in moments(1.3, 1.8, 0.01) {
        let mut mac = Simulation::launched();
        mac.dictate(5.0);
        mac.wait(pause);
        mac.claude_starts();
        mac.wait(1.0);
        assert!(mac.discord.headphones_are_off, "pause {pause}");
        assert_eq!(Some(DictationPhase::KeepingOff), mac.phase(), "pause {pause}");
        assert!(mac.mark_saved_at.is_some(), "pause {pause}");
        mac.claude_stops();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "pause {pause}");
    }
}

/// The owner turns them on at the last moment of the pause, perhaps while Tysha is looking. That belongs to the old dictation,
/// and the new one starts from the beginning.
#[test]
fn a_last_look_at_the_old_dictation_does_not_spoil_the_new_one() {
    for seconds in moments(4.0, 5.2, 0.05) {
        let mut mac = Simulation::launched();
        mac.dictate(seconds);
        mac.wait(1.49);
        mac.discord.owner_presses_headphones();
        mac.wait(0.03);
        mac.claude_starts();
        mac.wait(3.0);
        assert!(mac.discord.headphones_are_off, "after {seconds} s");
        mac.claude_stops();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "after {seconds} s");
    }
}

/// Discord remembers that they are off.
#[test]
fn a_restart_of_discord_does_not_lose_them() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::DiscordNotRunning);
    mac.wait(4.0);
    mac.discord.unknown = Some(UnknownReason::ButtonsNotVisible);
    mac.discord.is_in_voice = false;
    mac.claude_stops();
    mac.wait(8.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    mac.discord.unknown = None;
    mac.wait(1.2);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn a_discord_that_forgets_after_a_restart_is_left_alone() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.claude_stops();
    mac.discord.unknown = Some(UnknownReason::DiscordNotRunning);
    mac.wait(5.0);
    mac.discord.owner_presses_headphones(); // the same button state as a Discord that starts with sound
    mac.discord.unknown = None;
    mac.wait(5.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());
}

// Tysha stops

#[test]
fn a_stopped_tysha_puts_them_back_even_in_the_middle() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.quit_tysha();
    assert!(!mac.is_running());
    assert!(mac.is_as_the_owner_left_it());
}

/// The stop comes while the button is being pressed.
#[test]
fn a_stop_at_the_very_start_loses_nothing() {
    for seconds in moments(0.0, 0.2, 0.02) {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(seconds);
        mac.quit_tysha();
        assert!(!mac.is_running(), "after {seconds} s");
        assert!(mac.is_as_the_owner_left_it(), "after {seconds} s");
    }
}

#[test]
fn a_stopped_tysha_touches_nothing_that_is_not_its_own() {
    let mut mac = Simulation::launched();
    mac.discord.owner_presses_headphones();
    mac.claude_starts();
    mac.wait(5.0);
    mac.quit_tysha();
    assert!(!mac.is_running());
    assert_eq!(0, mac.discord.presses_by_tysha);
}

/// At a logout Discord may be gone first.
#[test]
fn if_it_cannot_put_them_back_before_stopping_the_next_run_does() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.unknown = Some(UnknownReason::DiscordNotRunning);
    mac.quit_tysha();
    assert!(!mac.is_running());
    assert!(mac.mark_saved_at.is_some());
    mac.claude_stops();
    mac.wait(120.0);
    mac.launch_tysha();
    mac.wait(10.0);
    mac.discord.unknown = None;
    mac.wait(1.2);
    assert!(mac.is_as_the_owner_left_it());
}

// Tysha crashes

/// Crashes everywhere: at any moment, before and after the mark and the press, and starts again during or after the
/// dictation.
#[test]
fn a_crash_at_any_moment_loses_nothing() {
    for headphones_are_off_by_the_owner in [false, true] {
        for moment in moments(0.0, 9.0, 0.05) {
            for downtime in [0.0, 1.0, 5.0, 300.0] {
                let case = format!("off by the owner: {headphones_are_off_by_the_owner}, moment {moment}, down for {downtime} s");
                let mut mac = Simulation::new();
                if headphones_are_off_by_the_owner {
                    mac.discord.owner_presses_headphones();
                }
                mac.launch_tysha();
                mac.claude_starts();
                mac.wait(f64::min(moment, 5.0));
                if moment > 5.0 {
                    mac.claude_stops();
                    mac.wait(moment - 5.0);
                }
                mac.kill_tysha();
                mac.wait(downtime);
                mac.launch_tysha();
                mac.wait(3.0);
                if moment <= 5.0 {
                    assert!(mac.discord.headphones_are_off, "{case}: the dictation is still going on");
                    mac.claude_stops();
                    mac.wait(5.0);
                }
                assert!(mac.is_as_the_owner_left_it(), "{case}");
                if headphones_are_off_by_the_owner {
                    assert_eq!(0, mac.discord.presses_by_tysha, "{case}");
                }
            }
        }
    }
}

#[test]
fn a_crash_around_the_press_loses_nothing() {
    for point in CRASH_POINTS {
        let mut mac = Simulation::launched();
        mac.crash_at = Some(point);
        mac.claude_starts();
        mac.wait(5.0);
        assert!(!mac.is_running(), "{point:?}");
        mac.claude_stops();
        mac.wait(5.0);
        mac.launch_tysha();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "{point:?}");
    }
}

#[test]
fn a_crash_while_putting_them_back_loses_nothing() {
    for point in CRASH_POINTS {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(5.0);
        mac.crash_at = Some(point);
        mac.claude_stops();
        mac.wait(5.0);
        assert!(!mac.is_running(), "{point:?}");
        mac.launch_tysha();
        mac.wait(5.0);
        assert!(mac.is_as_the_owner_left_it(), "{point:?}");
    }
}

#[test]
fn headphones_that_the_owner_put_back_after_a_crash_are_not_touched() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.kill_tysha();
    mac.claude_stops();
    mac.discord.owner_presses_headphones();
    mac.launch_tysha();
    mac.wait(5.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());

    mac.discord.owner_presses_headphones();
    mac.dictate(5.0);
    mac.wait(30.0);
    assert!(mac.discord.headphones_are_off, "the old mark is gone, so this is the owner's choice");
    assert_eq!(1, mac.discord.presses_by_tysha);
}

/// Nobody saw it, so only the age of the mark can tell.
#[test]
fn after_a_long_time_without_tysha_they_belong_to_the_owner() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.kill_tysha();
    mac.claude_stops();
    mac.discord.owner_presses_headphones();
    mac.discord.owner_presses_headphones();
    mac.wait(Settings::default().oldest_mark_seconds + 2.0);
    mac.launch_tysha();
    mac.wait(30.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(mac.discord.headphones_are_off);
    assert!(mac.is_as_the_owner_left_it());
}

/// The age counts from the last look, not from the press.
#[test]
fn a_long_dictation_does_not_make_the_mark_old() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(3600.0);
    mac.kill_tysha();
    mac.claude_stops();
    mac.wait(30.0);
    mac.launch_tysha();
    mac.wait(5.0);
    assert_eq!(2, mac.discord.presses_by_tysha);
    assert!(mac.is_as_the_owner_left_it());
}

#[test]
fn a_clock_that_was_moved_makes_the_mark_useless() {
    for (seconds, is_still_good) in [(-3600.0, false), (-1.0, true), (3600.0, false)] {
        let mut mac = Simulation::launched();
        mac.claude_starts();
        mac.wait(5.0);
        mac.kill_tysha();
        mac.claude_stops();
        mac.clock_jumps(seconds);
        mac.launch_tysha();
        mac.wait(5.0);
        assert_eq!(!is_still_good, mac.discord.headphones_are_off, "jump of {seconds} s");
        assert_eq!(None, mac.mark_saved_at, "jump of {seconds} s");
    }
}

// Discord or the disk does not do what it is told

#[test]
fn without_a_mark_nothing_is_pressed() {
    let mut mac = Simulation::launched();
    mac.disk_is_full = true;
    mac.claude_starts();
    mac.wait(5.0);
    assert_eq!(0, mac.discord.presses_by_tysha);
    mac.disk_is_full = false;
    mac.wait(1.2);
    assert!(mac.discord.headphones_are_off);
}

#[test]
fn a_press_that_was_not_confirmed_is_not_repeated_at_once() {
    let mut mac = Simulation::launched();
    mac.discord.is_deaf = true;
    mac.claude_starts();
    mac.wait(9.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    assert!(mac.mark_saved_at.is_some());
    mac.discord.is_deaf = false;
    mac.wait(2.0);
    assert!(mac.discord.headphones_are_off);
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Discord carries the press out only after the dictation.
#[test]
fn a_press_that_works_late_is_still_undone() {
    let mut mac = Simulation::launched();
    mac.discord.is_deaf = true;
    mac.dictate(2.0);
    mac.wait(4.0);
    mac.discord.is_deaf = false;
    mac.discord.press_by_tysha();
    assert!(mac.discord.headphones_are_off);
    mac.wait(10.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// The same, but the next dictation is already going on. Two presses in a row would undo each other.
#[test]
fn a_new_dictation_does_not_press_again_before_discord_has_settled() {
    let mut mac = Simulation::launched();
    mac.discord.is_deaf = true;
    mac.dictate(2.0);
    mac.wait(2.0);
    mac.claude_starts();
    mac.wait(3.0);
    assert_eq!(1, mac.discord.presses_by_tysha);
    mac.discord.is_deaf = false;
    mac.discord.press_by_tysha();
    mac.wait(10.0);
    assert!(mac.discord.headphones_are_off);
    assert_eq!(Some(DictationPhase::KeepingOff), mac.phase());
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

/// Discord is slow when they are being put back, and the next dictation has started.
#[test]
fn a_late_press_back_does_not_spoil_the_new_dictation() {
    let mut mac = Simulation::launched();
    mac.claude_starts();
    mac.wait(5.0);
    mac.discord.is_deaf = true;
    mac.claude_stops();
    mac.wait(3.0);
    assert_eq!(2, mac.discord.presses_by_tysha);
    mac.claude_starts();
    mac.wait(2.0);
    mac.discord.is_deaf = false;
    mac.discord.press_by_tysha();
    assert!(!mac.discord.headphones_are_off);
    mac.wait(10.0);
    assert!(mac.discord.headphones_are_off);
    assert_eq!(Some(DictationPhase::KeepingOff), mac.phase());
    mac.claude_stops();
    mac.wait(5.0);
    assert!(mac.is_as_the_owner_left_it());
}

// Everything at once

/// Ten thousand random stories. The owner presses only where Tysha can see it: what nobody saw, nobody knows.
#[test]
fn whatever_happens_the_owner_gets_what_they_left() {
    for seed in 0..10_000_u64 {
        let mut random = SeededRandom::new(seed);
        let mut mac = Simulation::new();
        mac.step_seconds = random.element(&[0.1, 0.1, 0.4, 1.2]);
        mac.launch_tysha();
        let mut is_listening = false;
        for _ in 0..25 {
            match random.below(10) {
                0..=3 => {
                    if is_listening {
                        mac.claude_stops();
                    } else {
                        mac.claude_starts();
                    }
                    is_listening = !is_listening;
                }
                4 => {
                    mac.discord.unknown =
                        if mac.discord.unknown.is_none() { Some(random.element(&UNKNOWN_REASONS)) } else { None };
                }
                5 => mac.discord.is_in_voice = !mac.discord.is_in_voice,
                6 => mac.kill_tysha(),
                7 => {
                    if !mac.is_running() {
                        mac.launch_tysha();
                    }
                }
                _ => {
                    if mac.is_running() && mac.discord.unknown.is_none() {
                        mac.wait(2.5);
                        mac.discord.owner_presses_headphones();
                        mac.wait(2.5);
                    }
                }
            }
            mac.wait(random.element(&[0.0, 0.03, 0.3, 1.45, 1.55, 4.0]));
        }
        if is_listening {
            mac.claude_stops();
        }
        mac.discord.unknown = None;
        if !mac.is_running() {
            mac.launch_tysha();
        }
        mac.wait(15.0);
        assert!(mac.is_as_the_owner_left_it(), "seed {seed}");
        assert_eq!(Some(DictationPhase::Idle), mac.phase(), "seed {seed}");
    }
}

/// The same with pauses. A second test, so that the stories above stay as they were.
#[test]
fn whatever_happens_with_pauses_the_owner_gets_what_they_left() {
    for seed in 0..10_000_u64 {
        let mut random = SeededRandom::new(seed);
        let mut mac = Simulation::new();
        mac.step_seconds = random.element(&[0.1, 0.1, 0.4, 1.2]);
        mac.launch_tysha();
        let mut is_listening = false;
        for _ in 0..25 {
            match random.below(12) {
                0..=3 => {
                    if is_listening {
                        mac.claude_stops();
                    } else {
                        mac.claude_starts();
                    }
                    is_listening = !is_listening;
                }
                4 => {
                    mac.discord.unknown =
                        if mac.discord.unknown.is_none() { Some(random.element(&UNKNOWN_REASONS)) } else { None };
                }
                5 => mac.discord.is_in_voice = !mac.discord.is_in_voice,
                6 => mac.kill_tysha(),
                7 => {
                    if !mac.is_running() {
                        mac.launch_tysha();
                    }
                }
                8..=10 => {
                    if mac.is_paused_on_disk {
                        mac.resume_tysha();
                    } else {
                        mac.pause_tysha();
                    }
                }
                _ => {
                    if mac.is_running() && mac.discord.unknown.is_none() {
                        mac.wait(2.5);
                        mac.discord.owner_presses_headphones();
                        mac.wait(2.5);
                        continue;
                    }
                }
            }
            mac.wait(random.element(&[0.0, 0.03, 0.3, 1.45, 1.55, 4.0]));
            if mac.is_paused_on_disk && mac.is_running() && mac.discord.unknown.is_none() {
                // At most a step that is going on, a second until the next try, and that try.
                mac.wait(1.01 + 2.0 * mac.step_seconds);
                assert!(mac.is_as_the_owner_left_it(), "seed {seed}, paused");
            }
        }
        if is_listening {
            mac.claude_stops();
        }
        mac.discord.unknown = None;
        if !mac.is_running() {
            mac.launch_tysha();
        }
        mac.wait(15.0);
        assert!(mac.is_as_the_owner_left_it(), "seed {seed}");
        assert_eq!(Some(DictationPhase::Idle), mac.phase(), "seed {seed}");
    }
}
