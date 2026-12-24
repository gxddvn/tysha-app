//! Carries out one command with the headphones: reads, decides, presses and waits until Discord shows the change. The same as
//! HeadphonesSwitch.cs: apart from Windows, so that the rules are tested on the Mac and the way to reach Discord can be
//! replaced.

use crate::discord_reading::{ButtonSigns, DiscordReading, UnknownReason};
use crate::headphones_command::{HeadphonesCommand, HeadphonesDecision, HeadphonesResult, LeaveAloneReason};
use crate::settings::DiscordSettings;

/// How often to look at the button after a press, as on the Mac.
pub const CONFIRM_LOOK_SECONDS: f64 = 0.01;

/// The headphones button that one look has found, reached in whatever way Tysha reaches Discord. An error says that Discord
/// did not answer, or that the button is gone.
pub trait HeadphonesButton {
    fn press(&mut self) -> Result<(), String>;

    /// Makes Discord send the changes it has kept back. Changes nothing in a panel that is always in its place, but without
    /// it a window that is not visible shows its state one change late (DM-RES-002).
    fn catch_up(&mut self) -> Result<(), String>;

    /// What the headphones button shows now.
    fn read(&mut self) -> Result<ButtonSigns, String>;
}

/// What one look at Discord saw, with the button when the state is known. Lets go of what it holds of Discord when dropped.
pub struct DiscordLook<B> {
    pub reading: DiscordReading,
    /// None while the state is unknown.
    pub headphones: Option<B>,
    release: Option<Box<dyn FnOnce()>>,
}

impl<B> DiscordLook<B> {
    pub fn new(reading: DiscordReading, headphones: Option<B>) -> Self {
        Self { reading, headphones, release: None }
    }

    /// What else to do when the look ends.
    pub fn on_release(mut self, release: impl FnOnce() + 'static) -> Self {
        self.release = Some(Box::new(release));
        self
    }
}

impl<B> Drop for DiscordLook<B> {
    fn drop(&mut self) {
        if let Some(release) = self.release.take() {
            release();
        }
    }
}

/// A way to reach Discord. Today it is UI Automation (uia_discord.rs), which nobody has tried on a real Discord for Windows
/// yet. Another way would be one more type with this trait, and neither the rules nor the commands would change.
pub trait DiscordWay {
    type Button: HeadphonesButton;

    /// One fresh look. What went wrong is an unknown state with its reason.
    fn look(&mut self) -> DiscordLook<Self::Button>;
}

/// A clock that only goes forward, in seconds, and a way to wait on it.
pub trait Clock {
    fn seconds(&self) -> f64;
    fn sleep(&self, seconds: f64);
}

/// `before_press` is called only when the button is about to be pressed. If it fails, nothing is pressed.
pub fn carry_out<W: DiscordWay, E>(
    command: HeadphonesCommand,
    way: &mut W,
    settings: &DiscordSettings,
    clock: &impl Clock,
    before_press: impl FnOnce() -> Result<(), E>,
) -> HeadphonesResult {
    let pressed;
    {
        let mut look = way.look();
        if let HeadphonesDecision::LeaveAlone(reason) = command.decision(&look.reading) {
            return HeadphonesResult::LeftAlone(reason);
        }
        let Some(button) = look.headphones.as_mut() else {
            return HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(UnknownReason::ButtonsNotRecognized));
        };

        if before_press().is_err() {
            return HeadphonesResult::LeftAlone(LeaveAloneReason::MarkNotSaved);
        }

        pressed = clock.seconds();
        // A press that failed may still have reached Discord, so what follows is the same: only Discord can tell.
        let _ = button.press();
        while clock.seconds() - pressed < settings.confirm_seconds {
            // The next look tells what happened.
            let _ = button.catch_up();
            clock.sleep(CONFIRM_LOOK_SECONDS);
            let Ok(signs) = button.read() else { continue };
            if command.is_confirmed(signs) {
                return switched(clock, pressed);
            }
        }
    }

    // Perhaps the button was replaced or has lost its red look: what does a fresh look say?
    let fresh = way.look();
    let state = fresh.reading.headphones;
    if state == command.wanted_state() { switched(clock, pressed) } else { HeadphonesResult::NotConfirmed(state) }
}

fn switched(clock: &impl Clock, pressed: f64) -> HeadphonesResult {
    HeadphonesResult::Switched(((clock.seconds() - pressed) * 1000.0) as i32)
}
