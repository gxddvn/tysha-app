//! Twins of windows/TyshaCore.Tests/MicrophoneListenerTests.cs: the listener with a source that plays Windows.

use std::cell::RefCell;
use std::collections::VecDeque;
use std::rc::Rc;
use tysha_core::microphone_listener::{
    IMicrophoneSource, LookSource, MicrophoneListener, MicrophoneReading, MicrophoneUnreadable,
};
use tysha_core::microphone_use::{CaptureSession, SessionState, per_claude_process};

type Reading = Result<MicrophoneReading, MicrophoneUnreadable>;

#[derive(Default)]
struct PlayedSource {
    readings: VecDeque<Reading>,
}

impl IMicrophoneSource for PlayedSource {
    fn read(&mut self) -> Reading {
        self.readings.pop_front().expect("no reading to play")
    }
}

struct Played {
    heard: Rc<RefCell<Vec<String>>>,
    listener: MicrophoneListener<'static, PlayedSource>,
}

impl Played {
    fn new() -> Self {
        let heard = Rc::new(RefCell::new(Vec::new()));
        let (changes, visible, problems) = (heard.clone(), heard.clone(), heard.clone());
        let listener = MicrophoneListener::new(
            PlayedSource::default(),
            move |change, why| changes.borrow_mut().push(format!("{change:?} ({why:?})")),
            move |is_visible| visible.borrow_mut().push(if is_visible { "visible" } else { "not visible" }.to_string()),
            move |problem| problems.borrow_mut().push(format!("problem: {problem}")),
        );
        Self { heard, listener }
    }

    fn look(&mut self, why: LookSource, reading: Reading) {
        self.listener.source_mut().readings.push_back(reading);
        self.listener.look(why);
    }

    fn heard(&self) -> Vec<String> {
        self.heard.borrow().clone()
    }
}

fn values(claude_processes: &[Option<bool>]) -> Reading {
    Ok(MicrophoneReading { claude_processes: claude_processes.to_vec(), problem: None })
}

fn partly(claude_processes: &[Option<bool>], problem: &str) -> Reading {
    Ok(MicrophoneReading { claude_processes: claude_processes.to_vec(), problem: Some(problem.to_string()) })
}

fn failure(message: &str) -> Reading {
    Err(MicrophoneUnreadable(message.to_string()))
}

#[test]
fn tells_what_made_it_look() {
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[Some(true)]));
    played.look(LookSource::Event, values(&[Some(false)]));
    played.look(LookSource::Poll, values(&[Some(true)]));
    assert_eq!(vec!["Started (Launch)", "Stopped (Event)", "Started (Poll)"], played.heard());
}

#[test]
fn says_nothing_while_nothing_changes() {
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[]));
    played.look(LookSource::Poll, values(&[Some(false)]));
    played.look(LookSource::Event, values(&[Some(false), Some(false)]));
    assert!(played.heard().is_empty());
    assert!(!played.listener.is_listening());
}

#[test]
fn a_failure_keeps_the_dictation_and_is_written_once() {
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[Some(true)]));
    for _ in 0..3 {
        played.look(LookSource::Poll, failure("cannot list capture devices, HRESULT 0x80070005"));
    }
    assert!(played.listener.is_listening());
    assert_eq!(
        vec!["Started (Launch)", "problem: cannot list capture devices, HRESULT 0x80070005", "not visible", "not visible"],
        played.heard()
    );
}

#[test]
fn one_failure_is_only_a_moment() {
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[Some(false)]));
    played.look(LookSource::Poll, failure("cannot list capture devices, HRESULT 0x8007001F"));
    played.look(LookSource::Poll, values(&[Some(false)]));
    assert_eq!(vec!["problem: cannot list capture devices, HRESULT 0x8007001F", "visible"], played.heard());
}

#[test]
fn a_new_reason_is_written_too() {
    let mut played = Played::new();
    played.look(LookSource::Launch, failure("first"));
    played.look(LookSource::Poll, failure("second"));
    played.look(LookSource::Poll, failure("second"));
    assert_eq!(vec!["problem: first", "not visible", "problem: second", "not visible"], played.heard());
}

#[test]
fn the_end_of_a_dictation_during_a_failure_comes_with_the_first_good_look() {
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[Some(true)]));
    played.look(LookSource::Poll, failure("gone for a moment"));
    played.look(LookSource::Event, values(&[Some(false)]));
    assert_eq!(vec!["Started (Launch)", "problem: gone for a moment", "visible", "Stopped (Event)"], played.heard());
}

#[test]
fn a_partly_failed_look_still_sees_a_dictation_but_cannot_end_it() {
    const PROBLEM: &str = "cannot list the sessions of Headset, HRESULT 0x88890004";
    let mut played = Played::new();
    played.look(LookSource::Launch, values(&[Some(false)]));
    played.look(LookSource::Event, partly(&[Some(true), None], PROBLEM));
    played.look(LookSource::Event, partly(&[Some(false), None], PROBLEM));
    assert!(played.listener.is_listening());
    played.look(LookSource::Poll, values(&[Some(false)]));
    let problem = format!("problem: {PROBLEM}");
    assert_eq!(vec![problem.as_str(), "Started (Event)", "not visible", "visible", "Stopped (Poll)"], played.heard());
}

#[test]
fn sees_a_dictation_after_claude_restarts_with_new_processes() {
    let claude = |process_id, state| CaptureSession { process_id, is_claude: true, state: Some(state), is_shared: false };
    let sessions = |sessions: &[CaptureSession]| values(&per_claude_process(sessions.iter().copied(), 0));
    let mut played = Played::new();

    played.look(LookSource::Launch, sessions(&[claude(100, SessionState::Active)]));
    // Claude quits in the middle: its process and its session are gone.
    played.look(LookSource::Event, sessions(&[]));
    // The new Claude has new processes; the Audio Service starts with the next dictation.
    played.look(LookSource::Event, sessions(&[claude(200, SessionState::Inactive)]));
    played.look(LookSource::Event, sessions(&[claude(200, SessionState::Inactive), claude(201, SessionState::Active)]));
    played.look(LookSource::Event, sessions(&[claude(200, SessionState::Inactive), claude(201, SessionState::Inactive)]));
    assert_eq!(vec!["Started (Launch)", "Stopped (Event)", "Started (Event)", "Stopped (Event)"], played.heard());
}
