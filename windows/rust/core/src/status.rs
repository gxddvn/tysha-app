//! What the owner sees next to the clock and in the menu. The same as Status.cs.

use crate::dictation_logic::{DictationLogic, DictationPhase};
use crate::trouble::Trouble;

/// The icon and the colour of the menu and the face of the cat.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mood {
    Active,
    /// The headphones are off because of Tysha.
    SoundOff,
    Paused,
    /// Windows keeps Tysha away from Discord, because Discord runs as administrator. It stands where the Mac has no
    /// permission: the owner has to change something outside Tysha before it can press anything.
    NoAccess,
    Error,
}

impl Mood {
    pub const ALL: [Self; 5] = [Self::Active, Self::SoundOff, Self::Paused, Self::NoAccess, Self::Error];
}

/// What exactly the cat says.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Message {
    Waiting,
    LeavesDictationAlone,
    KeepsSoundOff,
    BringsSoundBack,
    Sleeps,
    SleepsWithoutAccess,
    NeedsAccess,
    NeedsAccessToBringSoundBack,
    Failed(Trouble),
    CannotBringSoundBack(Trouble),
}

impl Message {
    pub fn mood(self) -> Mood {
        match self {
            Self::Waiting | Self::LeavesDictationAlone => Mood::Active,
            Self::KeepsSoundOff | Self::BringsSoundBack => Mood::SoundOff,
            Self::Sleeps | Self::SleepsWithoutAccess => Mood::Paused,
            Self::NeedsAccess | Self::NeedsAccessToBringSoundBack => Mood::NoAccess,
            Self::Failed(_) | Self::CannotBringSoundBack(_) => Mood::Error,
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Status {
    pub message: Message,
    pub is_paused: bool,
    /// Without it Tysha cannot press anything. On the Mac: the Accessibility permission.
    pub can_reach_discord: bool,
}

impl Status {
    /// Headphones that are still off come first: the owner must not think that everything is as they left it. Then the pause,
    /// because while it lasts nothing else is needed.
    ///
    /// `can_reach_discord` is whether Windows lets Tysha reach Discord: not while Discord runs as administrator and Tysha does
    /// not. `is_microphone_visible` is whether Windows tells who is using the microphone. `before` is what the cat says now: it
    /// stays while Discord is being asked for the first time in a dictation, since that takes a moment and any other answer
    /// would only flash.
    pub fn of(logic: &DictationLogic, can_reach_discord: bool, is_microphone_visible: bool, before: Option<Message>) -> Self {
        let is_turning_on = logic.phase() == DictationPhase::TurningOn;
        let message = if logic.is_turned_off_by_tysha() {
            match logic.trouble() {
                _ if !can_reach_discord => Message::NeedsAccessToBringSoundBack,
                Some(trouble) if is_turning_on => Message::CannotBringSoundBack(trouble),
                Some(trouble) => Message::Failed(trouble),
                None if is_turning_on => Message::BringsSoundBack,
                None => Message::KeepsSoundOff,
            }
        } else if logic.is_paused() {
            if can_reach_discord { Message::Sleeps } else { Message::SleepsWithoutAccess }
        } else if !can_reach_discord {
            Message::NeedsAccess
        } else if !is_microphone_visible {
            Message::Failed(Trouble::MicrophoneNotVisible)
        } else if let Some(trouble) = logic.trouble() {
            Message::Failed(trouble)
        } else {
            match logic.phase() {
                DictationPhase::Idle => Message::Waiting,
                DictationPhase::TurningOff if logic.is_first_try() => before.unwrap_or(Message::Waiting),
                _ => Message::LeavesDictationAlone,
            }
        };
        Self { message, is_paused: logic.is_paused(), can_reach_discord }
    }

    pub fn mood(&self) -> Mood {
        self.message.mood()
    }
}
