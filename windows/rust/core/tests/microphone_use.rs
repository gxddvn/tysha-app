//! Twins of windows/TyshaCore.Tests/MicrophoneUseTests.cs.

use tysha_core::listening_tracker::{ListeningChange, ListeningTracker};
use tysha_core::microphone_use::{CaptureSession, SessionState, per_claude_process};

use SessionState::{Active, Expired, Inactive};

fn claude(process_id: u32, state: impl Into<Option<SessionState>>) -> CaptureSession {
    CaptureSession { process_id, is_claude: true, state: state.into(), is_shared: false }
}

fn other(process_id: u32, state: impl Into<Option<SessionState>>) -> CaptureSession {
    CaptureSession { process_id, is_claude: false, state: state.into(), is_shared: false }
}

fn shared(session: CaptureSession) -> CaptureSession {
    CaptureSession { is_shared: true, ..session }
}

#[test]
fn one_value_for_each_claude_process_in_the_order_seen() {
    let used = per_claude_process([claude(20, Inactive), claude(10, Active), claude(30, Expired)], 0);
    assert_eq!(vec![Some(false), Some(true), Some(false)], used);
}

#[test]
fn others_do_not_count_whatever_they_do() {
    let used = per_claude_process([other(5, Active), other(6, None), claude(10, Inactive)], 0);
    assert_eq!(vec![Some(false)], used);
}

#[test]
fn no_sessions_of_claude_mean_no_values() {
    assert!(per_claude_process([other(5, Active)], 0).is_empty());
    assert!(per_claude_process([], 0).is_empty());
}

#[test]
fn an_active_session_on_any_microphone_is_enough() {
    assert_eq!(vec![Some(true)], per_claude_process([claude(10, Inactive), claude(10, Active), claude(10, None)], 0));
    assert_eq!(vec![Some(true)], per_claude_process([claude(10, None), claude(10, Active)], 0));
}

#[test]
fn a_session_that_could_not_be_read_makes_its_process_unknown() {
    assert_eq!(vec![None], per_claude_process([claude(10, Inactive), claude(10, None), claude(10, Expired)], 0));
}

#[test]
fn a_shared_session_counts_by_the_process_that_created_it() {
    assert_eq!(vec![Some(true)], per_claude_process([shared(claude(10, Active))], 0));
    assert_eq!(vec![Some(false)], per_claude_process([shared(claude(10, Inactive))], 0));
    assert!(per_claude_process([shared(other(5, Active))], 0).is_empty());
}

#[test]
fn each_unreadable_device_is_unknown() {
    assert_eq!(vec![Some(false), None, None], per_claude_process([claude(10, Inactive)], 2));
    assert_eq!(vec![None], per_claude_process([], 1));
}

#[test]
fn the_tracker_sees_the_end_of_a_dictation_on_another_microphone() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(Some(ListeningChange::Started), tracker.update(per_claude_process([claude(10, Inactive), claude(10, Active)], 0)));
    // The owner plugged in a headset in the middle: the session on the new microphone took over.
    assert_eq!(None, tracker.update(per_claude_process([claude(10, Inactive), claude(10, Inactive), claude(10, Active)], 0)));
    assert_eq!(
        Some(ListeningChange::Stopped),
        tracker.update(per_claude_process([claude(10, Inactive), claude(10, Expired)], 0))
    );
}

#[test]
fn an_unreadable_device_does_not_end_a_dictation_but_does_not_hide_one() {
    let mut tracker = ListeningTracker::default();
    assert_eq!(Some(ListeningChange::Started), tracker.update(per_claude_process([claude(10, Active)], 1)));
    assert_eq!(None, tracker.update(per_claude_process([claude(10, Inactive)], 1)));
    assert_eq!(Some(ListeningChange::Stopped), tracker.update(per_claude_process([claude(10, Inactive)], 0)));
}
