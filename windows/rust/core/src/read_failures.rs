//! Which failed parts of a look still count as unknown. The same as ReadFailures.cs.

use std::collections::{HashMap, HashSet};

/// What one look makes of the parts that failed.
#[derive(Debug, Default)]
pub struct Failures {
    /// What still counts as unknown.
    pub counting: Vec<String>,
    /// What has just stopped counting, to be told once.
    pub newly_ignored: Vec<String>,
}

/// A microphone whose sessions cannot be read may hide the end of a dictation, so at first it counts as unknown and keeps
/// the dictation going. But one that never answers would keep the headphones off for good, so after
/// `Settings::unreadable_microphone_seconds` it no longer counts: it is only written to the log. A part that reads well once
/// starts over.
#[derive(Debug)]
pub struct ReadFailures {
    grace_seconds: f64,
    since: HashMap<String, f64>,
    given_up: HashSet<String>,
}

impl ReadFailures {
    pub fn new(grace_seconds: f64) -> Self {
        Self { grace_seconds, since: HashMap::new(), given_up: HashSet::new() }
    }

    /// `failures` are the parts that failed in this look: a key that stays the same from look to look, such as the ID of the
    /// device, and what went wrong. `now_seconds` is any clock that only goes forward.
    pub fn update(&mut self, failures: &[(String, String)], now_seconds: f64) -> Failures {
        let mut result = Failures::default();
        let mut failed_now = HashSet::new();
        for (key, text) in failures {
            if !failed_now.insert(key.as_str()) {
                continue;
            }
            let start = *self.since.entry(key.clone()).or_insert(now_seconds);
            if now_seconds - start < self.grace_seconds {
                result.counting.push(text.clone());
            } else if self.given_up.insert(key.clone()) {
                result.newly_ignored.push(text.clone());
            }
        }
        self.since.retain(|key, _| failed_now.contains(key.as_str()));
        self.given_up.retain(|key| failed_now.contains(key.as_str()));
        result
    }
}
