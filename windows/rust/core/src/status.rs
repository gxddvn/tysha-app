//! What the owner sees next to the clock and in the menu. The same as Status.cs; how it follows from the logic of the
//! dictation comes with that logic.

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
    pub fn mood(&self) -> Mood {
        self.message.mood()
    }
}
