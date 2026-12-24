//! Twins of windows/TyshaCore.Tests/HeadphonesSwitchTests.cs: one command from the look to Discord's answer, on a made-up
//! Discord with a clock of its own. Only on Windows, see windows/tests-on-one-system.md.

use std::cell::{Cell, RefCell};
use std::rc::Rc;
use tysha_core::discord_reading::{ButtonSigns, DiscordReading, HeadphonesState, UnknownReason};
use tysha_core::headphones_command::{HeadphonesCommand, HeadphonesResult, LeaveAloneReason};
use tysha_core::headphones_switch::{Clock, DiscordLook, DiscordWay, HeadphonesButton, carry_out};
use tysha_core::settings::DiscordSettings;

#[derive(Clone)]
struct FakeClock(Rc<Cell<f64>>);

impl Clock for FakeClock {
    fn seconds(&self) -> f64 {
        self.0.get()
    }

    fn sleep(&self, seconds: f64) {
        self.0.set(self.0.get() + seconds);
    }
}

/// Discord as DM-RES-002 saw it: the value of a pressed button changes at once, Discord itself a little later, and a window
/// that is not visible shows its state one change late until it is asked to catch up.
struct State {
    clock: FakeClock,
    switches_at: Option<f64>,
    value_ahead: Option<bool>,
    shown: Option<ButtonSigns>,
    is_off: bool,
    is_microphone_off_by_hand: bool,
    is_in_voice: bool,
    shows_red: bool,
    is_hidden: bool,
    ignores_presses: bool,
    stops_answering_after_a_press: bool,
    switch_seconds: f64,
    unknown: Option<UnknownReason>,
    presses: u32,
    looks: u32,
    looks_let_go: u32,
    steps: Vec<&'static str>,
}

impl State {
    fn truth(&self) -> ButtonSigns {
        ButtonSigns { is_pressed: Some(self.value_ahead.unwrap_or(self.is_off)), is_red: self.is_off && self.shows_red }
    }

    fn update(&mut self) {
        if self.switches_at.is_some_and(|at| self.clock.seconds() >= at) {
            self.is_off = !self.is_off;
            self.switches_at = None;
            self.value_ahead = None;
        }
    }
}

struct FakeDiscord(Rc<RefCell<State>>);

struct Button(Rc<RefCell<State>>);

impl DiscordWay for FakeDiscord {
    type Button = Button;

    fn look(&mut self) -> DiscordLook<Button> {
        let mut discord = self.0.borrow_mut();
        discord.update();
        discord.looks += 1;
        let counted = self.0.clone();
        let release = move || counted.borrow_mut().looks_let_go += 1;
        if let Some(reason) = discord.unknown {
            return DiscordLook::new(DiscordReading::unknown(reason), None).on_release(release);
        }
        if discord.presses > 0 && discord.stops_answering_after_a_press {
            return DiscordLook::new(DiscordReading::unknown(UnknownReason::DiscordNotAnswering), None).on_release(release);
        }
        let microphone = ButtonSigns { is_pressed: Some(discord.is_microphone_off_by_hand || discord.is_off), is_red: false };
        let reading = DiscordReading::from_buttons(&[microphone, discord.truth()], discord.is_in_voice);
        DiscordLook::new(reading, Some(Button(self.0.clone()))).on_release(release)
    }
}

impl HeadphonesButton for Button {
    fn press(&mut self) -> Result<(), String> {
        let mut discord = self.0.borrow_mut();
        discord.steps.push("press");
        discord.presses += 1;
        discord.value_ahead = Some(!discord.is_off);
        if !discord.ignores_presses {
            discord.switches_at = Some(discord.clock.seconds() + discord.switch_seconds);
        }
        Ok(())
    }

    fn catch_up(&mut self) -> Result<(), String> {
        let mut discord = self.0.borrow_mut();
        discord.update();
        discord.shown = Some(discord.truth());
        Ok(())
    }

