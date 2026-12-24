//! Twins of windows/TyshaCore.Tests/ListeningTrackerTests.cs and Tests/TyshaCoreTests/ListeningTrackerTests.swift, case by
//! case.

use tysha_core::listening_tracker::{ListeningChange, ListeningTracker};

const STARTED: Option<ListeningChange> = Some(ListeningChange::Started);
const STOPPED: Option<ListeningChange> = Some(ListeningChange::Stopped);
const YES: Option<bool> = Some(true);
const NO: Option<bool> = Some(false);

fn update<const N: usize>(tracker: &mut ListeningTracker, microphone_use: [Option<bool>; N]) -> Option<ListeningChange> {
    tracker.update(microphone_use)
}

#[test]
fn reports_the_start_and_the_end() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(None, update(&mut tracker, [NO]));
    assert_eq!(STARTED, update(&mut tracker, [YES]));
    assert!(tracker.is_listening());
    assert_eq!(STOPPED, update(&mut tracker, [NO]));
    assert!(!tracker.is_listening());
}

#[test]
fn reports_the_start_when_claude_was_already_listening_at_launch() {
    assert_eq!(STARTED, update(&mut ListeningTracker::default(), [YES]));
}

#[test]
fn one_listening_process_of_several_is_enough() {
    assert_eq!(STARTED, update(&mut ListeningTracker::default(), [NO, YES, NO]));
}

#[test]
fn moving_the_microphone_between_processes_changes_nothing() {
    let mut tracker = ListeningTracker::default();
    update(&mut tracker, [YES, NO]);
    assert_eq!(None, update(&mut tracker, [YES, YES]));
    assert_eq!(None, update(&mut tracker, [NO, YES]));
    assert_eq!(STOPPED, update(&mut tracker, [NO, NO]));
}

#[test]
fn a_process_that_quits_while_listening_ends_the_dictation() {
    let mut tracker = ListeningTracker::default();
    update(&mut tracker, [NO, YES]);
    assert_eq!(STOPPED, update(&mut tracker, [NO]));
}

#[test]
fn sees_a_dictation_after_claude_restarts() {
    let mut tracker = ListeningTracker::default();
    update(&mut tracker, [YES]);
    assert_eq!(STOPPED, update(&mut tracker, []));
    assert_eq!(None, update(&mut tracker, []));
    assert_eq!(None, update(&mut tracker, [NO]));
    assert_eq!(STARTED, update(&mut tracker, [YES]));
}

#[test]
fn repeated_readings_are_reported_once() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(STARTED, update(&mut tracker, [YES]));
    assert_eq!(None, update(&mut tracker, [YES]));
    assert_eq!(STOPPED, update(&mut tracker, [NO]));
    assert_eq!(None, update(&mut tracker, [NO]));
}

#[test]
fn a_blink_is_reported_as_it_is() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(STARTED, update(&mut tracker, [YES]));
    assert_eq!(STOPPED, update(&mut tracker, [NO]));
    assert_eq!(STARTED, update(&mut tracker, [YES]));
}

#[test]
fn an_unknown_state_keeps_the_last_answer() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(None, update(&mut tracker, [None]));
    assert_eq!(STARTED, update(&mut tracker, [None, YES]));
    assert_eq!(None, update(&mut tracker, [None, NO]));
    assert!(tracker.is_listening());
    assert_eq!(STOPPED, update(&mut tracker, [NO, NO]));
}
