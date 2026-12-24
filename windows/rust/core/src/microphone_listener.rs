//! Tells when Claude starts and stops using the microphone. The same as MicrophoneListener.cs: the thread that looks lives in
//! the program, so that the way to see the microphone can be replaced and this part can be tested anywhere.

use crate::listening_tracker::{ListeningChange, ListeningTracker};

/// What made the listener look.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum LookSource {
    Launch,
    Event,
    Poll,
}

/// A way to see who uses the microphone. Today it is the audio sessions of Windows (audio_sessions.rs); another way, such as
/// the ConsentStore in the registry, would be one more type with this trait, and nothing else would change.
pub trait IMicrophoneSource {
    /// One look. An error means that Windows told nothing at all.
    fn read(&mut self) -> Result<MicrophoneReading, MicrophoneUnreadable>;
}

/// What one look saw.
#[derive(Clone, Debug, Default)]
pub struct MicrophoneReading {
    /// One value for each Claude process that exists now: whether it uses a microphone, None when Windows could not tell. A
    /// process that has quit is simply not here.
    pub claude_processes: Vec<Option<bool>>,
    /// Part of the look failed, for example one microphone did not tell its sessions; the values have a None for it. None
    /// when everything was read.
    pub problem: Option<String>,
}

/// Windows told nothing about the microphone. The message goes to the log, in English.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct MicrophoneUnreadable(pub String);

/// Call `look` from one thread only.
pub struct MicrophoneListener<'a, S: IMicrophoneSource> {
    source: S,
    on_change: Box<dyn FnMut(ListeningChange, LookSource) + 'a>,
    on_visible: Box<dyn FnMut(bool) + 'a>,
    on_problem: Box<dyn FnMut(&str) + 'a>,
    tracker: ListeningTracker,
    last_failure: Option<String>,
}

impl<'a, S: IMicrophoneSource> MicrophoneListener<'a, S> {
    /// `on_visible` hears whether Windows tells who is using the microphone. It may hear the same again.
    pub fn new(
        source: S,
        on_change: impl FnMut(ListeningChange, LookSource) + 'a,
        on_visible: impl FnMut(bool) + 'a,
        on_problem: impl FnMut(&str) + 'a,
    ) -> Self {
        Self {
            source,
            on_change: Box::new(on_change),
            on_visible: Box::new(on_visible),
            on_problem: Box::new(on_problem),
            tracker: ListeningTracker::default(),
            last_failure: None,
        }
    }

    pub fn is_listening(&self) -> bool {
        self.tracker.is_listening()
    }

    /// What the last look saw is kept by the source: the diagnosis asks it between looks.
    pub fn source_mut(&mut self) -> &mut S {
        &mut self.source
    }

    pub fn look(&mut self, why: LookSource) {
        let reading = match self.source.read() {
            Ok(reading) => reading,
            Err(MicrophoneUnreadable(failure)) => return self.failed(failure),
        };

        // A look that failed in part is still worth its values: a dictation on another microphone is seen, and the Nones keep
        // one from ending. But it is a failure for the status, or a microphone that never answers would keep the headphones
        // off without a word.
        match reading.problem {
            Some(problem) => self.failed(problem),
            None => self.succeeded(),
        }

        if let Some(change) = self.tracker.update(reading.claude_processes) {
            (self.on_change)(change, why);
        }
    }

    fn failed(&mut self, problem: String) {
        // One failure may be only a moment, for example when Windows wakes up.
        if self.last_failure.is_some() {
            (self.on_visible)(false);
        }
        if self.last_failure.as_ref() != Some(&problem) {
            (self.on_problem)(&problem);
        }
        self.last_failure = Some(problem);
    }

    fn succeeded(&mut self) {
        if self.last_failure.take().is_some() {
            (self.on_visible)(true);
        }
    }
}
