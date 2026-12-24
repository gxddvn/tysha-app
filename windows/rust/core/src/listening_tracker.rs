//! Turns what Windows says about Claude's separate processes into one answer: is Claude listening. The same as
//! ListeningTracker.cs and ListeningTracker.swift.

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ListeningChange {
    Started,
    Stopped,
}

/// Changes are reported as they come. A microphone that blinks at the start of a dictation gives Started, Stopped, Started:
/// waiting it out is not this type's job.
#[derive(Debug, Default)]
pub struct ListeningTracker {
    is_listening: bool,
}

impl ListeningTracker {
    pub fn is_listening(&self) -> bool {
        self.is_listening
    }

    /// `microphone_use` has one value for each Claude process that exists now: whether it uses the microphone, None when
    /// Windows could not tell. A process that has quit is simply not here. Returns None when nothing changed.
    pub fn update(&mut self, microphone_use: impl IntoIterator<Item = Option<bool>>) -> Option<ListeningChange> {
        let mut any_true = false;
        let mut any_unknown = false;
        for one in microphone_use {
            match one {
                Some(true) => any_true = true,
                None => any_unknown = true,
                Some(false) => {}
            }
        }
        // An unknown one is not a reason to end a dictation: the next look will tell.
        if !any_true && any_unknown {
            return None;
        }
        if any_true == self.is_listening {
            return None;
        }
        self.is_listening = any_true;
        Some(if any_true { ListeningChange::Started } else { ListeningChange::Stopped })
    }
}
