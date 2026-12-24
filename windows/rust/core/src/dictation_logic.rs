//! Decides when to turn the headphones in Discord off and when to put them back. The same as DictationLogic.swift and
//! DictationLogic.cs, line by line: a change of behaviour in one needs the same change in the others.

use crate::discord_reading::{HeadphonesState, UnknownReason};
use crate::headphones_command::{HeadphonesResult, LeaveAloneReason};
use crate::listening_tracker::ListeningChange;
use crate::settings::Settings;
use crate::trouble::Trouble;

/// The next step of the logic.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum DictationStep {
    /// Nothing to do until Claude starts listening.
    Rest,
    Wait {
        until: f64,
    },
    TurnOff,
    /// Has the owner turned the headphones on?
    Look,
    /// Is the trouble over? Only a look, between dictations and only while there is trouble.
    Check,
    TurnOn,
    Quit,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum DictationPhase {
    Idle,
    /// Claude is listening, but the headphones are not off yet.
    TurningOff,
    /// Tysha has turned them off.
    KeepingOff,
    /// What the owner has chosen stays until the dictation ends.
    HandsOff,
    /// The dictation is over, but the headphones are not back yet.
    TurningOn,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Quitting {
    No,
    AfterOneTry,
    Now,
}

/// It never waits and knows nothing about Windows. The program tells it what has happened, asks for the next step, carries it
/// out and tells how it ended, strictly one step at a time. The microphone may change in the middle of a step. All times are
/// seconds of one clock that only goes forward.
pub struct DictationLogic {
    pause_seconds: f64,
    look_interval_seconds: f64,
    check_interval_seconds: f64,
    press_again_seconds: f64,
    phase: DictationPhase,
    is_turned_off_by_tysha: bool,
    is_paused: bool,
    trouble: Option<Trouble>,
    is_first_try: bool,
    quitting: Quitting,
    is_listening: bool,
    /// When Claude stopped listening, while it may still be only a pause.
    silent_since: Option<f64>,
    next_try: f64,
    /// After a press that was not confirmed Discord may go on showing the old state and switch a moment later. Until this
    /// time its state means nothing, even if a new dictation starts.
    next_press: f64,
}

impl DictationLogic {
    /// `mark_age_seconds` is how long ago the previous run saw the headphones that it had turned off, None when it has left
    /// no mark. Negative when the clock of the computer was moved back. `is_paused` is whether the owner has paused an
    /// earlier run and has not resumed it.
    pub fn new(settings: &Settings, mark_age_seconds: Option<f64>, is_paused: bool, now: f64) -> Self {
        // Nobody watched since then. After a long time they may be off because the owner wants it.
        let is_turned_off_by_tysha = mark_age_seconds.is_some_and(|age| age.abs() <= settings.oldest_mark_seconds);
        Self {
            pause_seconds: settings.pause_seconds,
            look_interval_seconds: settings.look_interval_seconds,
            check_interval_seconds: settings.check_interval_seconds,
            press_again_seconds: settings.press_again_seconds,
            phase: if is_turned_off_by_tysha { DictationPhase::TurningOn } else { DictationPhase::Idle },
            is_turned_off_by_tysha,
            is_paused,
            trouble: None,
            is_first_try: false,
            quitting: Quitting::No,
            is_listening: false,
            silent_since: None,
            next_try: now,
            next_press: now,
        }
    }

    pub fn phase(&self) -> DictationPhase {
        self.phase
    }

    /// Whether the headphones are off, or may be off, because of Tysha. The mark on the disk says the same.
    pub fn is_turned_off_by_tysha(&self) -> bool {
        self.is_turned_off_by_tysha
    }

    /// The owner has paused Tysha: it turns nothing off until they resume it, but still puts back what it has turned off.
    pub fn is_paused(&self) -> bool {
        self.is_paused
    }

    /// Why the last try has failed, None when it went well or nothing was wrong.
    pub fn trouble(&self) -> Option<Trouble> {
        self.trouble
    }

    /// In TurningOff: the first try has no answer yet, so nobody knows whether the headphones will go off.
    pub fn is_first_try(&self) -> bool {
        self.is_first_try
    }

    // What to do

    pub fn next_step(&mut self, now: f64) -> DictationStep {
        if self.quitting != Quitting::No {
            let has_a_try = self.is_turned_off_by_tysha && self.quitting == Quitting::AfterOneTry;
            return if has_a_try { DictationStep::TurnOn } else { DictationStep::Quit };
        }
        self.end_dictation_if_silent(now);
        let end = self.silent_since.map(|since| since + self.pause_seconds);
        let press = self.next_try.max(self.next_press);
        match self.phase {
            DictationPhase::Idle => {
                if self.is_paused || !self.trouble.is_some_and(Trouble::is_seen_in_discord) {
                    DictationStep::Rest
                } else {
                    at(now, self.next_try, DictationStep::Check)
                }
            }
            DictationPhase::HandsOff => end.map_or(DictationStep::Rest, |end| DictationStep::Wait { until: end }),
            DictationPhase::TurningOff => match end {
                // Not in a pause: perhaps the dictation is already over.
                Some(end) => DictationStep::Wait { until: end },
                None => at(now, press, DictationStep::TurnOff),
            },
            DictationPhase::KeepingOff => {
                if now >= self.next_try {
                    DictationStep::Look
                } else {
                    DictationStep::Wait { until: end.map_or(self.next_try, |end| self.next_try.min(end)) }
                }
            }
            DictationPhase::TurningOn => at(now, press, DictationStep::TurnOn),
        }
    }

    // What has happened

    pub fn claude(&mut self, change: ListeningChange, now: f64) {
        self.end_dictation_if_silent(now);
        match change {
            ListeningChange::Started => {
                self.is_listening = true;
                self.silent_since = None;
                if !self.is_paused && matches!(self.phase, DictationPhase::Idle | DictationPhase::TurningOn) {
                    self.start_turning_off(now);
                }
            }
            ListeningChange::Stopped => {
                self.is_listening = false;
                self.silent_since = Some(now);
            }
        }
    }

    /// Puts the headphones back even in the middle of a dictation: after it nobody would.
    pub fn pause(&mut self, now: f64) {
        if self.is_paused {
            return;
        }
        self.is_paused = true;
        self.leave_the_dictation(now);
    }

    /// A dictation that is going on counts as one that starts now.
    pub fn resume(&mut self, now: f64) {
        if !self.is_paused {
            return;
        }
        self.is_paused = false;
        if self.is_listening {
            self.start_turning_off(now);
        }
    }

    /// Tysha is being stopped. It puts the headphones back even in the middle of a dictation, because there will be nobody
    /// to do it later. If one try is not enough, the next run goes on.
    pub fn quit(&mut self) {
        self.quitting = Quitting::AfterOneTry;
    }

    pub fn turned_off(&mut self, result: HeadphonesResult, now: f64) {
        self.next_try = now + self.look_interval_seconds;
        self.is_first_try = false;
        self.learn_from_result(result);
        match result {
            HeadphonesResult::Switched(_) => {
                self.is_turned_off_by_tysha = true;
                self.phase = DictationPhase::KeepingOff;
            }
            HeadphonesResult::LeftAlone(LeaveAloneReason::AlreadySo) => {
                // Off since the last dictation or the last run, or else it was the owner.
                self.phase = if self.is_turned_off_by_tysha { DictationPhase::KeepingOff } else { DictationPhase::HandsOff };
            }
            HeadphonesResult::LeftAlone(LeaveAloneReason::NotInVoice) => {
                // They are on, so there is nothing to put back any more. The owner may still enter a channel.
                self.is_turned_off_by_tysha = false;
            }
            HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(_) | LeaveAloneReason::MarkNotSaved) => {}
            HeadphonesResult::NotConfirmed(_) => {
                self.is_turned_off_by_tysha = true;
                self.next_press = now + self.press_again_seconds;
            }
        }
        // The owner has paused Tysha while the button was being pressed.
        if self.is_paused {
            self.leave_the_dictation(now);
        }
    }

    pub fn looked(&mut self, headphones: HeadphonesState, now: f64) {
        // A new dictation may have started meanwhile, and that one decides for itself.
        if self.phase != DictationPhase::KeepingOff {
            return;
        }
        self.next_try = now + self.look_interval_seconds;
        if headphones != HeadphonesState::On {
            return;
        }
        self.is_turned_off_by_tysha = false;
        self.phase = DictationPhase::HandsOff;
    }

    pub fn turned_on(&mut self, result: HeadphonesResult, now: f64) {
        if self.quitting != Quitting::No {
            self.quitting = Quitting::Now;
        }
        self.learn_from_result(result);
        match result {
            HeadphonesResult::Switched(_) | HeadphonesResult::LeftAlone(LeaveAloneReason::AlreadySo) => {
                self.is_turned_off_by_tysha = false;
                // Otherwise a new dictation has started meanwhile, and they have to go off again.
                if self.phase == DictationPhase::TurningOn {
                    self.phase = DictationPhase::Idle;
                }
            }
            HeadphonesResult::LeftAlone(_) => self.next_try = now + self.look_interval_seconds,
            HeadphonesResult::NotConfirmed(_) => self.next_press = now + self.press_again_seconds,
        }
    }

    pub fn checked(&mut self, headphones: HeadphonesState, now: f64) {
        // A new dictation may have started meanwhile, and that one finds out for itself.
        if self.phase != DictationPhase::Idle {
            return;
        }
        self.next_try = now + self.check_interval_seconds;
        match headphones {
            HeadphonesState::Unknown(reason) => self.learn_from_reason(reason),
            HeadphonesState::On | HeadphonesState::Off => self.trouble = None,
        }
    }

    fn learn_from_result(&mut self, result: HeadphonesResult) {
        match result {
            HeadphonesResult::Switched(_)
            | HeadphonesResult::LeftAlone(LeaveAloneReason::AlreadySo | LeaveAloneReason::NotInVoice) => self.trouble = None,
            HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(reason)) => self.learn_from_reason(reason),
            HeadphonesResult::LeftAlone(LeaveAloneReason::MarkNotSaved) => self.trouble = Some(Trouble::MarkNotSaved),
            HeadphonesResult::NotConfirmed(_) => self.trouble = Some(Trouble::PressIgnored),
        }
    }

    fn learn_from_reason(&mut self, reason: UnknownReason) {
        // Behind a locked screen nothing can be seen, so what was known before still counts.
        if reason != UnknownReason::ScreenLocked {
            self.trouble = Trouble::from_reason(reason);
        }
    }

    fn start_turning_off(&mut self, now: f64) {
        self.phase = DictationPhase::TurningOff;
        self.next_try = now;
        self.is_first_try = true;
    }

    fn end_dictation_if_silent(&mut self, now: f64) {
        if self.silent_since.is_some_and(|since| now >= since + self.pause_seconds) {
            self.silent_since = None;
            self.leave_the_dictation(now);
        }
    }

    fn leave_the_dictation(&mut self, now: f64) {
        self.phase = if self.is_turned_off_by_tysha { DictationPhase::TurningOn } else { DictationPhase::Idle };
        self.next_try = now;
    }
}

/// The step when its time has come, otherwise a wait until then.
fn at(now: f64, time: f64, step: DictationStep) -> DictationStep {
    if now >= time { step } else { DictationStep::Wait { until: time } }
}
