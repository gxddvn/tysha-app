//! Everything Tysha knows about Discord at one moment, and why it sometimes knows nothing. The same as DiscordReading.cs.

use std::fmt;

/// Why Tysha cannot tell the state. In all these cases it presses nothing. Windows asks for no permission, as the Mac does;
/// instead it keeps Tysha away from a Discord that runs as administrator.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum UnknownReason {
    DiscordNotRunning,
    /// Discord runs as administrator and Tysha does not, so Windows does not let Tysha reach it.
    DiscordElevated,
    ScreenLocked,
    DiscordNotAnswering,
    /// Discord has not shown its window since it started, is still starting, or looks different after an update.
    ButtonsNotVisible,
    /// The panel is there, but not with the two buttons Tysha expects.
    ButtonsNotRecognized,
    SignsDisagree,
}

impl UnknownReason {
    /// Every reason, for the tests.
    pub const ALL: [Self; 7] = [
        Self::DiscordNotRunning,
        Self::DiscordElevated,
        Self::ScreenLocked,
        Self::DiscordNotAnswering,
        Self::ButtonsNotVisible,
        Self::ButtonsNotRecognized,
        Self::SignsDisagree,
    ];

    /// The words of the log, as on the Mac.
    pub fn describe(self) -> &'static str {
        match self {
            Self::DiscordNotRunning => "Discord is not running",
            Self::DiscordElevated => "Discord runs as administrator, Windows does not let Tysha reach it",
            Self::ScreenLocked => "the screen is locked",
            Self::DiscordNotAnswering => "Discord does not answer",
            Self::ButtonsNotVisible => "the buttons are not visible",
            Self::ButtonsNotRecognized => "the buttons are not the expected ones",
            Self::SignsDisagree => "the signs of the button disagree",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HeadphonesState {
    On,
    /// Nobody is heard, and Discord keeps the microphone off as well.
    Off,
    Unknown(UnknownReason),
}

impl HeadphonesState {
    /// Why the state is unknown; None when it is known.
    pub fn reason(self) -> Option<UnknownReason> {
        match self {
            Self::Unknown(reason) => Some(reason),
            Self::On | Self::Off => None,
        }
    }
}

impl fmt::Display for HeadphonesState {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::On => to.write_str("headphones on"),
            Self::Off => to.write_str("headphones off"),
            Self::Unknown(reason) => write!(to, "headphones unknown: {}", reason.describe()),
        }
    }
}

/// What one button of the panel shows. Pressed means that it has turned its microphone or headphones off.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct ButtonSigns {
    /// None when it could not be read.
    pub is_pressed: Option<bool>,
    pub is_red: bool,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct DiscordReading {
    pub headphones: HeadphonesState,
    /// None when unknown, the same for `is_in_voice`.
    pub is_microphone_off: Option<bool>,
    pub is_in_voice: Option<bool>,
}

impl DiscordReading {
    pub fn unknown(reason: UnknownReason) -> Self {
        Self { headphones: HeadphonesState::Unknown(reason), is_microphone_off: None, is_in_voice: None }
    }

    /// `buttons` are the switches of the panel in their order.
    pub fn from_buttons(buttons: &[ButtonSigns], is_in_voice: bool) -> Self {
        let not_recognized = Self {
            headphones: HeadphonesState::Unknown(UnknownReason::ButtonsNotRecognized),
            is_microphone_off: None,
            is_in_voice: Some(is_in_voice),
        };
        let [microphone, headphones] = buttons else { return not_recognized };
        let (Some(microphone_is_off), Some(is_pressed)) = (microphone.is_pressed, headphones.is_pressed) else {
            return not_recognized;
        };
        // Right after a press the button changes by itself, before Discord does anything. So "off" needs a second sign that
        // comes from Discord: the red look, or the microphone, which goes off with the headphones.
        // The microphone is enough: if an update renames the red look, Tysha can still undo what it did.
        let state = match (is_pressed, headphones.is_red) {
            (false, false) => HeadphonesState::On,
            (true, true) => HeadphonesState::Off,
            (true, false) if microphone_is_off => HeadphonesState::Off,
            _ => HeadphonesState::Unknown(UnknownReason::SignsDisagree),
        };
        Self { headphones: state, is_microphone_off: Some(microphone_is_off), is_in_voice: Some(is_in_voice) }
    }
}

impl fmt::Display for DiscordReading {
    fn fmt(&self, to: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(to, "{}", self.headphones)?;
        if let Some(off) = self.is_microphone_off {
            write!(to, ", microphone {}", if off { "off" } else { "on" })?;
        }
        if let Some(in_voice) = self.is_in_voice {
            write!(to, ", {}", if in_voice { "in voice" } else { "not in voice" })?;
        }
        Ok(())
    }
}
