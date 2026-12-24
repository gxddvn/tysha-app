//! Whether to press for a command, and how the command ended. The same as HeadphonesCommand.cs.

use crate::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};
use std::fmt;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HeadphonesCommand {
    TurnOff,
    TurnOn,
}

/// Why nothing was pressed.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum LeaveAloneReason {
    AlreadySo,
    /// Only for TurnOff: nobody is heard, so there is nothing to turn off.
    NotInVoice,
    Unknown(UnknownReason),
    /// Only for TurnOff: after a crash nobody would know that Tysha did it.
    MarkNotSaved,
}

impl fmt::Display for LeaveAloneReason {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::AlreadySo => to.write_str("already so"),
            Self::NotInVoice => to.write_str("not in voice"),
            Self::MarkNotSaved => to.write_str("cannot save the mark on the disk"),
            Self::Unknown(reason) => write!(to, "state unknown: {}", reason.describe()),
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HeadphonesDecision {
    Press,
    LeaveAlone(LeaveAloneReason),
}

impl fmt::Display for HeadphonesDecision {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::Press => to.write_str("press"),
            Self::LeaveAlone(reason) => write!(to, "leave alone, {reason}"),
        }
    }
}

/// How a command ended.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HeadphonesResult {
    /// Tysha pressed the button and Discord has switched, this many milliseconds after the press.
    Switched(i32),
    /// Nothing was pressed.
    LeftAlone(LeaveAloneReason),
    /// The button was pressed, but Discord has not shown the change. The headphones may be in either state: this is what a
    /// fresh look saw.
    NotConfirmed(HeadphonesState),
}

impl fmt::Display for HeadphonesResult {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::Switched(milliseconds) => write!(to, "done, Discord switched in {milliseconds} ms"),
            Self::LeftAlone(reason) => write!(to, "nothing pressed, {reason}"),
            Self::NotConfirmed(state) => write!(to, "pressed, but Discord did not confirm, now {state}"),
        }
    }
}

impl HeadphonesCommand {
    pub fn wanted_state(self) -> HeadphonesState {
        match self {
            Self::TurnOff => HeadphonesState::Off,
            Self::TurnOn => HeadphonesState::On,
        }
    }

    /// The button is a toggle: a press in the wrong state does the opposite of what is wanted.
    pub fn decision(self, reading: &DiscordReading) -> HeadphonesDecision {
        if let HeadphonesState::Unknown(reason) = reading.headphones {
            return HeadphonesDecision::LeaveAlone(LeaveAloneReason::Unknown(reason));
        }
        if reading.headphones == self.wanted_state() {
            return HeadphonesDecision::LeaveAlone(LeaveAloneReason::AlreadySo);
        }
        // Turning on works outside a channel too: the owner may have left it during the dictation.
        if self == Self::TurnOff && reading.is_in_voice != Some(true) {
            return HeadphonesDecision::LeaveAlone(LeaveAloneReason::NotInVoice);
        }
        HeadphonesDecision::Press
    }

    /// Whether Discord has switched, judging by the headphones button right after a press. The red look comes from Discord
    /// itself, the rest may be ahead of it.
    pub fn is_confirmed(self, headphones: ButtonSigns) -> bool {
        let off = self == Self::TurnOff;
        headphones == ButtonSigns { is_pressed: Some(off), is_red: off }
    }
}