    fn read(&mut self) -> Result<ButtonSigns, String> {
        let mut discord = self.0.borrow_mut();
        discord.update();
        if discord.stops_answering_after_a_press {
            return Err("no answer".into());
        }
        // Not visible: the state of the last catch-up, not the state of now.
        if discord.is_hidden {
            return Ok(discord.shown.unwrap_or(ButtonSigns { is_pressed: Some(false), is_red: false }));
        }
        Ok(discord.truth())
    }
}

struct Fixture {
    clock: FakeClock,
    settings: DiscordSettings,
    discord: FakeDiscord,
}

impl Fixture {
    fn new() -> Self {
        let clock = FakeClock(Rc::new(Cell::new(100.0)));
        let state = State {
            clock: clock.clone(),
            switches_at: None,
            value_ahead: None,
            shown: None,
            is_off: false,
            is_microphone_off_by_hand: false,
            is_in_voice: true,
            shows_red: true,
            is_hidden: false,
            ignores_presses: false,
            stops_answering_after_a_press: false,
            switch_seconds: 0.025,
            unknown: None,
            presses: 0,
            looks: 0,
            looks_let_go: 0,
            steps: Vec::new(),
        };
        Self { clock, settings: DiscordSettings::default(), discord: FakeDiscord(Rc::new(RefCell::new(state))) }
    }

    fn run_with(&mut self, command: HeadphonesCommand, before_press: impl FnOnce() -> Result<(), ()>) -> HeadphonesResult {
        carry_out(command, &mut self.discord, &self.settings, &self.clock, before_press)
    }

    fn run(&mut self, command: HeadphonesCommand) -> HeadphonesResult {
        self.run_with(command, || Ok(()))
    }

    fn state(&self) -> std::cell::RefMut<'_, State> {
        self.discord.0.borrow_mut()
    }
}

#[test]
fn turns_off_and_back_with_one_press_each() {
    let mut fixture = Fixture::new();
    let off = fixture.run(HeadphonesCommand::TurnOff);
    assert!(matches!(off, HeadphonesResult::Switched(_)), "{off}");
    assert!(fixture.state().is_off);
    let on = fixture.run(HeadphonesCommand::TurnOn);
    assert!(matches!(on, HeadphonesResult::Switched(_)), "{on}");
    assert!(!fixture.state().is_off);
    assert_eq!(2, fixture.state().presses);
}

#[test]
fn the_press_is_seen_within_milliseconds() {
    let result = Fixture::new().run(HeadphonesCommand::TurnOff);
    assert!(matches!(result, HeadphonesResult::Switched(25..=40)), "{result}");
}

#[test]
fn a_repeated_command_presses_nothing() {
    let mut fixture = Fixture::new();
    let already_so = HeadphonesResult::LeftAlone(LeaveAloneReason::AlreadySo);
    fixture.run(HeadphonesCommand::TurnOff);
    assert_eq!(already_so, fixture.run(HeadphonesCommand::TurnOff));
    fixture.run(HeadphonesCommand::TurnOn);
    assert_eq!(already_so, fixture.run(HeadphonesCommand::TurnOn));
    assert_eq!(2, fixture.state().presses);
}

#[test]
fn nothing_is_pressed_while_the_state_is_unknown() {
    for reason in UnknownReason::ALL {
        let mut fixture = Fixture::new();
        fixture.state().unknown = Some(reason);
        let mut marked = false;
        for command in [HeadphonesCommand::TurnOff, HeadphonesCommand::TurnOn] {
            let result = fixture.run_with(command, || {
                marked = true;
                Ok(())
            });
            assert_eq!(HeadphonesResult::LeftAlone(LeaveAloneReason::Unknown(reason)), result);
        }
        assert_eq!(0, fixture.state().presses);
        assert!(!marked);
    }
}

