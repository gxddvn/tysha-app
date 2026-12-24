//! Something that Tysha had to do and could not, and that will hardly pass by itself. The owner sees it as an error. The same
//! as Trouble.cs.

use crate::discord_reading::UnknownReason;

/// A closed Discord, a locked screen or an owner outside a voice channel are not trouble. Neither is a Discord that runs as
/// administrator: the owner sees that separately (see Status).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Trouble {
    ButtonsNotVisible,
    /// They are there, but do not look or behave the way Tysha knows.
    ButtonsStrange,
    DiscordNotAnswering,
    /// Tysha has pressed the button, and Discord has not shown any change.
    PressIgnored,
    /// Without the mark nobody would put the headphones back after a crash, so Tysha does not turn them off.
    MarkNotSaved,
    /// Windows does not tell who is using the microphone, so Tysha cannot notice a dictation.
    MicrophoneNotVisible,
}

impl Trouble {
    pub const ALL: [Self; 6] = [
        Self::ButtonsNotVisible,
        Self::ButtonsStrange,
        Self::DiscordNotAnswering,
        Self::PressIgnored,
        Self::MarkNotSaved,
        Self::MicrophoneNotVisible,
    ];

    /// None when this is nothing to worry about.
    pub fn from_reason(reason: UnknownReason) -> Option<Self> {
        match reason {
            UnknownReason::ButtonsNotVisible => Some(Self::ButtonsNotVisible),
            UnknownReason::ButtonsNotRecognized | UnknownReason::SignsDisagree => Some(Self::ButtonsStrange),
            UnknownReason::DiscordNotAnswering => Some(Self::DiscordNotAnswering),
            // DiscordElevated stands where the Mac has notAllowed.
            _ => None,
        }
    }

    /// Whether a look at Discord can tell that it is over.
    pub fn is_seen_in_discord(self) -> bool {
        !matches!(self, Self::MarkNotSaved | Self::MicrophoneNotVisible)
    }
}
