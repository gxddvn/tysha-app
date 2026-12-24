//! Twins of windows/TyshaCore.Tests/ReadFailuresTests.cs: how long a microphone that cannot be read keeps a dictation from
//! ending.

use tysha_core::listening_tracker::{ListeningChange, ListeningTracker};
use tysha_core::microphone_use::{CaptureSession, SessionState, per_claude_process};
use tysha_core::read_failures::{Failures, ReadFailures};

fn look(failures: &mut ReadFailures, now: f64, failed_devices: &[&str]) -> Failures {
    let failed: Vec<_> = failed_devices.iter().map(|device| (device.to_string(), format!("{device} failed"))).collect();
    failures.update(&failed, now)
}

fn failures() -> ReadFailures {
    ReadFailures::new(10.0)
}

#[test]
fn a_fresh_failure_counts_as_unknown() {
    let mut failures = failures();
    assert_eq!(vec!["headset failed"], look(&mut failures, 0.0, &["headset"]).counting);
    let last = look(&mut failures, 9.9, &["headset"]);
    assert_eq!(vec!["headset failed"], last.counting);
    assert!(last.newly_ignored.is_empty());
}

#[test]
fn a_failure_stops_counting_after_some_time_and_is_told_once() {
    let mut failures = failures();
    look(&mut failures, 0.0, &["headset"]);
    let after = look(&mut failures, 10.0, &["headset"]);
    assert!(after.counting.is_empty());
    assert_eq!(vec!["headset failed"], after.newly_ignored);
    let later = look(&mut failures, 11.0, &["headset"]);
    assert!(later.counting.is_empty());
    assert!(later.newly_ignored.is_empty());
}

#[test]
fn a_failure_that_ends_starts_over() {
    let mut failures = failures();
    look(&mut failures, 0.0, &["headset"]);
    look(&mut failures, 10.0, &["headset"]);
    assert!(look(&mut failures, 11.0, &[]).counting.is_empty());
    assert_eq!(vec!["headset failed"], look(&mut failures, 12.0, &["headset"]).counting);
    let after = look(&mut failures, 22.0, &["headset"]);
    assert!(after.counting.is_empty());
    assert_eq!(vec!["headset failed"], after.newly_ignored);
}

#[test]
fn each_part_has_its_own_time() {
    let mut failures = failures();
    look(&mut failures, 0.0, &["headset"]);
    let both = look(&mut failures, 10.0, &["headset", "webcam"]);
    assert_eq!(vec!["webcam failed"], both.counting);
    assert_eq!(vec!["headset failed"], both.newly_ignored);
}

#[test]
fn a_broken_microphone_does_not_keep_the_headphones_off_for_good() {
    let mut failures = failures();
    let mut tracker = ListeningTracker::default();
    let claude = |state| CaptureSession { process_id: 10, is_claude: true, state: Some(state), is_shared: false };
    let (active, quiet) = (claude(SessionState::Active), claude(SessionState::Inactive));
    let mut unreadable = |now| look(&mut failures, now, &["webcam"]).counting.len();

    assert_eq!(Some(ListeningChange::Started), tracker.update(per_claude_process([active], unreadable(0.0))));
    // The dictation on the headset is over, but the webcam has not answered for a while yet.
    assert_eq!(None, tracker.update(per_claude_process([quiet], unreadable(5.0))));
    assert_eq!(Some(ListeningChange::Stopped), tracker.update(per_claude_process([quiet], unreadable(10.0))));
}