#[test]
fn outside_a_voice_channel_only_turning_on_presses() {
    let mut fixture = Fixture::new();
    fixture.state().is_in_voice = false;
    assert_eq!(HeadphonesResult::LeftAlone(LeaveAloneReason::NotInVoice), fixture.run(HeadphonesCommand::TurnOff));
    fixture.state().is_off = true;
    assert!(matches!(fixture.run(HeadphonesCommand::TurnOn), HeadphonesResult::Switched(_)));
}

/// DM-CORE-007 writes the mark on the disk here: if Tysha stopped right after the press, the next run must know that the
/// headphones are its doing.
#[test]
fn the_mark_comes_before_the_press_and_no_mark_means_no_press() {
    let mut fixture = Fixture::new();
    let discord = fixture.discord.0.clone();
    fixture.run_with(HeadphonesCommand::TurnOff, || {
        discord.borrow_mut().steps.push("mark");
        Ok(())
    });
    assert_eq!(vec!["mark", "press"], fixture.state().steps);

    fixture.state().is_off = false;
    let result = fixture.run_with(HeadphonesCommand::TurnOff, || Err(()));
    assert_eq!(HeadphonesResult::LeftAlone(LeaveAloneReason::MarkNotSaved), result);
    assert_eq!(1, fixture.state().presses);
}

/// The value of the button changes at once by itself: that alone must not count as done.
#[test]
fn the_button_alone_does_not_confirm_a_press() {
    let mut fixture = Fixture::new();
    fixture.state().ignores_presses = true;
    let started = fixture.clock.seconds();
    let result = fixture.run(HeadphonesCommand::TurnOff);
    assert_eq!(HeadphonesResult::NotConfirmed(HeadphonesState::Unknown(UnknownReason::SignsDisagree)), result);
    assert!(fixture.clock.seconds() - started >= fixture.settings.confirm_seconds);
    assert_eq!(1, fixture.state().presses);
}

/// If an update renames the red look, a fresh look with the microphone off still tells the truth.
#[test]
fn without_the_red_look_a_fresh_look_still_confirms() {
    let mut fixture = Fixture::new();
    fixture.state().shows_red = false;
    let result = fixture.run(HeadphonesCommand::TurnOff);
    assert!(matches!(result, HeadphonesResult::Switched(1000..)), "{result}");
}

#[test]
fn a_slow_discord_is_not_pressed_again() {
    let mut fixture = Fixture::new();
    fixture.state().switch_seconds = 3.0;
    let result = fixture.run(HeadphonesCommand::TurnOff);
    assert!(matches!(result, HeadphonesResult::NotConfirmed(_)), "{result}");
    assert_eq!(1, fixture.state().presses);
}

#[test]
fn a_discord_that_stops_answering_after_the_press_is_not_confirmed() {
    let mut fixture = Fixture::new();
    fixture.state().stops_answering_after_a_press = true;
    let result = fixture.run(HeadphonesCommand::TurnOff);
    assert_eq!(HeadphonesResult::NotConfirmed(HeadphonesState::Unknown(UnknownReason::DiscordNotAnswering)), result);
}

/// A window that is not visible shows the change only after it is asked to catch up (DM-RES-002).
#[test]
fn a_hidden_discord_is_asked_to_catch_up() {
    let mut fixture = Fixture::new();
    fixture.state().is_hidden = true;
    let result = fixture.run(HeadphonesCommand::TurnOff);
    assert!(matches!(result, HeadphonesResult::Switched(25..=50)), "{result}");
}

#[test]
fn every_look_lets_go_of_discord() {
    let mut fixture = Fixture::new();
    // Without the red look: the press is followed by a fresh look.
    fixture.state().shows_red = false;
    fixture.run(HeadphonesCommand::TurnOff);
    fixture.run(HeadphonesCommand::TurnOn);
    fixture.state().unknown = Some(UnknownReason::ButtonsNotVisible);
    fixture.run(HeadphonesCommand::TurnOn);
    let state = fixture.state();
    assert!(state.looks >= 4);
    assert_eq!(state.looks, state.looks_let_go);
}
